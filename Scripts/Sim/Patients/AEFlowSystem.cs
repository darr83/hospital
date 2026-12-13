using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Medical;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Patients;

/// <summary>
/// The A&amp;E patient journey as a state machine: arrive, register, triage, wait by priority, be assessed,
/// have tests, be diagnosed, be treated, be observed, leave. Each patient is advanced once per game minute;
/// all waiting between steps is real queueing for rooms, beds and staff.
/// </summary>
public sealed class AEFlowSystem
{
    private const string Dept = "ae";
    private readonly Simulation _sim;

    public AEFlowSystem(Simulation sim) => _sim = sim;

    private long Now => _sim.State.TimeSeconds;

    // ---------------------------------------------------------------- minute update

    public void UpdateMinute()
    {
        foreach (var p in _sim.State.Patients.ToList()) UpdatePatient(p);
        ServeReception();
        CallTriage();
        AllocateTreatmentSpaces();
        ProcessLab();
    }

    internal void SetState(Patient p, PatientState state)
    {
        if (p.State == state) return;
        _sim.Contract.OnStateChange(p, p.State, state);
        p.State = state;
        p.StateSince = Now;
    }

    internal void Log(Patient p, string text) => p.History.Add(new HistoryEntry { Time = Now, Text = text });

    private void UpdatePatient(Patient p)
    {
        if (IsOnBedState(p.State) && _sim.FurnitureById(p.TreatmentFurnitureId) == null)
        {
            // The bed was removed or the room demolished: back to the queue, keeping the notes so far.
            _sim.Tasks.CancelForPatient(p.Id);
            _sim.Inpatient.ReleaseReservation(p);
            p.TaskId = 0;
            p.TreatmentFurnitureId = 0;
            p.RoomId = 0;
            SetState(p, PatientState.WaitingTreatment);
        }

        switch (p.State)
        {
            case PatientState.ToReception: UpdateToReception(p); break;
            case PatientState.QueueReception:
                if (ValidRoom(p.RoomId, "reception") == null) { p.RoomId = 0; SetState(p, PatientState.ToReception); }
                CheckGiveUp(p);
                break;
            case PatientState.ToDesk: UpdateAtDesk(p, TaskType.CheckIn, 3, PatientState.CheckingIn, PatientState.QueueReception); break;
            case PatientState.CheckingIn: RequireTask(p, PatientState.QueueReception); break;
            case PatientState.WaitingTriage:
                if (!p.OnErrand) EnsureWaitingSpot(p);
                CheckGiveUp(p);
                break;
            case PatientState.ToTriage: UpdateAtDesk(p, TaskType.Triage, 6, PatientState.InTriage, PatientState.WaitingTriage); break;
            case PatientState.InTriage: RequireTask(p, PatientState.WaitingTriage); break;
            case PatientState.AtAmbulanceBay: UpdateAtBay(p); break;
            case PatientState.ToHandover: UpdateToHandover(p); break;
            case PatientState.InHandover: RequireTask(p, PatientState.ToHandover); break;
            case PatientState.WaitingTreatment:
                if (!p.OnErrand && (p.FurnitureId == 0 || !IsHandoverTrolley(p.FurnitureId))) EnsureWaitingSpot(p);
                CheckGiveUp(p);
                break;
            case PatientState.ToTreatmentSpace: UpdateToTreatmentSpace(p); break;
            case PatientState.AwaitingAssessment:
            case PatientState.BeingAssessed:
                if (_sim.Tasks.ById(p.TaskId) == null) CreateAssessTask(p);
                break;
            case PatientState.AwaitingDecision: Decide(p); break;
            case PatientState.ToBloodRoom: UpdateToBloodRoom(p); break;
            case PatientState.ToImaging: UpdateToImaging(p); break;
            case PatientState.Imaging:
                if (_sim.Tasks.ById(p.TaskId) == null) { ReleaseSpot(p); SetState(p, PatientState.ReturningToBed); }
                break;
            case PatientState.BloodDraw:
            case PatientState.BedsideTest:
            case PatientState.Stabilising:
                if (_sim.Tasks.ById(p.TaskId) == null) { ReleaseSpot(p); SetState(p, PatientState.ReturningToBed); }
                break;
            case PatientState.ReturningToBed: UpdateReturningToBed(p); break;
            case PatientState.AwaitingResults: UpdateAwaitingResults(p); break;
            case PatientState.AwaitingDiagnosis:
                if (_sim.Tasks.ById(p.TaskId) == null) CreateBedsideTask(p, TaskType.Diagnose, 5, "doctor");
                break;
            case PatientState.AwaitingTreatment:
            case PatientState.BeingTreated:
                if (_sim.Tasks.ById(p.TaskId) == null) StartNextTreatment(p);
                break;
            case PatientState.Observation: UpdateObservation(p); break;
            case PatientState.Leaving: UpdateLeaving(p); break;
            case PatientState.Deceased:
                if (_sim.Tasks.ById(p.TaskId) == null) CreateCollectTask(p);
                break;
            case PatientState.BeingRemoved:
                if (_sim.Tasks.ById(p.TaskId) == null)
                {
                    p.CarriedById = 0;
                    SetState(p, PatientState.Deceased);
                }
                break;
        }
    }

    private static bool IsOnBedState(PatientState s) => (s >= PatientState.AwaitingAssessment && s <= PatientState.AwaitingBed) || s == PatientState.AwaitingTheatre;

    private void RequireTask(Patient p, PatientState fallback)
    {
        if (_sim.Tasks.ById(p.TaskId) != null) return;
        p.TaskId = 0;
        if (fallback != PatientState.ToHandover) ReleaseSpot(p);
        SetState(p, fallback);
    }

    // ---------------------------------------------------------------- rooms and spots

    private Room? ValidRoom(int roomId, string function)
    {
        var room = _sim.RoomById(roomId);
        if (room == null || _sim.Db.Rooms[room.DefId].Function != function) return null;
        return room.Status == RoomStatus.Operational ? room : null;
    }

    private bool InRoom(Patient p, Room room) => _sim.Grid.RoomIdAt(p.Tile.X, p.Tile.Y) == room.Id;

    private FurnitureDefinition Def(FurnitureInstance f) => _sim.Db.Furniture[f.DefId];

    private bool IsHandoverTrolley(int furnitureId)
    {
        var f = _sim.FurnitureById(furnitureId);
        return f != null && Def(f).Tags.Contains("handover_space");
    }

    internal void ReleaseSpot(Patient p)
    {
        var f = _sim.FurnitureById(p.FurnitureId);
        if (f != null && f.OccupantId == p.Id) f.OccupantId = 0;
        p.FurnitureId = 0;
    }

    internal void ReleaseBed(Patient p)
    {
        var f = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (f != null && f.OccupantId == p.Id) f.OccupantId = 0;
        p.TreatmentFurnitureId = 0;
    }

    internal void HopOnto(Patient p, FurnitureInstance f)
    {
        var (w, h) = FurnitureGeometry.Size(Def(f), f.Rotation);
        _sim.Movement.Stop(p);
        p.X = f.X + w / 2f;
        p.Y = f.Y + h / 2f;
    }

    /// <summary>
    /// Sends a patient walking. Somebody lying on a bed or trolley first gets up onto the tile beside it,
    /// because the bed itself may be boxed in by the wall and other furniture.
    /// </summary>
    internal bool Walk(Patient p, TilePos goal)
    {
        if (_sim.Grid.InBounds(p.Tile.X, p.Tile.Y))
        {
            int idx = _sim.Grid.Index(p.Tile.X, p.Tile.Y);
            var under = _sim.Grid.Blocked[idx] ? _sim.FurnitureById(_sim.Grid.FurnitureAt[idx]) : null;
            if (under != null) _sim.Movement.Place(p, BedsideTile(under));
        }
        return _sim.Movement.MoveTo(p, goal);
    }

    internal TilePos BedsideTile(FurnitureInstance bed) =>
        FurnitureGeometry.AccessTile(Def(bed), bed, "staff") ?? new TilePos(bed.X, bed.Y);

    // ---------------------------------------------------------------- reception

    private void UpdateToReception(Patient p)
    {
        var room = ValidRoom(p.RoomId, "reception");
        if (room == null)
        {
            room = _sim.RoomsWithFunction("reception", operationalOnly: true)
                .OrderBy(r => _sim.State.Patients.Count(x => x.RoomId == r.Id)).FirstOrDefault();
            if (room == null) { CheckGiveUp(p); return; }
            p.RoomId = room.Id;
            var spot = _sim.FindStandingTile(room);
            if (spot.HasValue) Walk(p, spot.Value);
            return;
        }
        if (p.HasTarget) { CheckGiveUp(p); return; }
        if (InRoom(p, room)) SetState(p, PatientState.QueueReception);
        else
        {
            var spot = _sim.FindStandingTile(room);
            if (spot.HasValue) Walk(p, spot.Value);
        }
    }

    private void ServeReception()
    {
        foreach (var room in _sim.RoomsWithFunction("reception", operationalOnly: true))
        {
            foreach (var staff in _sim.State.Staff)
            {
                if (staff.RoomId != room.Id || staff.TaskId != 0 || !_sim.StaffBehaviour.IsAtPost(staff)) continue;
                var desk = _sim.FurnitureById(staff.StationFurnitureId);
                if (desk == null || desk.OccupantId != 0) continue;
                var userTile = FurnitureGeometry.AccessTile(Def(desk), desk, "user");
                if (!userTile.HasValue) continue;
                var next = _sim.State.Patients
                    .Where(x => x.State == PatientState.QueueReception && x.RoomId == room.Id)
                    .OrderBy(x => x.ArrivedAt).FirstOrDefault();
                if (next == null) break;
                desk.OccupantId = next.Id;
                next.FurnitureId = desk.Id;
                SetState(next, PatientState.ToDesk);
                _sim.Movement.MoveTo(next, userTile.Value);
            }
        }
    }

    /// <summary>Shared by reception and triage: once the patient reaches the desk, the person stationed there starts work.</summary>
    private void UpdateAtDesk(Patient p, TaskType type, int minutes, PatientState working, PatientState fallback)
    {
        var desk = _sim.FurnitureById(p.FurnitureId);
        var room = desk == null ? null : _sim.RoomById(desk.RoomId);
        if (desk == null || room == null || room.Status != RoomStatus.Operational)
        {
            ReleaseSpot(p);
            _sim.Movement.Stop(p);
            SetState(p, fallback);
            return;
        }
        if (p.HasTarget) return;
        var userTile = FurnitureGeometry.AccessTile(Def(desk), desk, "user");
        if (userTile.HasValue && p.Tile != userTile.Value)
        {
            Walk(p, userTile.Value);
            return;
        }
        var task = _sim.Tasks.Create(type, p.Id, minutes, Math.Max(1, p.TriageCategory == 0 ? 3 : p.TriageCategory),
            p.Tile, stationRoomId: room.Id, stationFurnitureId: desk.Id);
        p.TaskId = task.Id;
        SetState(p, working);
    }

    // ---------------------------------------------------------------- waiting room and triage

    private void EnsureWaitingSpot(Patient p)
    {
        var current = _sim.RoomById(p.RoomId);
        if (current != null && _sim.Db.Rooms[current.DefId].Function == "waiting" && current.Status != RoomStatus.UnderConstruction)
        {
            if (!p.HasTarget && !InRoom(p, current))
            {
                var seat = _sim.FurnitureById(p.FurnitureId);
                var goal = seat != null ? new TilePos(seat.X, seat.Y) : _sim.FindStandingTile(current);
                if (goal.HasValue) Walk(p, goal.Value);
            }
            // Take a seat if one has come free.
            if (p.Standing && !p.HasTarget) TryTakeSeat(p, current);
            return;
        }

        ReleaseSpot(p);
        var room = _sim.RoomsWithFunction("waiting", operationalOnly: false)
            .Where(r => r.Status != RoomStatus.UnderConstruction && !r.ClosedByPlayer && _sim.Db.Rooms[r.DefId].DepartmentId is Dept or "shared")
            // Their own department's waiting room first; the shared waiting area takes the overflow.
            .OrderByDescending(r => FreeSeats(r) > 0).ThenByDescending(r => _sim.Db.Rooms[r.DefId].DepartmentId == Dept).ThenByDescending(r => FreeSeats(r)).FirstOrDefault();
        if (room == null) { p.RoomId = 0; return; }
        p.RoomId = room.Id;
        if (!TryTakeSeat(p, room))
        {
            p.Standing = true;
            var spot = _sim.FindStandingTile(room);
            if (spot.HasValue) Walk(p, spot.Value);
        }
    }

    private int FreeSeats(Room room) =>
        _sim.FurnitureIn(room.Id).Count(f => f.OccupantId == 0 && Def(f).Tags.Contains("seat"));

    private bool TryTakeSeat(Patient p, Room room)
    {
        var seat = _sim.FurnitureIn(room.Id)
            .Where(f => f.OccupantId == 0 && Def(f).Tags.Contains("seat"))
            .OrderBy(f => Math.Abs(f.X - p.Tile.X) + Math.Abs(f.Y - p.Tile.Y)).FirstOrDefault();
        if (seat == null) return false;
        seat.OccupantId = p.Id;
        p.FurnitureId = seat.Id;
        p.Standing = false;
        Walk(p, new TilePos(seat.X, seat.Y));
        return true;
    }

    private void CallTriage()
    {
        foreach (var room in _sim.RoomsWithFunction("triage", operationalOnly: true))
        {
            foreach (var staff in _sim.State.Staff)
            {
                if (staff.RoomId != room.Id || staff.TaskId != 0 || !_sim.StaffBehaviour.IsAtPost(staff)) continue;
                var desk = _sim.FurnitureById(staff.StationFurnitureId);
                if (desk == null || desk.OccupantId != 0) continue;
                var userTile = FurnitureGeometry.AccessTile(Def(desk), desk, "user");
                if (!userTile.HasValue) continue;
                var next = _sim.State.Patients.Where(x => x.State == PatientState.WaitingTriage && !x.OnErrand)
                    .OrderBy(x => x.RegisteredAt).FirstOrDefault();
                if (next == null) return;
                ReleaseSpot(next);
                desk.OccupantId = next.Id;
                next.FurnitureId = desk.Id;
                next.RoomId = room.Id;
                SetState(next, PatientState.ToTriage);
                _sim.Movement.MoveTo(next, userTile.Value);
            }
        }
    }

    // ---------------------------------------------------------------- ambulance arrivals

    private void UpdateAtBay(Patient p)
    {
        foreach (var room in _sim.RoomsWithFunction("handover", operationalOnly: true))
        {
            var trolley = _sim.FurnitureIn(room.Id).FirstOrDefault(f => f.OccupantId == 0 && Def(f).Tags.Contains("handover_space"));
            if (trolley == null) continue;
            ReleaseSpot(p); // frees the ambulance bay
            trolley.OccupantId = p.Id;
            p.FurnitureId = trolley.Id;
            p.RoomId = room.Id;
            SetState(p, PatientState.ToHandover);
            Walk(p, BedsideTile(trolley));
            return;
        }
    }

    private void UpdateToHandover(Patient p)
    {
        var trolley = _sim.FurnitureById(p.FurnitureId);
        if (trolley == null || !Def(trolley).Tags.Contains("handover_space"))
        {
            // Lost the trolley: treat as a walk-in who still needs registering.
            p.FurnitureId = 0;
            p.RoomId = 0;
            SetState(p, p.RegisteredAt == 0 ? PatientState.ToReception : PatientState.WaitingTreatment);
            return;
        }
        if (p.HasTarget) return;
        var beside = BedsideTile(trolley);
        bool onTrolley = Math.Abs(p.X - (trolley.X + FurnitureGeometry.Size(Def(trolley), trolley.Rotation).W / 2f)) < 0.01f
                         && _sim.Grid.FurnitureAt[_sim.Grid.Index(p.Tile.X, p.Tile.Y)] == trolley.Id;
        if (!onTrolley && p.Tile != beside)
        {
            Walk(p, beside);
            return;
        }
        HopOnto(p, trolley);
        var task = _sim.Tasks.Create(TaskType.Handover, p.Id, 8, 2, beside, departmentId: Dept, staffKind: "nurse");
        p.TaskId = task.Id;
        SetState(p, PatientState.InHandover);
    }

    // ---------------------------------------------------------------- treatment spaces

    private void AllocateTreatmentSpaces()
    {
        var rooms = _sim.RoomsWithFunction("treatment", operationalOnly: true).ToList();
        if (rooms.Count == 0) return;

        // Patients who have deteriorated in the wrong stream move up first (Minors to Majors, Majors to Resus).
        foreach (var p in _sim.State.Patients.Where(x => x.NeedsRestream).OrderBy(x => x.TriageCategory).ToList())
        {
            bool settled = p.State is PatientState.AwaitingAssessment or PatientState.AwaitingDecision or PatientState.AwaitingResults
                or PatientState.AwaitingDiagnosis or PatientState.AwaitingTreatment or PatientState.Observation;
            if (!IsOnBedState(p.State)) { p.NeedsRestream = false; continue; }
            if (!settled) continue;
            if (!rooms.Any(r => _sim.Db.Rooms[r.DefId].AcceptsCategories.Contains(p.TriageCategory))) { p.NeedsRestream = false; continue; }
            var (bed, bedRoom) = FindBed(rooms, p.TriageCategory, allowOverflow: false);
            if (bed == null || bedRoom == null) continue;
            _sim.Tasks.CancelForPatient(p.Id);
            p.TaskId = 0;
            ReleaseBed(p);
            p.NeedsRestream = false;
            bed.OccupantId = p.Id;
            p.TreatmentFurnitureId = bed.Id;
            p.RoomId = bedRoom.Id;
            Log(p, $"Moved to {_sim.Db.Rooms[bedRoom.DefId].Name}");
            SetState(p, PatientState.ToTreatmentSpace);
            Walk(p, BedsideTile(bed));
        }

        var waiting = _sim.State.Patients.Where(x => x.State == PatientState.WaitingTreatment && !x.OnErrand)
            .OrderBy(x => x.TriageCategory).ThenBy(x => x.TriagedAt).ToList();
        foreach (var p in waiting)
        {
            int cat = p.TriageCategory == 0 ? 4 : p.TriageCategory;
            var (bed, bedRoom) = FindBed(rooms, cat, allowOverflow: true);
            if (bed == null || bedRoom == null) continue;

            ReleaseSpot(p);
            p.Standing = false;
            bed.OccupantId = p.Id;
            p.TreatmentFurnitureId = bed.Id;
            p.RoomId = bedRoom.Id;
            if (p.TreatmentStartedAt == 0)
            {
                p.TreatmentStartedAt = Now;
                int waited = (int)((Now - p.ArrivedAt) / 60);
                _sim.State.Stats.TotalWaitMinutes += waited;
                _sim.State.Stats.WaitSamples++;
                Log(p, $"Called through to {_sim.Db.Rooms[bedRoom.DefId].Name} after waiting {waited} min");
            }
            SetState(p, PatientState.ToTreatmentSpace);
            Walk(p, BedsideTile(bed));
        }
    }

    /// <summary>A free bed in a room meant for this priority; or, when the hospital has no such room at all, in one that takes it as overflow.</summary>
    private (FurnitureInstance? Bed, Room? Room) FindBed(List<Room> rooms, int category, bool allowOverflow)
    {
        bool hasPrimary = rooms.Any(r => _sim.Db.Rooms[r.DefId].AcceptsCategories.Contains(category));
        foreach (var room in rooms)
        {
            var def = _sim.Db.Rooms[room.DefId];
            bool accepts = def.AcceptsCategories.Contains(category) || (allowOverflow && !hasPrimary && def.OverflowCategories.Contains(category));
            if (!accepts) continue;
            var bed = _sim.FurnitureIn(room.Id).FirstOrDefault(f => f.OccupantId == 0 && Def(f).Tags.Contains(def.CapacityTag));
            if (bed != null) return (bed, room);
        }
        return (null, null);
    }

    private void UpdateToTreatmentSpace(Patient p)
    {
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (bed == null)
        {
            p.TreatmentFurnitureId = 0;
            p.RoomId = 0;
            SetState(p, PatientState.WaitingTreatment);
            return;
        }
        if (p.HasTarget) return;
        var beside = BedsideTile(bed);
        if (p.Tile != beside)
        {
            Walk(p, beside);
            return;
        }
        HopOnto(p, bed);
        ResumeCare(p);
    }

    private void CreateAssessTask(Patient p)
    {
        int minutes = p.TriageCategory <= 2 ? 20 : p.TriageCategory == 3 ? 15 : 10;
        CreateBedsideTask(p, TaskType.Assess, minutes, "doctor");
    }

    private void CreateBedsideTask(Patient p, TaskType type, int minutes, string staffKind, string param = "")
    {
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (bed == null) return;
        var task = _sim.Tasks.Create(type, p.Id, minutes, p.TriageCategory == 0 ? 3 : p.TriageCategory, BedsideTile(bed),
            departmentId: Dept, staffKind: staffKind, param: param);
        p.TaskId = task.Id;
    }

    // ---------------------------------------------------------------- clinical decisions and tests

    /// <summary>Puts a patient who has just reached (or returned to) their bed back at the right point in their care.</summary>
    private void ResumeCare(Patient p)
    {
        if (!p.Examined || p.DiagnosisIllnessId == "" && p.Differential.Count == 0)
        {
            SetState(p, PatientState.AwaitingAssessment);
            CreateAssessTask(p);
        }
        else if (p.DiagnosisIllnessId == "")
        {
            bool waitingOnLab = _sim.State.LabOrders.Any(o => o.PatientId == p.Id);
            SetState(p, waitingOnLab ? PatientState.AwaitingResults : PatientState.AwaitingDecision);
        }
        else if (p.PendingTreatments.Count > 0) StartNextTreatment(p);
        else SetState(p, PatientState.Observation);
    }

    private void Decide(Patient p)
    {
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (bed == null) return;
        if (_sim.State.LabOrders.Any(o => o.PatientId == p.Id))
        {
            SetState(p, PatientState.AwaitingResults);
            return;
        }

        _sim.Clinical.Refresh(p);

        // Stabilising care first for anyone who is not well: it halves their decline while the workup continues.
        if (!p.StabilisingTried && p.Condition < 70 && p.Differential.Count > 0)
        {
            p.StabilisingTried = true;
            var suspect = _sim.Db.Illnesses[p.Differential[0].IllnessId];
            if (suspect.Stabilising.Count > 0)
            {
                var treatment = _sim.Db.Treatments[suspect.Stabilising[0]];
                CreateBedsideTask(p, TaskType.Stabilise, treatment.Minutes, "nurse", treatment.Id);
                SetState(p, PatientState.Stabilising);
                return;
            }
        }

        var action = _sim.Clinical.Next(p);
        switch (action.Kind)
        {
            case ClinicalActionKind.Test:
                if (action.Note != "") Log(p, action.Note);
                StartTest(p, _sim.Db.Tests[action.TestId]);
                break;
            case ClinicalActionKind.Transfer:
                TransferForMissingTest(p, action.Note);
                break;
            default:
                if (action.Note != "") Log(p, char.ToUpper(action.Note[0]) + action.Note[1..]);
                CreateBedsideTask(p, TaskType.Diagnose, 5, "doctor");
                SetState(p, PatientState.AwaitingDiagnosis);
                break;
        }
    }

    private void StartTest(Patient p, TestDefinition test)
    {
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        var bedRoom = bed == null ? null : _sim.RoomById(bed.RoomId);
        if (bed == null || bedRoom == null) return;
        p.PendingTestId = test.Id;
        Log(p, $"{test.Name} ordered");
        _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.TestOrdered, test.Name));
        var first = test.Steps[0];

        if (first.Room == "blood")
        {
            // Majors and Resus patients are too unwell to walk: a floor nurse takes blood at the bedside.
            if (!_sim.Db.Rooms[bedRoom.DefId].BedsideCare && TrySendToBloodRoom(p)) return;
            CreateBedsideTask(p, TaskType.BloodDrawBedside, first.Minutes, "nurse", test.Id);
            SetState(p, PatientState.BedsideTest);
            return;
        }
        if (first.Room != "bedside")
        {
            // Imaging: the patient goes to the scanner and comes back to their bed afterwards.
            SetState(p, PatientState.ToImaging);
            TryReserveScanner(p, test);
            return;
        }
        CreateBedsideTask(p, TaskType.BedsideTest, first.Minutes, "nurse", test.Id);
        SetState(p, PatientState.BedsideTest);
    }

    // ---------------------------------------------------------------- imaging (Radiology)

    /// <summary>Books a free scanner that somebody is running; the patient waits on their bed until one is free.</summary>
    private bool TryReserveScanner(Patient p, TestDefinition test)
    {
        var step = test.Steps[0];
        foreach (var room in _sim.RoomsWithFunction(step.Room, operationalOnly: true))
        {
            if (!_sim.State.Staff.Any(s => s.RoomId == room.Id && s.Available)) continue;
            var machine = _sim.FurnitureIn(room.Id).FirstOrDefault(f => f.OccupantId == 0 && step.Equipment.All(tag => Def(f).Tags.Contains(tag)));
            if (machine == null) continue;
            machine.OccupantId = p.Id;
            p.FurnitureId = machine.Id;
            var approach = FurnitureGeometry.AccessTile(Def(machine), machine, "user") ?? new TilePos(machine.X, machine.Y);
            Log(p, $"Taken to the {_sim.Db.Rooms[room.DefId].Name}");
            Walk(p, approach);
            return true;
        }
        return false;
    }

    private void UpdateToImaging(Patient p)
    {
        var test = _sim.Db.Tests.GetValueOrDefault(p.PendingTestId);
        if (test == null) { ReleaseSpot(p); SetState(p, PatientState.ReturningToBed); return; }
        var machine = _sim.FurnitureById(p.FurnitureId);
        if (machine == null)
        {
            p.FurnitureId = 0;
            if (TryReserveScanner(p, test)) return;
            // Nobody can scan now (closed overnight, or the room has gone): give up on this test after a while.
            if (Now - p.StateSince > 60 * 60 || !_sim.Clinical.Availability(test, p).Ok)
            {
                if (!p.UnavailableTests.Contains(test.Id)) p.UnavailableTests.Add(test.Id);
                Log(p, $"{test.Name} could not be done: {_sim.Clinical.Availability(test, p).Reason}");
                p.PendingTestId = "";
                SetState(p, PatientState.ReturningToBed);
            }
            return;
        }
        var room = _sim.RoomById(machine.RoomId);
        if (room == null || room.Status != RoomStatus.Operational) { ReleaseSpot(p); return; }
        if (p.HasTarget) return;
        var approach = FurnitureGeometry.AccessTile(Def(machine), machine, "user") ?? new TilePos(machine.X, machine.Y);
        if (p.Tile != approach && _sim.Grid.FurnitureAt[_sim.Grid.Index(p.Tile.X, p.Tile.Y)] != machine.Id)
        {
            Walk(p, approach);
            return;
        }
        HopOnto(p, machine);
        bool claimed = _sim.State.Staff.Any(s => s.StationFurnitureId == machine.Id);
        var task = _sim.Tasks.Create(TaskType.ImagingScan, p.Id, test.Steps[0].Minutes, Math.Max(1, p.TriageCategory), p.Tile,
            stationRoomId: room.Id, stationFurnitureId: claimed ? machine.Id : 0, param: test.Id);
        p.TaskId = task.Id;
        SetState(p, PatientState.Imaging);
    }

    /// <summary>A radiologist on duty in an open reporting room, if any.</summary>
    private bool ReporterAvailable(string function) =>
        _sim.RoomsWithFunction(function, operationalOnly: true).Any(r => _sim.State.Staff.Any(s => s.RoomId == r.Id && s.Available));

    private void CompleteScan(Patient p, WorkTask task, StaffMember staff)
    {
        var test = _sim.Db.Tests[task.Param];
        ReleaseSpot(p);
        _sim.State.Stats.Scans++;
        if (test.Steps.Count > 1 && ReporterAvailable(test.Steps[1].Room))
        {
            QueueLabOrder(p, test.Id);
            Log(p, $"{test.Name} taken by {staff.Name}; images sent to the radiologist");
        }
        else if (test.Steps.Count > 1)
        {
            // No radiologist on duty: the A&E doctor reads the images, and misses more.
            RecordResult(p, test, null, 2.5);
            Log(p, $"{test.Name} taken by {staff.Name}; read by the A&E doctor (no radiologist on duty)");
            _sim.State.Stats.ScansUnreported++;
        }
        else
        {
            RecordResult(p, test, staff, 1.0);
            Log(p, $"{test.Name} done and reported by {staff.Name}");
        }
        SetState(p, PatientState.ReturningToBed);
        UpdateReturningToBed(p);
    }

    private void RecordResult(Patient p, TestDefinition test, StaffMember? reader = null, double misreadScale = 1.0)
    {
        var result = _sim.Clinical.Result(p, test, reader, misreadScale);
        p.TestResults.RemoveAll(r => r.TestId == test.Id);
        p.TestResults.Add(result);
        p.PendingTestId = "";
        _sim.Finance.Spend(FinanceCategory.Supplies, test.Cost, Dept);
        _sim.Clinical.Refresh(p);
        Log(p, $"{test.Name}: {(result.Positive ? "abnormal" : "normal")}");
        _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.TestResulted, test.Name));
    }

    private bool TrySendToBloodRoom(Patient p)
    {
        foreach (var room in _sim.RoomsWithFunction("blood", operationalOnly: true))
        {
            var chairs = _sim.FurnitureIn(room.Id).Where(f => f.OccupantId == 0 && Def(f).Tags.Contains("phlebotomy_chair")).ToList();
            // Prefer the chair a phlebotomist actually works at.
            var chair = chairs.FirstOrDefault(c => _sim.State.Staff.Any(s => s.StationFurnitureId == c.Id)) ?? chairs.FirstOrDefault();
            if (chair == null) continue;
            chair.OccupantId = p.Id;
            p.FurnitureId = chair.Id;
            SetState(p, PatientState.ToBloodRoom);
            Walk(p, new TilePos(chair.X, chair.Y));
            return true;
        }
        return false;
    }

    private void UpdateToBloodRoom(Patient p)
    {
        var chair = _sim.FurnitureById(p.FurnitureId);
        var room = chair == null ? null : _sim.RoomById(chair.RoomId);
        if (chair == null || room == null || room.Status != RoomStatus.Operational)
        {
            ReleaseSpot(p);
            SetState(p, PatientState.ReturningToBed);
            return;
        }
        if (p.HasTarget) return;
        var seatTile = new TilePos(chair.X, chair.Y);
        if (p.Tile != seatTile)
        {
            Walk(p, seatTile);
            return;
        }
        bool claimed = _sim.State.Staff.Any(s => s.StationFurnitureId == chair.Id);
        var test = _sim.Db.Tests.GetValueOrDefault(p.PendingTestId);
        var task = _sim.Tasks.Create(TaskType.BloodDrawRoom, p.Id, test?.Steps[0].Minutes ?? 10, p.TriageCategory, p.Tile,
            stationRoomId: room.Id, stationFurnitureId: claimed ? chair.Id : 0, param: p.PendingTestId);
        p.TaskId = task.Id;
        SetState(p, PatientState.BloodDraw);
    }

    private void UpdateReturningToBed(Patient p)
    {
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (bed == null) return; // handled at the top of UpdatePatient next minute
        if (p.HasTarget) return;
        var beside = BedsideTile(bed);
        if (p.Tile != beside && _sim.Grid.FurnitureAt[_sim.Grid.Index(p.Tile.X, p.Tile.Y)] != bed.Id)
        {
            Walk(p, beside);
            return;
        }
        HopOnto(p, bed);
        ResumeCare(p);
    }

    private void UpdateAwaitingResults(Patient p)
    {
        foreach (var order in _sim.State.LabOrders.Where(o => o.PatientId == p.Id).ToList())
        {
            var test = _sim.Db.Tests[order.TestId];
            string where = ProcessRoom(test);
            if (order.State == LabOrderState.Done)
            {
                _sim.State.LabOrders.Remove(order);
                // Lab results are read by the patient's doctor; scan reports carry the radiologist's reading.
                RecordResult(p, test, where == "reporting" ? _sim.StaffById(order.ReaderId) : null);
            }
            else if (where == "reporting" && order.State == LabOrderState.Queued && Now - order.CreatedAt > 45 * 60 && !ReporterAvailable(where))
            {
                // The radiologist has gone home: the A&E doctor reads the images rather than leave the patient waiting.
                _sim.State.LabOrders.Remove(order);
                RecordResult(p, test, null, 2.5);
                _sim.State.Stats.ScansUnreported++;
                Log(p, $"{test.Name} read by the A&E doctor: no radiologist on duty");
            }
            else if (order.State == LabOrderState.Queued && Now - order.CreatedAt > 90 * 60
                     && !_sim.RoomsWithFunction(where, operationalOnly: true).Any())
            {
                // The lab has closed with the sample still waiting: carry on without the result.
                _sim.State.LabOrders.Remove(order);
                if (!p.UnavailableTests.Contains(test.Id)) p.UnavailableTests.Add(test.Id);
                p.PendingTestId = "";
                Log(p, $"{test.Name} abandoned: the lab closed before the sample was processed");
            }
        }
        if (!_sim.State.LabOrders.Any(o => o.PatientId == p.Id)) SetState(p, PatientState.AwaitingDecision);
    }

    /// <summary>Where the second step of a test happens: the Pathology Lab for samples, the reporting room for scans.</summary>
    private static string ProcessRoom(TestDefinition test) => test.Steps.Count > 1 ? test.Steps[1].Room : "lab";

    private void ProcessLab()
    {
        if (_sim.State.LabOrders.Count == 0) return;
        foreach (var order in _sim.State.LabOrders.Where(o => o.State == LabOrderState.Queued).OrderBy(o => o.CreatedAt).ToList())
        {
            var test = _sim.Db.Tests[order.TestId];
            string function = ProcessRoom(test);
            foreach (var room in _sim.RoomsWithFunction(function, operationalOnly: true))
            {
                int staffCount = _sim.State.Staff.Count(s => s.RoomId == room.Id && s.Available);
                int active = _sim.State.Tasks.Count(t => t.Type == TaskType.ProcessSample && t.StationRoomId == room.Id);
                if (active >= staffCount) continue;
                int minutes = test.Steps.Count > 1 ? test.Steps[1].Minutes : 30;
                var patient = _sim.PatientById(order.PatientId);
                int priority = patient == null || patient.TriageCategory == 0 ? 3 : patient.TriageCategory;
                _sim.Tasks.Create(TaskType.ProcessSample, 0, minutes, priority, new TilePos(room.X, room.Y), stationRoomId: room.Id, param: order.Id.ToString());
                order.State = LabOrderState.Processing;
                break;
            }
        }
        // If a sample was being processed when its task was lost (staff reassigned, lab demolished), queue it again.
        foreach (var order in _sim.State.LabOrders.Where(o => o.State == LabOrderState.Processing))
            if (!_sim.State.Tasks.Any(t => t.Type == TaskType.ProcessSample && t.Param == order.Id.ToString()))
                order.State = LabOrderState.Queued;
    }

    private void QueueLabOrder(Patient p, string testId)
    {
        _sim.State.LabOrders.Add(new LabOrder
        {
            Id = _sim.State.AllocateId(), PatientId = p.Id, TestId = testId, State = LabOrderState.Queued, CreatedAt = Now
        });
        _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.SampleTaken, _sim.Db.Tests[testId].Name));
    }

    // ---------------------------------------------------------------- player overrides

    /// <summary>"Accept diagnosis now": the doctor commits to the leading suspect without further tests.</summary>
    public bool RequestDiagnoseNow(int patientId)
    {
        var p = _sim.PatientById(patientId);
        if (p == null || !p.Examined || p.DiagnosisIllnessId != "") return false;
        p.ForceDiagnose = true;
        Log(p, "Manager asked the doctor to accept the leading diagnosis");
        return true;
    }

    /// <summary>"Order test": the named test is done next, if it is possible here.</summary>
    public bool RequestTest(int patientId, string testId)
    {
        var p = _sim.PatientById(patientId);
        if (p == null || !p.Examined || p.DiagnosisIllnessId != "" || !_sim.Db.Tests.TryGetValue(testId, out var test)) return false;
        if (!_sim.Clinical.IsOrderable(test) || !_sim.Clinical.Availability(test, p).Ok) return false;
        p.ForcedTestId = testId;
        return true;
    }

    // ---------------------------------------------------------------- treatment and disposition

    private void StartNextTreatment(Patient p)
    {
        if (p.PendingTreatments.Count == 0)
        {
            FinishTreatments(p);
            return;
        }
        var treatment = _sim.Db.Treatments[p.PendingTreatments[0]];
        var who = treatment.Staff[0];
        var role = _sim.Db.Roles[who.Role];
        int minRank = who.MinGrade == "" ? 1 : role.Grades.Find(g => g.Id == who.MinGrade)?.Rank ?? 1;
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (bed == null) return;
        var task = _sim.Tasks.Create(TaskType.Treat, p.Id, treatment.Minutes, p.TriageCategory == 0 ? 3 : p.TriageCategory,
            BedsideTile(bed), departmentId: Dept, staffKind: role.Kind, param: treatment.Id, minGradeRank: minRank);
        p.TaskId = task.Id;
        SetState(p, PatientState.AwaitingTreatment);
    }

    private void FinishTreatments(Patient p)
    {
        bool correct = p.DiagnosisIllnessId == p.IllnessId;
        if (p.FailedTreatments.Count > 0 && p.ReassessCount < 2)
        {
            // The treatment did not take even on the second attempt: escalate and try again.
            p.ReassessCount++;
            p.PendingTreatments = new List<string>(p.FailedTreatments);
            p.FailedTreatments.Clear();
            p.RetriedTreatments.Clear();
            if (p.TriageCategory > 1) p.TriageCategory--;
            Log(p, "Not responding to treatment: escalated");
            OnConditionBandChanged(p);
            StartNextTreatment(p);
            return;
        }

        p.Responding = correct && p.FailedTreatments.Count == 0;
        p.ConditionAfterTreatment = p.Condition;
        var diagnosed = _sim.Db.Illnesses[p.DiagnosisIllnessId];
        p.ObservationEndsAt = Now + diagnosed.ObservationMinutes * 60L;
        SetState(p, PatientState.Observation);
        if (diagnosed.ObservationMinutes > 0) Log(p, $"Under observation for {diagnosed.ObservationMinutes} min");
    }

    private void UpdateObservation(Patient p)
    {
        if (Now >= p.ObservationEndsAt)
        {
            Dispose(p);
            return;
        }
        // Still getting worse an hour after treatment started: the doctor thinks again.
        bool declining = !p.Responding && p.Condition < p.ConditionAfterTreatment - 0.5;
        if (declining && Now - p.CareStartedAt >= 3600 && p.ReassessCount < 2) Reassess(p);
    }

    private void Reassess(Patient p)
    {
        p.ReassessCount++;
        _sim.State.Stats.Reassessments++;
        Log(p, $"Still getting worse after treatment for {_sim.Db.Illnesses[p.DiagnosisIllnessId].Name}: doctor is reassessing");
        if (!p.FailedDiagnoses.Contains(p.DiagnosisIllnessId)) p.FailedDiagnoses.Add(p.DiagnosisIllnessId);
        p.DiagnosisIllnessId = "";
        p.DiagnosisConfidence = 0;
        p.PendingTreatments.Clear();
        p.CompletedTreatments.Clear();
        p.FailedTreatments.Clear();
        p.RetriedTreatments.Clear();
        p.ForceDiagnose = false;
        _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.ReassessmentStarted, p.Name));
        SetState(p, PatientState.AwaitingAssessment);
        CreateAssessTask(p);
    }

    /// <summary>Where the patient goes once A&amp;E has finished: home, home with follow-up, or on to a bed elsewhere.</summary>
    private void Dispose(Patient p)
    {
        var diagnosed = _sim.Db.Illnesses[p.DiagnosisIllnessId];
        bool correct = p.DiagnosisIllnessId == p.IllnessId;

        if (diagnosed.Disposition is "admit" or "surgery" || p.Condition < 50)
        {
            bool surgery = diagnosed.Disposition == "surgery";
            // A heart attack goes straight to the cath lab for a stent when Cardiology has one.
            if (!surgery && diagnosed.Surgery != null && _sim.Db.Procedures.TryGetValue(diagnosed.Surgery.Procedure, out var pci)
                && pci.IsDirect && _sim.Surgery.CanDo(pci.Id))
            {
                _sim.Surgery.RequestTheatre(p);
                return;
            }
            if (surgery && _sim.Surgery.CanOperate && diagnosed.Surgery != null)
            {
                _sim.Surgery.RequestTheatre(p);
                return;
            }
            if (!surgery && _sim.Inpatient.CanAdmit)
            {
                string level = p.Condition < _sim.Db.Surgery.IcuAdmitBelowCondition && _sim.Inpatient.HasLevel("icu") ? "icu" : diagnosed.AdmitLevel;
                _sim.Inpatient.RequestBed(p, level);
                return;
            }
            // Until wards and theatres exist, patients who need them are stabilised and transferred to another hospital.
            string why = surgery ? "needs surgery" : "needs admitting";
            string lacking = surgery ? "no theatres yet" : _sim.Departments.IsUnlocked("inpatient") ? "its wards are not open" : "no inpatient beds yet";
            Log(p, $"{char.ToUpper(why[0]) + why[1..]}: transferred to another hospital (this hospital has {lacking})");
            _sim.State.Stats.TransferredOut++;
            _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.PatientTransferredOut, why));
            Finish(p, PatientOutcome.TransferredOut, paid: true);
            return;
        }

        // A clinic follow-up: an A&E nurse books it in the clinic calendar before the patient goes home.
        bool wantsClinic = diagnosed.FollowUpClinic != "" &&
                           (diagnosed.Disposition == "follow_up" || (diagnosed.FollowUpChance > 0 && _sim.Rng.Chance(diagnosed.FollowUpChance)));
        if (wantsClinic && _sim.Outpatients.StartAEBooking(p, diagnosed.FollowUpClinic))
        {
            Log(p, $"Needs a {_sim.Db.Clinics[diagnosed.FollowUpClinic].Name} appointment: a nurse is booking it");
            return;
        }
        if (diagnosed.Disposition == "follow_up")
        {
            _sim.State.FollowUps.Add(new FollowUpRequest { PatientName = p.Name, IllnessId = diagnosed.Id, ClinicId = diagnosed.FollowUpClinic, RequestedAt = Now });
            _sim.State.Stats.FollowUpsRequested++;
            Log(p, "Discharged; outpatient follow-up requested");
            if (!correct) _sim.Outcomes.ScheduleBounceBack(p);
            Finish(p, PatientOutcome.FollowUpArranged, paid: true);
            return;
        }

        bool well = p.Responding && p.Condition >= 70;
        Log(p, well ? "Recovered and discharged home" : "Discharged home with advice");
        if (!correct) _sim.Outcomes.ScheduleBounceBack(p);
        Finish(p, well ? PatientOutcome.Recovered : PatientOutcome.Improved, paid: true);
    }

    private void TransferForMissingTest(Patient p, string why)
    {
        Log(p, $"Transferred to another hospital: {why}");
        _sim.State.Stats.TransferredOut++;
        _sim.State.Reputation = Math.Max(0, _sim.State.Reputation - 0.5);
        _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.PatientTransferredOut, why));
        _sim.Events.Publish(new AlertEvent($"{p.Name} was transferred out: {why}", AlertLevel.Warning));
        Finish(p, PatientOutcome.TransferredOut, paid: false);
    }

    /// <summary>Pays A&amp;E for the attendance (or records it as lost or unpaid). Done once, at admission for inpatients.</summary>
    internal void ChargeAttendance(Patient p, bool paid)
    {
        p.AttendanceCharged = true;
        int category = p.TriageCategory == 0 ? 4 : p.TriageCategory;
        double tariff = _sim.Db.Settings.TariffByCategory[category - 1];
        if (!paid) _sim.State.Finance.LostToTransfers += tariff;
        else if (p.IsBounceBack) _sim.State.Finance.UnpaidRepeatAttendances += tariff; // repeat attendances are not paid for
        else _sim.Finance.Earn(FinanceCategory.EmergencyActivity, tariff, Dept);
    }

    internal void Finish(Patient p, PatientOutcome outcome, bool paid)
    {
        p.Outcome = outcome;
        if (!p.AttendanceCharged) ChargeAttendance(p, paid);

        p.Satisfaction = _sim.Outcomes.FinalSatisfaction(p);
        _sim.State.Stats.Treated++;
        _sim.State.Stats.TreatedToday++;
        if (outcome != PatientOutcome.TransferredOut)
            _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.PatientDischarged, outcome.ToString()));
        StartLeaving(p);
        if (outcome is PatientOutcome.Recovered or PatientOutcome.Improved or PatientOutcome.FollowUpArranged && p.DiagnosisIllnessId != "")
            _sim.Pharmacy.OnDischarged(p, _sim.Db.Illnesses[p.DiagnosisIllnessId].TakeHome);
    }

    /// <summary>Sends a patient home without completing care (a cancelled planned operation).</summary>
    internal void SendHome(Patient p) => StartLeaving(p);

    private void StartLeaving(Patient p)
    {
        _sim.Tasks.CancelForPatient(p.Id);
        _sim.Inpatient.ReleaseReservation(p);
        _sim.Inpatient.EndBathroomTrip(p);
        _sim.Surgery.Release(p);
        _sim.Outpatients.Release(p);
        p.TaskId = 0;
        ReleaseSpot(p);
        ReleaseBed(p);
        _sim.State.LabOrders.RemoveAll(o => o.PatientId == p.Id);
        _sim.Reputation.OnPatientFinished(p);
        SetState(p, PatientState.Leaving);
        Walk(p, _sim.SiteEntrance);
    }

    private void CheckGiveUp(Patient p)
    {
        if (p.ArrivalSource != ArrivalSource.WalkIn) return;
        if (p.TriageCategory != 0 && p.TriageCategory < 4) return;
        if (Now - p.ArrivedAt < _sim.Db.Settings.LeaveWithoutBeingSeenMinutes * 60L) return;
        p.Outcome = PatientOutcome.LeftWithoutBeingSeen;
        p.Satisfaction = _sim.Outcomes.FinalSatisfaction(p);
        _sim.State.Stats.LeftWithoutBeingSeen++;
        Log(p, "Gave up waiting and left without being seen");
        _sim.Events.Publish(new AlertEvent($"{p.Name} left without being seen after a long wait", AlertLevel.Warning));
        StartLeaving(p);
    }

    private void UpdateLeaving(Patient p)
    {
        if (p.PrescriptionStage != 0) return; // collecting a prescription first (PharmacySystem)
        bool gone = !p.HasTarget && p.Tile == _sim.SiteEntrance;
        // Somebody walled in with no way out is escorted off site rather than left forever.
        bool trapped = Now - p.StateSince > 4 * 3600;
        if (!gone && !trapped)
        {
            if (!p.HasTarget) Walk(p, _sim.SiteEntrance);
            return;
        }
        Archive(p);
    }

    /// <summary>Files the patient's record (revealing the true illness) and removes them from the site.</summary>
    internal void Archive(Patient p)
    {
        var illness = _sim.Db.Illnesses[p.IllnessId];
        _sim.State.PatientRecords.Add(new PatientRecord
        {
            Id = p.Id, Name = p.Name, Age = p.Age, Illness = illness.Name, Severity = p.Severity,
            Diagnosis = p.DiagnosisIllnessId == "" ? "None" : _sim.Db.Illnesses[p.DiagnosisIllnessId].Name,
            DiagnosisCorrect = p.DiagnosisIllnessId == p.IllnessId, TriageCategory = p.TriageCategory, Outcome = p.Outcome,
            ArrivedAt = p.ArrivedAt, LeftAt = Now, Satisfaction = p.Satisfaction, History = p.History,
            WaitMinutes = (int)(((p.TreatmentStartedAt != 0 ? p.TreatmentStartedAt : Now) - p.ArrivedAt) / 60)
        });
        if (_sim.State.PatientRecords.Count > 150) _sim.State.PatientRecords.RemoveAt(0);
        _sim.Tasks.CancelForPatient(p.Id);
        ReleaseSpot(p);
        ReleaseBed(p);
        _sim.State.Patients.Remove(p);
        _sim.Events.Publish(new PatientLeftEvent(p.Id));
    }

    // ---------------------------------------------------------------- deterioration and death

    /// <summary>The patient has dropped a condition band: reprioritise, and move them up a stream if they are in the wrong one.</summary>
    public void OnConditionBandChanged(Patient p)
    {
        Log(p, $"Condition worsening: now priority {Medical.PatientTriageSystem.CategoryNames[p.TriageCategory]}");
        _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.ConditionBandChanged, p.TriageCategory.ToString()));
        if (!IsOnBedState(p.State)) return;
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        var room = bed == null ? null : _sim.RoomById(bed.RoomId);
        if (room == null) return;
        if (!_sim.Db.Rooms[room.DefId].AcceptsCategories.Contains(p.TriageCategory)) p.NeedsRestream = true;
    }

    public void OnPatientDied(Patient p)
    {
        if (Inpatient.InpatientSystem.IsWardState(p.State)) _sim.State.Stats.WardDeaths++;
        _sim.Tasks.CancelForPatient(p.Id);
        _sim.Inpatient.ReleaseReservation(p);
        _sim.Inpatient.EndBathroomTrip(p);
        _sim.Surgery.Release(p);
        p.CarriedById = 0;
        p.TaskId = 0;
        _sim.Movement.Stop(p);
        _sim.State.LabOrders.RemoveAll(o => o.PatientId == p.Id);
        p.DiedAt = Now;
        p.Outcome = PatientOutcome.Died;
        _sim.Contract.OnPatientDied(p);
        p.NeedsRestream = false;
        SetState(p, PatientState.Deceased);
        Log(p, "Died");

        bool waitedTooLong = _sim.Outcomes.OverTargetRatio(p) > 0;
        _sim.State.Stats.Deaths++;
        _sim.State.Reputation = Math.Max(0, _sim.State.Reputation - (waitedTooLong ? 4 : 2));
        p.Satisfaction = 0;
        foreach (int id in new[] { p.AssignedDoctorId, p.AssignedNurseId })
            if (_sim.StaffById(id) is { } staff) staff.Morale = Math.Max(0, staff.Morale - 10);

        _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.PatientDied, p.Name));
        string where = _sim.LocationName(p);
        _sim.Events.Publish(new AlertEvent($"{p.Name} has died {(where == "Outside" ? "outside the hospital" : "in " + where)}{(waitedTooLong ? " after waiting longer than their priority allows" : "")}", AlertLevel.Problem));
        if (!_sim.State.Staff.Any(s => s.RoleId == "porter"))
            _sim.Events.Publish(new AlertEvent("A porter is needed to move the deceased patient. Hire one from the Staff screen.", AlertLevel.Problem));
        CreateCollectTask(p);
    }

    private void CreateCollectTask(Patient p)
    {
        var resting = _sim.FurnitureById(p.TreatmentFurnitureId) ?? _sim.FurnitureById(p.FurnitureId);
        var target = p.Tile;
        if (resting != null && Def(resting).Blocking) target = BedsideTile(resting);
        var task = _sim.Tasks.Create(TaskType.CollectDeceased, p.Id, 5, 2, target, roleId: "porter");
        p.TaskId = task.Id;
    }

    /// <summary>Keeps a covered stretcher with the porter who is wheeling it.</summary>
    public void StepCarried()
    {
        foreach (var p in _sim.State.Patients)
        {
            if (p.CarriedById == 0) continue;
            var porter = _sim.StaffById(p.CarriedById);
            if (porter == null) { p.CarriedById = 0; continue; }
            p.X = porter.X;
            p.Y = porter.Y;
        }
    }

    // ---------------------------------------------------------------- task callbacks

    public void OnTaskStarted(WorkTask task, StaffMember staff)
    {
        var p = _sim.PatientById(task.PatientId);
        if (p == null) return;
        string kind = _sim.Db.Roles[staff.RoleId].Kind;
        if (kind == "doctor") p.AssignedDoctorId = staff.Id;
        else if (kind == "nurse") p.AssignedNurseId = staff.Id;
        if (task.Type == TaskType.Assess) SetState(p, PatientState.BeingAssessed);
        else if (task.Type == TaskType.Treat)
        {
            SetState(p, PatientState.BeingTreated);
            _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.TreatmentStarted, _sim.Db.Treatments[task.Param].Name));
        }
    }

    public void OnTaskCompleted(WorkTask task, StaffMember staff)
    {
        if (task.Type == TaskType.ProcessSample)
        {
            var order = _sim.State.LabOrders.FirstOrDefault(o => o.Id.ToString() == task.Param);
            if (order != null)
            {
                order.State = LabOrderState.Done;
                order.ReaderId = staff.Id;
            }
            return;
        }

        var p = _sim.PatientById(task.PatientId);
        if (p == null) return;
        p.TaskId = 0;

        switch (task.Type)
        {
            case TaskType.CheckIn:
                p.RegisteredAt = Now;
                Log(p, $"Checked in at reception by {staff.Name}");
                ReleaseSpot(p);
                p.RoomId = 0;
                SetState(p, PatientState.WaitingTriage);
                EnsureWaitingSpot(p);
                break;

            case TaskType.Triage:
                CompleteTriage(p, staff, "Triaged");
                ReleaseSpot(p);
                p.RoomId = 0;
                SetState(p, PatientState.WaitingTreatment);
                EnsureWaitingSpot(p);
                break;

            case TaskType.Handover:
                p.RegisteredAt = Now;
                CompleteTriage(p, staff, "Ambulance handover");
                SetState(p, PatientState.WaitingTreatment);
                break;

            case TaskType.Assess:
                _sim.Clinical.Examine(p, staff);
                _sim.Clinical.Refresh(p);
                string seen = string.Join(", ", p.KnownSymptoms.Select(s => _sim.Db.Symptoms[s].Name.ToLowerInvariant()));
                Log(p, $"Examined by {staff.Name}. Findings so far: {seen}");
                SetState(p, PatientState.AwaitingDecision);
                break;

            case TaskType.Stabilise:
                var care = _sim.Db.Treatments[task.Param];
                _sim.Pharmacy.ChargeTreatment(care, Dept, p);
                // It only helps if it suits what the patient really has.
                if (_sim.Db.Illnesses[p.IllnessId].Stabilising.Contains(care.Id)) p.Stabilised = true;
                Log(p, $"{care.Name} given by {staff.Name} while the workup continues");
                SetState(p, PatientState.AwaitingDecision);
                break;

            case TaskType.BloodDrawBedside:
                QueueLabOrder(p, task.Param);
                Log(p, $"Blood taken at the bedside by {staff.Name}");
                SetState(p, PatientState.AwaitingResults);
                break;

            case TaskType.BloodDrawRoom:
                QueueLabOrder(p, task.Param);
                Log(p, $"Blood taken in the Blood Room by {staff.Name}");
                ReleaseSpot(p);
                SetState(p, PatientState.ReturningToBed);
                UpdateReturningToBed(p);
                break;

            case TaskType.ImagingScan:
                CompleteScan(p, task, staff);
                break;

            case TaskType.BedsideTest:
                RecordResult(p, _sim.Db.Tests[task.Param]);
                SetState(p, PatientState.AwaitingDecision);
                break;

            case TaskType.Diagnose:
                _sim.Clinical.Refresh(p);
                if (p.Differential.Count == 0) { SetState(p, PatientState.AwaitingDecision); break; }
                p.ForceDiagnose = false;
                p.DiagnosisIllnessId = p.Differential[0].IllnessId;
                p.DiagnosisConfidence = p.Differential[0].Confidence;
                _sim.State.Stats.DiagnosesMade++;
                if (p.DiagnosisIllnessId == p.IllnessId) _sim.State.Stats.DiagnosesCorrect++;
                Log(p, $"Diagnosed with {_sim.Db.Illnesses[p.DiagnosisIllnessId].Name} ({p.DiagnosisConfidence:P0} certain) by {staff.Name}");
                _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.DiagnosisMade, _sim.Db.Illnesses[p.DiagnosisIllnessId].Name));
                p.PendingTreatments = _sim.Db.Illnesses[p.DiagnosisIllnessId].Treatments.Select(t => t.Id).ToList();
                p.CompletedTreatments.Clear();
                p.FailedTreatments.Clear();
                p.RetriedTreatments.Clear();
                p.CareStartedAt = Now;
                StartNextTreatment(p);
                break;

            case TaskType.Treat:
                var treatment = _sim.Db.Treatments[task.Param];
                _sim.Pharmacy.ChargeTreatment(treatment, Dept, p);
                bool waived = staff.GradeRank < task.MinGradeRank;
                bool matches = _sim.Db.Illnesses[p.IllnessId].Treatments.Any(t => t.Id == treatment.Id);
                bool worked = _sim.Treatment.Apply(p, treatment, staff, waived);
                if (worked || !matches)
                {
                    // A treatment that does not suit the true illness simply has no effect; nobody can tell yet.
                    p.PendingTreatments.Remove(treatment.Id);
                    p.CompletedTreatments.Add(treatment.Id);
                    Log(p, $"{treatment.Name} given by {staff.Name}{(waived ? " (no senior doctor available)" : "")}");
                }
                else if (!p.RetriedTreatments.Contains(treatment.Id))
                {
                    p.RetriedTreatments.Add(treatment.Id);
                    Log(p, $"{treatment.Name} by {staff.Name} did not work: repeating");
                }
                else
                {
                    p.PendingTreatments.Remove(treatment.Id);
                    p.FailedTreatments.Add(treatment.Id);
                    Log(p, $"{treatment.Name} failed a second time");
                }
                _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.TreatmentCompleted, treatment.Name));
                StartNextTreatment(p);
                break;

            case TaskType.CollectDeceased:
                ReleaseSpot(p);
                ReleaseBed(p);
                p.CarriedById = staff.Id;
                SetState(p, PatientState.BeingRemoved);
                Log(p, $"Taken from the department on a covered stretcher by {staff.Name}");
                // To the Mortuary, or off site when there is none (or it is full).
                var dest = _sim.Mortuary.Destination(p);
                var transport = _sim.Tasks.Create(TaskType.TransportDeceased, p.Id, 1, 2, dest, roleId: "porter");
                transport.StaffId = staff.Id;
                transport.State = TaskState.StaffTravelling;
                staff.TaskId = transport.Id;
                p.TaskId = transport.Id;
                _sim.Movement.MoveTo(staff, dest);
                break;

            case TaskType.TransportDeceased:
                if (p.MortuaryFridgeId != 0) _sim.Mortuary.Store(p, staff);
                _sim.Events.Publish(new BodyRemovedEvent(p.X, p.Y));
                p.CarriedById = 0;
                _sim.Reputation.OnPatientFinished(p);
                Archive(p);
                break;
        }
    }

    private void CompleteTriage(Patient p, StaffMember nurse, string verb)
    {
        _sim.Triage.Record(p, "reported");
        _sim.Triage.Record(p, "obs");
        _sim.Finance.Spend(FinanceCategory.Supplies, _sim.Db.Tests.TryGetValue("obs", out var obs) ? obs.Cost : 0, Dept);
        p.TriageCategory = _sim.Triage.Assign(p, nurse);
        p.TriagedAt = Now;
        _sim.Clinical.Refresh(p);
        string symptoms = string.Join(", ", p.KnownSymptoms.Select(s => _sim.Db.Symptoms[s].Name.ToLowerInvariant()));
        Log(p, $"{verb} by {nurse.Name}: priority {Medical.PatientTriageSystem.CategoryNames[p.TriageCategory]}. Reports {symptoms}");
        _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.TriageCompleted, p.TriageCategory.ToString()));
    }

    // ---------------------------------------------------------------- layout changes

    /// <summary>Called after rooms or furniture change so nobody keeps a reservation on something that has gone.</summary>
    public void ValidateReferences()
    {
        foreach (var f in _sim.State.Furniture)
            if (f.OccupantId != 0 && _sim.PatientById(f.OccupantId) == null) f.OccupantId = 0;

        foreach (var task in _sim.State.Tasks.ToList())
        {
            bool roomGone = task.StationRoomId != 0 && _sim.RoomById(task.StationRoomId) == null;
            bool deskGone = task.StationFurnitureId != 0 && _sim.FurnitureById(task.StationFurnitureId) == null;
            if (roomGone || deskGone) _sim.Tasks.Cancel(task.Id);
        }

        foreach (var p in _sim.State.Patients)
        {
            if (p.FurnitureId != 0 && _sim.FurnitureById(p.FurnitureId) == null) p.FurnitureId = 0;
            if (p.RoomId != 0 && _sim.RoomById(p.RoomId) == null) p.RoomId = 0;
        }
    }

    public static string StateText(PatientState s) => s switch
    {
        PatientState.ToReception => "Walking to reception",
        PatientState.QueueReception => "Queueing at reception",
        PatientState.ToDesk or PatientState.CheckingIn => "Checking in",
        PatientState.WaitingTriage => "Waiting for triage",
        PatientState.ToTriage or PatientState.InTriage => "In triage",
        PatientState.AtAmbulanceBay => "In ambulance, waiting for handover space",
        PatientState.ToHandover or PatientState.InHandover => "Ambulance handover",
        PatientState.WaitingTreatment => "Waiting for a treatment space",
        PatientState.ToTreatmentSpace => "Going to treatment space",
        PatientState.AwaitingAssessment => "Waiting for a doctor",
        PatientState.BeingAssessed => "Being examined",
        PatientState.AwaitingDecision => "Doctor deciding next step",
        PatientState.Stabilising => "Receiving stabilising care",
        PatientState.ToBloodRoom => "Going for a blood test",
        PatientState.BloodDraw => "Having blood taken",
        PatientState.ToImaging => "Going for a scan",
        PatientState.Imaging => "Having a scan",
        PatientState.BedsideTest => "Having a test at the bedside",
        PatientState.ReturningToBed => "Returning to bed",
        PatientState.AwaitingResults => "Waiting for lab results",
        PatientState.AwaitingDiagnosis => "Waiting for diagnosis",
        PatientState.AwaitingTreatment => "Waiting for treatment",
        PatientState.BeingTreated => "Being treated",
        PatientState.Observation => "Under observation",
        PatientState.AwaitingBed => "Admitted: waiting for a ward bed",
        PatientState.ToWard => "Going up to the ward",
        PatientState.OnWard => "On the ward",
        PatientState.AwaitingTheatre => "Waiting for theatre or the cath lab",
        PatientState.BookingFollowUp => "Follow-up being booked",
        PatientState.OpArriving => "Arriving for an appointment",
        PatientState.OpQueue => "Queueing at Outpatients Reception",
        PatientState.OpCheckingIn => "Checking in",
        PatientState.OpToWaiting => "Going to the waiting room",
        PatientState.OpWaiting => "Waiting for their appointment",
        PatientState.OpToClinic => "Going into clinic",
        PatientState.OpConsulting => "In consultation",
        PatientState.OpToTest => "Going for a test",
        PatientState.OpTest => "Having a test",
        PatientState.OpToSleepStudy => "Arriving for an overnight sleep study",
        PatientState.OpSleepStudy => "Asleep: overnight sleep study",
        PatientState.ToAnaesthetic => "Going to the anaesthetic room",
        PatientState.Anaesthetic => "Being anaesthetised",
        PatientState.ToTheatre => "Going into theatre",
        PatientState.InTheatre => "In theatre",
        PatientState.ToRecovery => "Going to recovery",
        PatientState.InRecovery => "In recovery",
        PatientState.ElectiveArriving => "Arriving for a planned operation",
        PatientState.ElectiveWaiting => "Waiting in Day Surgery",
        PatientState.ElectiveCheck => "Pre-op checks",
        PatientState.ToProcedure => "Going to the procedure room",
        PatientState.InProcedure => "Having a procedure",
        PatientState.ToDischargeLounge => "Going to the discharge lounge",
        PatientState.InDischargeLounge => "In the discharge lounge",
        PatientState.WardTrip => "Using the ward bathroom",
        PatientState.ReturningToWardBed => "Returning to their ward bed",
        PatientState.Deceased => "Died: awaiting a porter",
        PatientState.BeingRemoved => "Being taken away on a covered stretcher",
        PatientState.MatArriving => "In labour: making her way to Maternity",
        PatientState.MatAssessment => "Being checked by a midwife",
        PatientState.MatWaitingRoom => "In labour: waiting for a delivery room",
        PatientState.ToDeliveryRoom => "Going to a delivery room",
        PatientState.InLabour => "In labour in the delivery room",
        PatientState.AfterBirth => "Resting with her new baby",
        PatientState.BabyWithMum => "Newborn, with mum",
        PatientState.BabyToNicu => "Newborn: waiting for the neonatal unit",
        PatientState.BabyInNicu => "In an incubator on the NICU",
        PatientState.BabyToMum => "Going back to mum",
        PatientState.Leaving => "Leaving",
        _ => s.ToString()
    };
}
