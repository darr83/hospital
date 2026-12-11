using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Inpatient;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Surgery;

/// <summary>A GP referral for a planned operation, on the waiting list until booked.</summary>
public sealed class ElectiveReferral
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public string Gender { get; set; } = "";
    public string IllnessId { get; set; } = "";
    public long ReferredAt { get; set; }
    /// <summary>Day of the booked operation, or 0 while unbooked.</summary>
    public int BookedDay { get; set; }
    public long BookedFor { get; set; }
    public bool Arrived { get; set; }
    public int Cancellations { get; set; }
}

public sealed class SurgeryState
{
    public List<ElectiveReferral> WaitingList { get; set; } = new();
    public int LastPlannedDay { get; set; }
    /// <summary>Theatre or procedure room id to the time it is clean and ready again after an operation.</summary>
    public Dictionary<int, long> RoomReadyAt { get; set; } = new();
}

/// <summary>One line of a theatre list, for the screens.</summary>
public sealed record TheatreListEntry(string Name, string Procedure, string Room, string Status, bool Emergency);

/// <summary>
/// Operations. Emergency patients from A&amp;E wait on their A&amp;E bed for a theatre; planned (elective) patients are
/// referred by GPs onto a waiting list, booked onto the next day's theatre list, check in at the Day Surgery Unit and
/// are called through. Under general anaesthetic: anaesthetic room, theatre, recovery room, then home, a ward, HDU or
/// ICU. Small operations under local anaesthetic happen in the Procedure Room. A theatre runs only when its whole
/// team (surgeon, anaesthetist, scrub practitioner and ODP) is on duty.
/// </summary>
public sealed class SurgerySystem
{
    private readonly Simulation _sim;

    public SurgerySystem(Simulation sim) => _sim = sim;

    private SurgerySettings Cfg => _sim.Db.Surgery;
    private SurgeryState St => _sim.State.Surgery;
    private long Now => _sim.State.TimeSeconds;
    private AEFlowSystem AE => _sim.AEFlow;

    public bool CanOperate => _sim.Departments.IsOperational("surgery");
    public bool ElectivesOpen => _sim.Departments.IsOperational("day_surgery");

    /// <summary>True when the hospital has a working room for this procedure (a theatre, or Cardiology's cath lab).</summary>
    public bool CanDo(string procedureId)
    {
        if (!_sim.Db.Procedures.TryGetValue(procedureId, out var proc)) return false;
        return proc.Room switch
        {
            "cath_lab" or "endoscopy" => _sim.RoomsWithFunction(proc.Room, operationalOnly: true).Any(),
            "procedure_room" => ElectivesOpen,
            _ => CanOperate
        };
    }

    /// <summary>Floor-team specialists of this speciality (orthopaedic surgeons on the Orthopaedic Ward).</summary>
    private IEnumerable<StaffMember> Specialists(string specialityId) =>
        _sim.State.Staff.Where(s => s.RoomId == 0 && s.SpecialityId == specialityId && _sim.Db.Roles[s.RoleId].Kind == "doctor");

    /// <summary>
    /// Who operates. General surgery and cath lab cases use the room's stationed doctor. Other theatre operations
    /// (a hip replacement) bring their own specialist surgeon from the ward team; without one employed, the general
    /// surgeon in theatre does it.
    /// </summary>
    private bool UsesVisitingSurgeon(ProcedureDefinition proc) =>
        proc.Room == "theatre" && proc.SpecialityId is not ("" or "general_surgery") && Specialists(proc.SpecialityId).Any();

    private bool SurgeonReady(ProcedureDefinition? proc) =>
        proc != null && (!UsesVisitingSurgeon(proc) || Specialists(proc.SpecialityId).Any(s => s.Available));

    private string ProcedureDept(ProcedureDefinition proc)
    {
        if (proc.Room == "procedure_room") return "day_surgery";
        if (proc.IsDirect || UsesVisitingSurgeon(proc))
        {
            var spec = _sim.Db.Specialities.GetValueOrDefault(proc.SpecialityId);
            string d = spec?.Departments.FirstOrDefault(x => _sim.Db.Departments.ContainsKey(x) && x != "outpatients") ?? "";
            if (d != "") return d;
        }
        return "surgery";
    }

    public static bool IsSurgeryTask(TaskType t) => t is TaskType.CollectForTheatre or TaskType.WheelToAnaesthetic or TaskType.Anaesthetise
        or TaskType.WheelToTheatre or TaskType.Operate or TaskType.WheelToRecovery or TaskType.RecoveryObs or TaskType.PreOpCheck or TaskType.MinorProcedure
        or TaskType.WheelToCathLab;

    /// <summary>Patients whose condition is held steady by the anaesthetic and theatre team, or who are well (planned).</summary>
    public static bool HoldsCondition(PatientState s) => s >= PatientState.ToAnaesthetic && s <= PatientState.InDischargeLounge;

    private ProcedureDefinition? Procedure(Patient p) => _sim.Db.Procedures.GetValueOrDefault(p.ProcedureId);

    // ---------------------------------------------------------------- rooms and teams

    /// <summary>The room's whole stationed team is on duty and free to work (nobody on a break).</summary>
    public bool TeamReady(Room room)
    {
        var def = _sim.Db.Rooms[room.DefId];
        if (room.Status != RoomStatus.Operational) return false;
        foreach (var req in def.StationedStaff)
        {
            int here = _sim.State.Staff.Count(s => s.RoomId == room.Id && s.Available && StaffMatcher.MatchesAny(_sim.Db, s, req.AnyOf));
            if (here < req.Count) return false;
        }
        return true;
    }

    private bool RoomInUse(Room room) =>
        _sim.State.Patients.Any(p => p.TheatreRoomId == room.Id && p.State is >= PatientState.ToAnaesthetic and <= PatientState.InTheatre or PatientState.ToProcedure or PatientState.InProcedure)
        || St.RoomReadyAt.GetValueOrDefault(room.Id) > Now
        || _sim.FurnitureIn(room.Id).Any(f => f.OccupantId != 0 && _sim.Db.Furniture[f.DefId].Tags.Contains(_sim.Db.Rooms[room.DefId].Function switch
        {
            "theatre" => "operating_table",
            "cath_lab" => "cath_table",
            "endoscopy" => "endoscopy_trolley",
            _ => "procedure_couch"
        }));

    private FurnitureInstance? FreeItem(string function, string tag)
    {
        foreach (var room in _sim.RoomsWithFunction(function, operationalOnly: true))
        {
            var f = _sim.FurnitureIn(room.Id).FirstOrDefault(x => x.OccupantId == 0 && _sim.Db.Furniture[x.DefId].Tags.Contains(tag));
            if (f != null) return f;
        }
        return null;
    }

    private FurnitureInstance? ItemIn(Room room, string tag) =>
        _sim.FurnitureIn(room.Id).FirstOrDefault(x => _sim.Db.Furniture[x.DefId].Tags.Contains(tag));

    // ---------------------------------------------------------------- emergency surgery

    /// <summary>Called by A&amp;E: the diagnosed illness needs an operation. The patient waits on their A&amp;E bed.</summary>
    public void RequestTheatre(Patient p)
    {
        var illness = _sim.Db.Illnesses[p.DiagnosisIllnessId];
        AE.ChargeAttendance(p, paid: true);
        p.ProcedureId = illness.Surgery!.Procedure;
        p.TheatreRequestedAt = Now;
        _sim.State.Stats.TheatreRequests++;
        AE.SetState(p, PatientState.AwaitingTheatre);
        var proc = _sim.Db.Procedures[p.ProcedureId];
        string team = proc.Room == "cath_lab" ? "the cath lab team" : proc.Room == "endoscopy" ? "the endoscopy team" : UsesVisitingSurgeon(proc) && _sim.Db.Specialities.TryGetValue(proc.SpecialityId, out var sp) ? $"the {sp.Name.ToLowerInvariant()} surgeons" : "the surgeons";
        AE.Log(p, $"Needs {(proc.IsDirect ? "an urgent procedure" : "an operation")} ({proc.Name}): referred to {team}");
    }

    private void UpdateAwaitingTheatre(Patient p)
    {
        if (p.TheatreRoomId != 0)
        {
            if (_sim.Tasks.ById(p.TaskId) == null) StartJourney(p);
            return;
        }
        double waited = (Now - p.TheatreRequestedAt) / 3600.0;
        // A heart attack cannot wait long for the cath lab: clot-busting drugs instead, then a bed on the wards.
        if (Procedure(p) is { IsDirect: true } direct && (waited * 60 >= (direct.MaxWaitMinutes > 0 ? direct.MaxWaitMinutes : Cfg.CathLabWaitMinutes) || !CanDo(p.ProcedureId)))
        {
            AE.Log(p, direct.Room == "cath_lab" ? "Cath lab not free in time: given clot-busting treatment instead"
                : "Endoscopy not available in time: treated with transfusion and drugs instead");
            p.ProcedureId = "";
            if (direct.Room == "cath_lab") _sim.State.Stats.PciMissed++; else _sim.State.Stats.EndoscopyMissed++;
            if (_sim.Inpatient.CanAdmit) { _sim.Inpatient.RequestBed(p, "ward", chargeAttendance: false); return; }
        }
        if (waited >= Cfg.TheatreWaitTransferHours)
        {
            _sim.State.Stats.TransferredOut++;
            _sim.State.Stats.TheatreTransfers++;
            _sim.State.Reputation = Math.Max(0, _sim.State.Reputation - 2);
            AE.Log(p, $"No theatre after {Cfg.TheatreWaitTransferHours:0} hours: transferred to another hospital");
            _sim.Events.Publish(new AlertEvent($"{p.Name} was transferred out: no theatre team free for {Cfg.TheatreWaitTransferHours:0} hours", AlertLevel.Problem));
            AE.Finish(p, PatientOutcome.TransferredOut, paid: true);
        }
    }

    // ---------------------------------------------------------------- theatre scheduling

    /// <summary>Gives each free theatre and procedure room its next patient: emergencies first, then the planned list.</summary>
    private void Schedule()
    {
        int hour = _sim.Clock.Hour;
        bool listRunning = hour >= Cfg.ElectiveStartHour && hour <= Cfg.ElectiveLastStartHour;
        foreach (var room in _sim.RoomsWithFunction("theatre", operationalOnly: true).ToList())
        {
            if (RoomInUse(room) || !TeamReady(room)) continue;
            var next = WaitingFor("theatre").FirstOrDefault(p => SurgeonReady(Procedure(p)))
                       ?? (listRunning ? NextPlanned("theatre") : null);
            if (next == null) continue;
            var trolley = Procedure(next)?.Anaesthetic == "general" ? FreeItem("anaesthetic_room", "anaesthetic_trolley") : null;
            if (trolley == null) continue;
            trolley.OccupantId = next.Id;
            next.NextFurnitureId = trolley.Id;
            next.TheatreRoomId = room.Id;
            AE.Log(next, $"Called to {_sim.Db.Rooms[room.DefId].Name} for {_sim.Db.Procedures[next.ProcedureId].Name}");
            StartJourney(next);
        }
        // Cardiology's cath lab: emergency heart attacks go straight onto the table (primary PCI), day and night.
        foreach (var room in _sim.RoomsWithFunction("cath_lab", operationalOnly: true).Concat(_sim.RoomsWithFunction("endoscopy", operationalOnly: true)).ToList())
        {
            if (RoomInUse(room) || !TeamReady(room)) continue;
            string kind = _sim.Db.Rooms[room.DefId].Function;
            var next = WaitingFor(kind).FirstOrDefault();
            var table = ItemIn(room, kind == "cath_lab" ? "cath_table" : "endoscopy_trolley");
            if (next == null || table == null || table.OccupantId != 0) continue;
            table.OccupantId = next.Id;
            next.NextFurnitureId = table.Id;
            next.TheatreRoomId = room.Id;
            AE.Log(next, $"Called to the {_sim.Db.Rooms[room.DefId].Name} for {_sim.Db.Procedures[next.ProcedureId].Name}");
            StartJourney(next);
        }
        if (!listRunning) return;
        foreach (var room in _sim.RoomsWithFunction("procedure_room", operationalOnly: true).ToList())
        {
            if (RoomInUse(room) || !TeamReady(room)) continue;
            var next = NextPlanned("procedure_room");
            var couch = ItemIn(room, "procedure_couch");
            if (next == null || couch == null || couch.OccupantId != 0) continue;
            couch.OccupantId = next.Id;
            next.NextFurnitureId = couch.Id;
            next.TheatreRoomId = room.Id;
            ReleaseSeat(next);
            AE.SetState(next, PatientState.ToProcedure);
            AE.Walk(next, AE.BedsideTile(couch));
            AE.Log(next, $"Called through to the {_sim.Db.Rooms[room.DefId].Name}");
        }
    }

    private Patient? NextPlanned(string roomKind) =>
        _sim.State.Patients.Where(p => p.Elective && p.State == PatientState.ElectiveWaiting && p.PreOpChecked && p.TheatreRoomId == 0
                                       && Procedure(p)?.Room == roomKind && SurgeonReady(Procedure(p)))
            .OrderBy(p => p.BookedFor).FirstOrDefault();

    /// <summary>Emergency patients waiting for this kind of room, most urgent first.</summary>
    private IEnumerable<Patient> WaitingFor(string roomKind) =>
        _sim.State.Patients.Where(p => p.State == PatientState.AwaitingTheatre && p.TheatreRoomId == 0 && (Procedure(p)?.Room ?? "theatre") == roomKind)
            .OrderBy(p => p.TriageCategory == 0 ? 5 : p.TriageCategory).ThenBy(p => p.TheatreRequestedAt);

    /// <summary>To the anaesthetic room: wheeled by a porter from A&amp;E, or walking in from Day Surgery.</summary>
    private void StartJourney(Patient p)
    {
        var trolley = _sim.FurnitureById(p.NextFurnitureId);
        if (trolley == null) { CancelSlot(p); return; }
        var aeBed = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (!p.Elective && aeBed != null && _sim.State.Staff.Any(s => s.RoleId == "porter"))
        {
            var task = _sim.Tasks.Create(TaskType.CollectForTheatre, p.Id, 2, 1, AE.BedsideTile(aeBed), roleId: "porter");
            p.TaskId = task.Id;
            return;
        }
        ReleaseSeat(p);
        AE.ReleaseBed(p);
        // No porter: the A&E team wheels them round, which is the same as arriving straight away.
        if (Procedure(p)?.IsDirect == true)
        {
            AE.ReleaseSpot(p);
            Board(p, trolley);
            AE.SetState(p, PatientState.InTheatre);
            return;
        }
        AE.SetState(p, PatientState.ToAnaesthetic);
        AE.Walk(p, AE.BedsideTile(trolley));
    }

    private void CancelSlot(Patient p)
    {
        var f = _sim.FurnitureById(p.NextFurnitureId);
        if (f != null && f.OccupantId == p.Id) f.OccupantId = 0;
        p.NextFurnitureId = 0;
        p.TheatreRoomId = 0;
    }

    private void ReleaseSeat(Patient p)
    {
        var seat = _sim.FurnitureById(p.FurnitureId);
        if (seat != null && seat.OccupantId == p.Id) seat.OccupantId = 0;
        p.FurnitureId = 0;
    }

    private void Board(Patient p, FurnitureInstance f)
    {
        AE.HopOnto(p, f);
        p.TreatmentFurnitureId = f.Id;
        p.RoomId = f.RoomId;
        if (p.NextFurnitureId == f.Id) p.NextFurnitureId = 0;
    }

    /// <summary>Starts carrying a patient with the given member of staff (a chained move task).</summary>
    private void Carry(Patient p, StaffMember staff, TaskType type, FurnitureInstance to)
    {
        AE.ReleaseSpot(p);
        var old = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (old != null && old.OccupantId == p.Id) old.OccupantId = 0;
        p.TreatmentFurnitureId = 0;
        _sim.Movement.Stop(p);
        p.CarriedById = staff.Id;
        var target = AE.BedsideTile(to);
        var task = _sim.Tasks.Create(type, p.Id, 1, 1, target);
        task.StaffId = staff.Id;
        task.State = TaskState.StaffTravelling;
        staff.TaskId = task.Id;
        p.TaskId = task.Id;
        _sim.Movement.MoveTo(staff, target);
    }

    // ---------------------------------------------------------------- minute update

    public void UpdateMinute()
    {
        if (ElectivesOpen)
        {
            if (_sim.Clock.Hour >= 7 && St.LastPlannedDay != _sim.Clock.Day)
            {
                St.LastPlannedDay = _sim.Clock.Day;
                Referrals();
                Book();
            }
            SpawnArrivals();
        }
        bool any = false;
        foreach (var p in _sim.State.Patients)
            if (p.State == PatientState.AwaitingTheatre || HoldsCondition(p.State)) { any = true; break; }
        if (!any) return;
        Schedule();
        foreach (var p in _sim.State.Patients.ToList())
        {
            switch (p.State)
            {
                case PatientState.AwaitingTheatre: UpdateAwaitingTheatre(p); break;
                case PatientState.ToAnaesthetic: Arrive(p, PatientState.Anaesthetic); break;
                case PatientState.Anaesthetic: if (_sim.Tasks.ById(p.TaskId) == null) CreateAnaesthetic(p); break;
                case PatientState.InTheatre: UpdateInTheatre(p); break;
                case PatientState.ToRecovery: if (p.CarriedById == 0 && _sim.Tasks.ById(p.TaskId) == null) SettleInRecovery(p); break;
                case PatientState.InRecovery: UpdateRecovery(p); break;
                case PatientState.ElectiveArriving: UpdateArriving(p); break;
                case PatientState.ElectiveWaiting: UpdateWaiting(p); break;
                case PatientState.ElectiveCheck: if (_sim.Tasks.ById(p.TaskId) == null) AE.SetState(p, PatientState.ElectiveWaiting); break;
                case PatientState.ToProcedure: Arrive(p, PatientState.InProcedure); break;
                case PatientState.InProcedure: if (_sim.Tasks.ById(p.TaskId) == null && !p.Operated) CreateMinor(p); break;
                case PatientState.ToDischargeLounge: UpdateToLounge(p); break;
                case PatientState.InDischargeLounge: if (Now >= p.RecoveryUntil) GoHome(p); break;
            }
        }
    }

    /// <summary>A walking patient reaching the trolley or couch they were sent to.</summary>
    private void Arrive(Patient p, PatientState next)
    {
        if (p.CarriedById != 0 || _sim.Tasks.ById(p.TaskId) != null) return;
        var f = _sim.FurnitureById(p.NextFurnitureId);
        if (f == null) { CancelSlot(p); BackToQueue(p); return; }
        if (p.HasTarget && !p.Stuck) return;
        if (p.Tile != AE.BedsideTile(f) && !p.Stuck) { AE.Walk(p, AE.BedsideTile(f)); return; }
        Board(p, f);
        AE.SetState(p, next);
        if (next == PatientState.Anaesthetic) CreateAnaesthetic(p);
        else CreateMinor(p);
    }

    private void BackToQueue(Patient p)
    {
        if (p.Elective) { AE.SetState(p, PatientState.ElectiveArriving); return; }
        AE.SetState(p, PatientState.AwaitingTheatre);
    }

    private void CreateAnaesthetic(Patient p)
    {
        var room = _sim.RoomById(p.RoomId);
        if (room == null) return;
        var task = _sim.Tasks.Create(TaskType.Anaesthetise, p.Id, Cfg.AnaestheticMinutes, 1, Bedside(p), stationRoomId: room.Id);
        p.TaskId = task.Id;
    }

    /// <summary>Where staff stand to work on a patient lying on a trolley, table or couch.</summary>
    private TilePos Bedside(Patient p) => _sim.FurnitureById(p.TreatmentFurnitureId) is { } f ? AE.BedsideTile(f) : p.Tile;

    private void CreateMinor(Patient p)
    {
        var room = _sim.RoomById(p.TheatreRoomId);
        var proc = Procedure(p);
        if (room == null || proc == null) return;
        var task = _sim.Tasks.Create(TaskType.MinorProcedure, p.Id, proc.Minutes, 3, Bedside(p), stationRoomId: room.Id, roleId: "doctor");
        p.TaskId = task.Id;
    }

    private void UpdateInTheatre(Patient p)
    {
        if (_sim.Tasks.ById(p.TaskId) != null) return;
        p.TaskId = 0;
        var room = _sim.RoomById(p.TheatreRoomId);
        if (!p.Operated)
        {
            if (room == null) return;
            var proc = Procedure(p);
            WorkTask task;
            if (proc != null && UsesVisitingSurgeon(proc))
            {
                // Any floor-team surgeon of the speciality comes, whichever team they belong to.
                task = _sim.Tasks.Create(TaskType.Operate, p.Id, proc.Minutes, 1, Bedside(p), roleId: "doctor");
                task.SpecialityId = proc.SpecialityId;
            }
            else
            {
                task = _sim.Tasks.Create(TaskType.Operate, p.Id, proc?.Minutes ?? 60, 1, Bedside(p), stationRoomId: room.Id, roleId: "doctor");
                task.SpecialityId = proc?.IsDirect == true ? proc.SpecialityId : "general_surgery";
            }
            p.TaskId = task.Id;
            return;
        }
        // Operation done: through to recovery once a trolley there is free.
        var trolley = _sim.FurnitureById(p.NextFurnitureId) ?? FreeItem("recovery", "recovery_bay");
        if (trolley == null) return;
        trolley.OccupantId = p.Id;
        p.NextFurnitureId = trolley.Id;
        var porterInTheatre = _sim.State.Staff
            .Where(s => s.RoomId == p.TheatreRoomId && s.Available && s.TaskId == 0)
            .OrderBy(s => s.RoleId == "odp" ? 0 : s.RoleId == "scrub_technician" ? 1 : 2).FirstOrDefault();
        if (porterInTheatre == null) return;
        if (room != null) St.RoomReadyAt[room.Id] = Now + Cfg.TurnaroundMinutes * 60L;
        Carry(p, porterInTheatre, TaskType.WheelToRecovery, trolley);
        AE.SetState(p, PatientState.ToRecovery);
    }

    private void SettleInRecovery(Patient p)
    {
        var trolley = _sim.FurnitureById(p.NextFurnitureId);
        if (trolley == null) { AE.SetState(p, PatientState.InTheatre); return; }
        Board(p, trolley);
        p.TheatreRoomId = 0;
        bool local = Procedure(p)?.Anaesthetic == "local";
        p.RecoveryUntil = Now + (local ? Cfg.RecoveryMinutesLocal : Cfg.RecoveryMinutesGeneral) * 60L;
        p.LastRecoveryObsAt = 0;
        AE.SetState(p, PatientState.InRecovery);
        AE.Log(p, "Waking up in the Recovery Room");
    }

    private void UpdateRecovery(Patient p)
    {
        var trolley = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (trolley == null) return;
        if (_sim.Tasks.ById(p.TaskId) == null)
        {
            p.TaskId = 0;
            if (p.LastRecoveryObsAt == 0 || Now - p.LastRecoveryObsAt >= Cfg.RecoveryObsEveryMinutes * 60L)
            {
                var task = _sim.Tasks.Create(TaskType.RecoveryObs, p.Id, 3, 2, AE.BedsideTile(trolley), staffKind: "nurse");
                task.StationFunction = "recovery";
                p.TaskId = task.Id;
            }
        }
        if (Now < p.RecoveryUntil || p.LastRecoveryObsAt == 0) return;
        // Awake and checked: where next?
        _sim.Tasks.CancelForPatient(p.Id);
        p.TaskId = 0;
        string next = PostOpLevel(p);
        if (next == "home")
        {
            AE.Log(p, "Awake and comfortable: fit to go home later today");
            ToLoungeOrHome(p);
            return;
        }
        _sim.Inpatient.RequestBed(p, next, chargeAttendance: false);
    }

    private string PostOpLevel(Patient p)
    {
        var illness = _sim.Db.Illnesses.GetValueOrDefault(p.DiagnosisIllnessId);
        string plan = illness?.Surgery?.PostOp ?? "ward";
        if (p.Condition < Cfg.IcuAdmitBelowCondition) return "icu";
        if (p.Condition < 45 && plan is "home" or "ward") return "hdu";
        if (plan == "home" && p.Condition < 70) return "ward";
        return plan;
    }

    // ---------------------------------------------------------------- task callbacks

    public void OnTaskStarted(WorkTask task, StaffMember staff)
    {
        var p = _sim.PatientById(task.PatientId);
        if (p == null) return;
        if (task.Type == TaskType.Operate || task.Type == TaskType.MinorProcedure) p.AssignedDoctorId = staff.Id;
    }

    public void OnTaskCompleted(WorkTask task, StaffMember staff)
    {
        var p = _sim.PatientById(task.PatientId);
        if (p == null) return;
        if (p.TaskId == task.Id) p.TaskId = 0;
        switch (task.Type)
        {
            case TaskType.CollectForTheatre:
            {
                var trolley = _sim.FurnitureById(p.NextFurnitureId);
                if (trolley == null) { CancelSlot(p); break; }
                if (Procedure(p)?.IsDirect == true)
                {
                    AE.Log(p, $"Wheeled to the {(Procedure(p)!.Room == "cath_lab" ? "cath lab" : "endoscopy room")} by {staff.Name}");
                    Carry(p, staff, TaskType.WheelToCathLab, trolley);
                    AE.SetState(p, PatientState.ToTheatre);
                    break;
                }
                AE.Log(p, $"Wheeled to the anaesthetic room by {staff.Name}");
                Carry(p, staff, TaskType.WheelToAnaesthetic, trolley);
                AE.SetState(p, PatientState.ToAnaesthetic);
                break;
            }
            case TaskType.WheelToAnaesthetic:
            case TaskType.WheelToTheatre:
            case TaskType.WheelToRecovery:
            case TaskType.WheelToCathLab:
                CompleteMove(p, task.Type);
                break;
            case TaskType.Anaesthetise:
            {
                var room = _sim.RoomById(p.TheatreRoomId);
                var table = room == null ? null : ItemIn(room, "operating_table");
                if (table == null) { AE.Log(p, "Theatre unavailable: operation postponed"); WakeAndRequeue(p); break; }
                table.OccupantId = p.Id;
                p.NextFurnitureId = table.Id;
                AE.Log(p, $"Anaesthetised by {staff.Name}");
                Carry(p, staff, TaskType.WheelToTheatre, table);
                AE.SetState(p, PatientState.ToTheatre);
                break;
            }
            case TaskType.Operate:
            case TaskType.MinorProcedure:
                Operated(p, staff);
                break;
            case TaskType.RecoveryObs:
                p.LastRecoveryObsAt = Now;
                break;
            case TaskType.PreOpCheck:
                p.PreOpChecked = true;
                AE.SetState(p, PatientState.ElectiveWaiting);
                AE.Log(p, $"Pre-operative checks done by {staff.Name}");
                break;
        }
    }

    private void WakeAndRequeue(Patient p)
    {
        var f = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (f != null && f.OccupantId == p.Id) f.OccupantId = 0;
        p.TreatmentFurnitureId = 0;
        CancelSlot(p);
        if (p.Elective) { AE.Walk(p, p.Tile); AE.SetState(p, PatientState.ElectiveArriving); }
        else AE.SetState(p, PatientState.AwaitingTheatre);
    }

    /// <summary>The member of staff wheeling a patient was called away: the move completes anyway.</summary>
    public void FinishMoveNow(WorkTask task)
    {
        var p = _sim.PatientById(task.PatientId);
        _sim.State.Tasks.Remove(task);
        if (p == null) return;
        if (p.TaskId == task.Id) p.TaskId = 0;
        CompleteMove(p, task.Type);
    }

    private void CompleteMove(Patient p, TaskType type)
    {
        p.CarriedById = 0;
        var to = _sim.FurnitureById(p.NextFurnitureId);
        if (to == null) { WakeAndRequeue(p); return; }
        switch (type)
        {
            case TaskType.WheelToAnaesthetic:
                Board(p, to);
                AE.SetState(p, PatientState.Anaesthetic);
                CreateAnaesthetic(p);
                break;
            case TaskType.WheelToTheatre:
            case TaskType.WheelToCathLab:
                Board(p, to);
                AE.SetState(p, PatientState.InTheatre);
                break;
            case TaskType.WheelToRecovery:
                p.TreatmentFurnitureId = 0;
                SettleInRecovery(p);
                break;
        }
    }

    /// <summary>The operation itself: success, a complication, or a surprise when the diagnosis was wrong.</summary>
    private void Operated(Patient p, StaffMember surgeon)
    {
        var proc = Procedure(p)!;
        p.Operated = true;
        _sim.State.Stats.Operations++;
        if (p.Elective)
        {
            _sim.State.Stats.ElectiveOperations++;
            _sim.Contract.OnRttClockStop((Now - p.TheatreRequestedAt) / 86400.0, _sim.Outpatients.TargetDays(BlueprintHospital.Sim.Outpatients.ReferralUrgency.Routine));
        }
        else _sim.State.Stats.EmergencyOperations++;
        string dept = ProcedureDept(proc);
        foreach (var m in proc.Medicines) _sim.Pharmacy.UseWardDose(proc.IsDirect ? dept : "surgery", m);
        if (proc.Room == "cath_lab") _sim.State.Stats.PciProcedures++;
        if (proc.Room == "endoscopy") _sim.State.Stats.EmergencyEndoscopies++;
        if (proc.Id == Maternity.MaternitySystem.CaesareanId) _sim.Maternity.OnCaesarean(p, surgeon);
        _sim.Finance.Earn(FinanceCategory.SurgicalActivity, proc.Tariff, dept);

        double skill = _sim.Clinical.ClinicalSkill(surgeon, p);
        double risk = proc.ComplicationRisk * (1.6 - skill) * (p.Condition < 40 ? 2 : 1);
        if (p.DiagnosisIllnessId != p.IllnessId)
        {
            // Opening up shows what is really wrong.
            var real = _sim.Db.Illnesses[p.IllnessId];
            _sim.State.Stats.NegativeOperations++;
            if (!p.FailedDiagnoses.Contains(p.DiagnosisIllnessId)) p.FailedDiagnoses.Add(p.DiagnosisIllnessId);
            AE.Log(p, $"{proc.Name} by {surgeon.Name} found {real.Name} instead: diagnosis corrected");
            p.DiagnosisIllnessId = real.Id;
            p.DiagnosisConfidence = 0.95;
            p.Condition = Math.Max(5, p.Condition - 10);
            p.Responding = true;
        }
        else if (_sim.Rng.Chance(risk))
        {
            _sim.State.Stats.Complications++;
            p.Condition = Math.Max(1, p.Condition - 30);
            p.Responding = true;
            AE.Log(p, $"{proc.Name} by {surgeon.Name}: there was a complication (bleeding)");
            _sim.Events.Publish(new AlertEvent($"Complication during {p.Name}'s {proc.Name.ToLowerInvariant()}", AlertLevel.Warning));
        }
        else
        {
            p.Responding = true;
            p.Condition = Math.Min(95, p.Condition + 15);
            AE.Log(p, $"{proc.Name} by {surgeon.Name}: went well");
        }

        if (proc.IsDirect)
        {
            // Stays on the table until a bed is free on the Heart Ward (or wherever there is room); the lab is blocked meanwhile.
            var room = _sim.RoomById(p.TheatreRoomId);
            if (room != null) St.RoomReadyAt[room.Id] = Now + 10 * 60L;
            p.TheatreRoomId = 0;
            _sim.Inpatient.RequestBed(p, PostOpLevel(p), chargeAttendance: false);
            return;
        }
        if (proc.Room == "procedure_room")
        {
            var couch = _sim.FurnitureById(p.TreatmentFurnitureId);
            var room = _sim.RoomById(p.TheatreRoomId);
            if (room != null) St.RoomReadyAt[room.Id] = Now + 5 * 60L;
            if (couch != null && couch.OccupantId == p.Id) couch.OccupantId = 0;
            p.TheatreRoomId = 0;
            ToLoungeOrHome(p);
        }
    }

    // ---------------------------------------------------------------- going home after a day case

    private void ToLoungeOrHome(Patient p)
    {
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        var recliner = FreeItem("ds_discharge", "recliner");
        if (recliner == null)
        {
            GoHome(p);
            return;
        }
        if (bed != null && bed.OccupantId == p.Id) bed.OccupantId = 0;
        recliner.OccupantId = p.Id;
        p.NextFurnitureId = recliner.Id;
        AE.Walk(p, FurnitureGeometry.AccessTile(_sim.Db.Furniture[recliner.DefId], recliner, "user") ?? new TilePos(recliner.X, recliner.Y));
        p.TreatmentFurnitureId = 0;
        AE.SetState(p, PatientState.ToDischargeLounge);
    }

    private void UpdateToLounge(Patient p)
    {
        var recliner = _sim.FurnitureById(p.NextFurnitureId);
        if (recliner == null) { GoHome(p); return; }
        if (p.HasTarget && !p.Stuck) return;
        AE.HopOnto(p, recliner);
        p.FurnitureId = recliner.Id;
        p.NextFurnitureId = 0;
        p.RecoveryUntil = Now + Cfg.DischargeLoungeMinutes * 60L;
        AE.SetState(p, PatientState.InDischargeLounge);
    }

    private void GoHome(Patient p)
    {
        if (p.Elective) _sim.State.Stats.DayCases++;
        AE.Log(p, "Discharged home the same day");
        AE.Finish(p, p.Condition >= 70 ? PatientOutcome.Recovered : PatientOutcome.Improved, paid: true);
    }

    // ---------------------------------------------------------------- planned operations

    /// <summary>New GP referrals each morning, more when the hospital's reputation is good.</summary>
    private void Referrals()
    {
        var names = _sim.Db.Names;
        // Once a General Surgery Clinic runs, GPs refer to it and the surgeons list patients from there instead.
        var viaClinic = _sim.Db.Clinics.Values.Where(c => _sim.Outpatients.ClinicOpen(c.Id) && c.Outcomes.GetValueOrDefault("listForSurgery") > 0)
            .SelectMany(c => c.ReferralIllnesses).ToHashSet();
        foreach (var illness in _sim.Clinical.UnlockedElectives().OrderBy(i => i.Id))
        {
            if (viaClinic.Contains(illness.Id)) continue;
            double expected = illness.ReferralsPerDay * _sim.Arrivals.DemandMultiplier;
            int n = (int)Math.Floor(expected) + (_sim.Rng.Chance(expected - Math.Floor(expected)) ? 1 : 0);
            for (int i = 0; i < n; i++)
            {
                bool female = illness.Gender == "" ? _sim.Rng.Chance(0.5) : illness.Gender == "Female";
                var first = female ? names.FemaleFirstNames : names.MaleFirstNames;
                if (first.Count == 0) first = names.FirstNames;
                St.WaitingList.Add(new ElectiveReferral
                {
                    Id = _sim.State.AllocateId(), Name = $"{_sim.Rng.Pick(first)} {_sim.Rng.Pick(names.LastNames)}",
                    Age = _sim.Rng.Range(25, 85), Gender = female ? "Female" : "Male", IllnessId = illness.Id, ReferredAt = Now
                });
                _sim.State.Stats.Referrals++;
            }
        }
        // A long waiting list is noticed.
        if (St.WaitingList.Count > 0)
        {
            double longest = St.WaitingList.Max(r => (Now - r.ReferredAt) / (double)SimulationClock.SecondsPerDay);
            if (longest > Cfg.WaitingListTargetDays) _sim.State.Reputation = Math.Max(0, _sim.State.Reputation - 0.5);
        }
    }

    /// <summary>Puts a patient on the planned-operation waiting list (from a surgical clinic).</summary>
    public void AddToWaitingList(string name, int age, string gender, string illnessId, long referredAt)
    {
        St.WaitingList.Add(new ElectiveReferral { Id = _sim.State.AllocateId(), Name = name, Age = age, Gender = gender, IllnessId = illnessId, ReferredAt = referredAt });
        _sim.State.Stats.Referrals++;
    }

    /// <summary>Minutes of planned operating each theatre or procedure room can offer today (its day team must exist).</summary>
    private double SessionMinutes(string function)
    {
        double total = 0;
        foreach (var room in _sim.RoomsWithFunction(function, operationalOnly: true))
        {
            var def = _sim.Db.Rooms[room.DefId];
            bool dayTeam = def.StationedStaff.All(req =>
                _sim.State.Staff.Count(s => s.RoomId == room.Id && s.Shift == "day" && StaffMatcher.MatchesAny(_sim.Db, s, req.AnyOf)) >= req.Count);
            if (!dayTeam) continue;
            // Theatres keep a quarter of their day free for emergencies.
            total += (Cfg.ElectiveLastStartHour - Cfg.ElectiveStartHour + 1) * 60 * (function == "theatre" ? 0.75 : 1.0);
        }
        return total;
    }

    /// <summary>Books today's lists from the waiting list, longest waiters first.</summary>
    private void Book()
    {
        var minutes = new Dictionary<string, double> { ["theatre"] = SessionMinutes("theatre"), ["procedure_room"] = SessionMinutes("procedure_room") };
        var used = new Dictionary<string, double> { ["theatre"] = 0, ["procedure_room"] = 0 };
        long dayStart = (_sim.Clock.Day - 1) * (long)SimulationClock.SecondsPerDay + Cfg.ElectiveStartHour * 3600L;
        foreach (var r in St.WaitingList.Where(r => r.BookedDay == 0).OrderBy(r => r.ReferredAt).ToList())
        {
            var proc = _sim.Db.Procedures[_sim.Db.Illnesses[r.IllnessId].Surgery!.Procedure];
            double need = proc.Minutes + (proc.Anaesthetic == "general" ? Cfg.AnaestheticMinutes + Cfg.TurnaroundMinutes : 5);
            if (used[proc.Room] + need > minutes[proc.Room]) continue;
            r.BookedDay = _sim.Clock.Day;
            r.BookedFor = dayStart + (long)(used[proc.Room] * 60);
            used[proc.Room] += need;
        }
    }

    private void SpawnArrivals()
    {
        foreach (var r in St.WaitingList.Where(r => r.BookedDay == _sim.Clock.Day && !r.Arrived && Now >= r.BookedFor - Cfg.ArriveBeforeMinutes * 60L).ToList())
        {
            r.Arrived = true;
            var illness = _sim.Db.Illnesses[r.IllnessId];
            var p = new Patient
            {
                Id = _sim.State.AllocateId(), Name = r.Name, Age = r.Age, Gender = r.Gender, IllnessId = illness.Id,
                Severity = "mild", Condition = 92, ArrivalSource = ArrivalSource.GpReferral, Elective = true,
                DiagnosisIllnessId = illness.Id, DiagnosisConfidence = 1, ProcedureId = illness.Surgery!.Procedure,
                AttendanceCharged = true, DepartmentId = "day_surgery", BookedFor = r.BookedFor, TheatreRequestedAt = r.ReferredAt
            };
            _sim.Arrivals.RollSymptoms(p, illness);
            p.KnownSymptoms.AddRange(p.TrueSymptoms.Where(s => _sim.Db.Symptoms[s].Kind == "reported"));
            var e = _sim.SiteEntrance;
            _sim.Movement.Place(p, new TilePos(e.X + _sim.Rng.Range(-2, 3), e.Y));
            p.State = PatientState.ElectiveArriving;
            p.ArrivedAt = Now;
            p.StateSince = Now;
            int waitedDays = (int)((Now - r.ReferredAt) / SimulationClock.SecondsPerDay);
            p.History.Add(new HistoryEntry { Time = Now, Text = $"Arrived for a planned {_sim.Db.Procedures[p.ProcedureId].Name.ToLowerInvariant()} after {waitedDays} days on the waiting list" });
            _sim.State.Patients.Add(p);
            _sim.Events.Publish(new PatientArrivedEvent(p.Id));
            St.WaitingList.Remove(r);
        }
    }

    private void UpdateArriving(Patient p)
    {
        if (p.HasTarget && !p.Stuck) return;
        var seat = _sim.FurnitureById(p.FurnitureId);
        if (seat != null && p.Tile == SeatTile(seat))
        {
            AE.HopOnto(p, seat);
            AE.SetState(p, PatientState.ElectiveWaiting);
            return;
        }
        if (seat == null)
        {
            seat = FreeItem("ds_unit", "seat");
            if (seat == null) { CheckCancel(p); return; }
            seat.OccupantId = p.Id;
            p.FurnitureId = seat.Id;
            p.RoomId = seat.RoomId;
        }
        AE.Walk(p, SeatTile(seat));
    }

    private TilePos SeatTile(FurnitureInstance seat) =>
        FurnitureGeometry.AccessTile(_sim.Db.Furniture[seat.DefId], seat, "user") ?? new TilePos(seat.X, seat.Y);

    private void UpdateWaiting(Patient p)
    {
        if (CheckCancel(p)) return;
        if (p.PreOpChecked || _sim.Tasks.ById(p.TaskId) != null) return;
        var unit = _sim.RoomById(p.RoomId);
        if (unit == null || _sim.Db.Rooms[unit.DefId].Function != "ds_unit") return;
        var task = _sim.Tasks.Create(TaskType.PreOpCheck, p.Id, Cfg.PreOpCheckMinutes, 3, p.Tile, stationRoomId: unit.Id);
        p.TaskId = task.Id;
        AE.SetState(p, PatientState.ElectiveCheck);
    }

    /// <summary>Not reached by the end of the list: cancelled, sent home and put back at the front of the waiting list.</summary>
    private bool CheckCancel(Patient p)
    {
        if (_sim.Clock.Hour < Cfg.CancelHour && ElectivesOpen) return false;
        _sim.Tasks.CancelForPatient(p.Id);
        p.TaskId = 0;
        ReleaseSeat(p);
        _sim.State.Stats.Cancellations++;
        p.SatisfactionAdjust -= 25;
        St.WaitingList.Add(new ElectiveReferral
        {
            Id = _sim.State.AllocateId(), Name = p.Name, Age = p.Age, Gender = p.Gender, IllnessId = p.IllnessId,
            ReferredAt = p.TheatreRequestedAt, Cancellations = 1
        });
        AE.Log(p, "Operation cancelled on the day: no theatre time left. Back on the waiting list");
        _sim.Events.Publish(new AlertEvent($"{p.Name}'s planned operation was cancelled on the day", AlertLevel.Warning));
        p.Outcome = PatientOutcome.None;
        AE.SendHome(p);
        return true;
    }

    /// <summary>Frees anything a patient had reserved for their operation (they died or left).</summary>
    public void Release(Patient p)
    {
        CancelSlot(p);
    }

    // ---------------------------------------------------------------- reporting

    /// <summary>Today's theatre and procedure lists: who is waiting, in surgery or done, plus emergencies.</summary>
    public List<TheatreListEntry> TodaysList()
    {
        var list = new List<TheatreListEntry>();
        foreach (var p in _sim.State.Patients.Where(p => p.State == PatientState.AwaitingTheatre || (!p.Elective && p.ProcedureId != "" && HoldsCondition(p.State))))
            list.Add(new TheatreListEntry(p.Name, _sim.Db.Procedures[p.ProcedureId].Name, RoomName(p), AEFlowSystem.StateText(p.State), true));
        foreach (var p in _sim.State.Patients.Where(p => p.Elective && p.State != PatientState.Leaving).OrderBy(p => p.BookedFor))
            list.Add(new TheatreListEntry(p.Name, _sim.Db.Procedures[p.ProcedureId].Name, RoomName(p), AEFlowSystem.StateText(p.State), false));
        foreach (var r in St.WaitingList.Where(r => r.BookedDay == _sim.Clock.Day && !r.Arrived).OrderBy(r => r.BookedFor))
            list.Add(new TheatreListEntry(r.Name, _sim.Db.Procedures[_sim.Db.Illnesses[r.IllnessId].Surgery!.Procedure].Name, "",
                $"Due {SimulationClock.TimeOfDay(r.BookedFor)}", false));
        return list;
    }

    private string RoomName(Patient p)
    {
        var room = _sim.RoomById(p.TheatreRoomId);
        return room == null ? "" : _sim.Db.Rooms[room.DefId].Name;
    }

    public List<string> Summary()
    {
        var st = _sim.State.Stats;
        var lines = new List<string>();
        var theatres = _sim.RoomsWithFunction("theatre", operationalOnly: true).ToList();
        lines.Add($"Theatres: {theatres.Count} ({theatres.Count(TeamReady)} with their whole team on duty now)");
        int waiting = _sim.State.Patients.Count(p => p.State == PatientState.AwaitingTheatre);
        lines.Add(waiting == 0 ? "No emergency patients waiting for theatre." : $"Emergency patients waiting for theatre: {waiting}");
        lines.Add($"Operations: {st.Operations} ({st.EmergencyOperations} emergency, {st.ElectiveOperations} planned)    Complications: {st.Complications}    Found something else: {st.NegativeOperations}");
        lines.Add($"Transferred out for lack of a theatre: {st.TheatreTransfers}");
        return lines;
    }

    public List<string> WaitingListSummary()
    {
        var st = _sim.State.Stats;
        var lines = new List<string>();
        int unbooked = St.WaitingList.Count(r => r.BookedDay == 0);
        double longest = St.WaitingList.Count == 0 ? 0 : St.WaitingList.Max(r => (Now - r.ReferredAt) / (double)SimulationClock.SecondsPerDay);
        lines.Add($"Waiting list: {St.WaitingList.Count} ({unbooked} not yet booked). Longest wait {longest:0.0} days (target {Cfg.WaitingListTargetDays:0}).");
        lines.Add($"GP referrals: {st.Referrals}    Day cases home the same day: {st.DayCases}    Cancelled on the day: {st.Cancellations}");
        return lines;
    }

    /// <summary>Lines about one patient's operation, for the patient panel.</summary>
    public List<string> PatientLines(Patient p)
    {
        var lines = new List<string>();
        if (p.ProcedureId == "") return lines;
        var proc = _sim.Db.Procedures[p.ProcedureId];
        lines.Add($"{proc.Name} ({(proc.Anaesthetic == "general" ? "general anaesthetic" : "local anaesthetic")}, about {proc.Minutes} min){(p.Elective ? ", planned" : ", emergency")}");
        if (p.State == PatientState.AwaitingTheatre)
            lines.Add($"Waiting for theatre for {(Now - p.TheatreRequestedAt) / 60} min{(p.TheatreRoomId != 0 ? " (theatre ready, on the way)" : "")}");
        if (p.State == PatientState.InRecovery)
            lines.Add(Now < p.RecoveryUntil ? $"In recovery for another {(p.RecoveryUntil - Now) / 60} min" : "Awake: waiting to move on");
        if (p.Operated) lines.Add("Operation done");
        return lines;
    }
}
