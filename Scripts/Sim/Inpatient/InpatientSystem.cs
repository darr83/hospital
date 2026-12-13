using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Inpatient;

/// <summary>One ward bed and who is in it (or has it reserved), for the screens.</summary>
public sealed record WardBedInfo(FurnitureInstance Bed, Room Room, Patient? Patient, bool Reserved, string Level);

/// <summary>
/// Inpatient care. A&amp;E asks for a bed when a patient needs admitting; the patient keeps their A&amp;E bed until a
/// ward bed is free (so a full hospital backs up into A&amp;E), then a porter wheels them up. On the ward, nurses
/// check observations and give medicines on drug rounds, a doctor sees everyone on the morning ward round and
/// is called sooner if a patient deteriorates. Patients recover over a few days and are discharged on the ward
/// round once they are well, collecting their take-home medicines on the way out.
/// </summary>
public sealed class InpatientSystem
{
    public const string Dept = "inpatient";
    private readonly Simulation _sim;

    public InpatientSystem(Simulation sim) => _sim = sim;

    private InpatientSettings Cfg => _sim.Db.Inpatient;
    private SurgerySettings Crit => _sim.Db.Surgery;
    private long Now => _sim.State.TimeSeconds;
    private AEFlowSystem AE => _sim.AEFlow;

    public static bool IsWardState(PatientState s) => s is PatientState.ToWard or PatientState.OnWard or PatientState.WardTrip or PatientState.ReturningToWardBed;

    public static bool IsWardTask(TaskType t) => t is TaskType.CollectForWard or TaskType.WheelToWard or TaskType.WardObs
        or TaskType.WardMedication or TaskType.WardRound or TaskType.WardReview or TaskType.Physiotherapy;

    /// <summary>A&amp;E can admit once the wards are open.</summary>
    public bool CanAdmit => _sim.Departments.IsOperational(Dept);

    // ---------------------------------------------------------------- beds

    /// <summary>The level of care a room gives: "ward", "hdu" or "icu"; empty for any other room.</summary>
    public static string LevelOf(RoomDefinition def) => def.Function switch
    {
        "ward" or "side_room" => "ward",
        "hdu" => "hdu",
        "icu" => "icu",
        _ => ""
    };

    private static string BedTag(string level) => level switch { "icu" => "icu_bed", "hdu" => "hdu_bed", _ => "ward_bed" };

    public static string LevelName(string level) => level switch { "icu" => "ICU", "hdu" => "HDU", _ => "ward" };

    /// <summary>Department whose budget, staff and medicines a level of care uses.</summary>
    public static string DeptOf(string level) => level is "icu" or "hdu" ? "surgery" : Dept;

    /// <summary>Every bed in an operational ward, side room, HDU or ICU (one level only if given).</summary>
    public List<WardBedInfo> Beds(string? level = "ward")
    {
        var list = new List<WardBedInfo>();
        foreach (var room in _sim.State.Rooms)
        {
            var def = _sim.Db.Rooms[room.DefId];
            string lv = LevelOf(def);
            if (lv == "" || (level != null && lv != level) || room.Status != RoomStatus.Operational) continue;
            foreach (var f in _sim.FurnitureIn(room.Id))
            {
                if (!_sim.Db.Furniture[f.DefId].Tags.Contains(BedTag(lv))) continue;
                var p = _sim.PatientById(f.OccupantId);
                list.Add(new WardBedInfo(f, room, p, p != null && p.WardBedId == f.Id, lv));
            }
        }
        return list;
    }

    /// <summary>True when the hospital has an operational room giving this level of care.</summary>
    public bool HasLevel(string level) => level == "ward"
        ? CanAdmit
        : _sim.State.Rooms.Any(r => LevelOf(_sim.Db.Rooms[r.DefId]) == level && r.Status == RoomStatus.Operational);

    /// <summary>
    /// The department running the patient's bed: Surgery for ICU and HDU, otherwise the ward room's own department
    /// (General Wards, Cardiology's Heart Ward, the Orthopaedic Ward). Its floor team, drug stock and budget are used.
    /// </summary>
    public string WardDept(Patient p)
    {
        if (p.CareLevel is "icu" or "hdu") return "surgery";
        var room = _sim.RoomById(p.RoomId);
        if (room != null && LevelOf(_sim.Db.Rooms[room.DefId]) == "ward") return _sim.Db.Rooms[room.DefId].DepartmentId;
        return Dept;
    }

    /// <summary>How well a ward room suits a patient: their specialist ward first, then a general ward, then any.</summary>
    private int WardFit(Patient p, Room room)
    {
        string want = Diagnosed(p)?.Ward?.Department ?? "";
        string dept = _sim.Db.Rooms[room.DefId].DepartmentId;
        if (want != "" && dept == want) return 0;
        return dept == Dept ? 1 : 2;
    }

    /// <summary>
    /// The group of wards a patient must go to: children to the children's ward, mums to the postnatal ward and mental
    /// health patients to the mental health ward. Empty for adults, who use general and specialist wards.
    /// </summary>
    public string PatientGroup(Patient p)
    {
        if (p.Age < 18) return "child";
        string dept = Diagnosed(p)?.Ward?.Department ?? "";
        return dept is "maternity" or "mental_health" ? dept : "";
    }

    /// <summary>True when the patient may be given a bed in this room.</summary>
    public bool GroupFits(Patient p, Room room, string level)
    {
        if (level != "ward") return true; // ICU and HDU take anyone
        return _sim.Db.Rooms[room.DefId].PatientGroup == PatientGroup(p);
    }

    public IEnumerable<Patient> WaitingForBed => _sim.State.Patients.Where(p => p.State == PatientState.AwaitingBed);

    /// <summary>The medicines an admitted patient with this illness gets on the ward drug rounds.</summary>
    public IEnumerable<string> WardMedicines(IllnessDefinition illness)
    {
        var meds = BaseWardMedicines(illness);
        return meds;
    }

    private IEnumerable<string> BaseWardMedicines(IllnessDefinition illness)
    {
        if (illness.Ward != null && illness.Ward.Medicines.Count > 0) return illness.Ward.Medicines;
        return illness.Treatments.Where(t => _sim.Db.Treatments.ContainsKey(t.Id)).SelectMany(t => _sim.Db.Treatments[t.Id].Medicines).Distinct();
    }

    private IllnessDefinition? Diagnosed(Patient p) => _sim.Db.Illnesses.GetValueOrDefault(p.DiagnosisIllnessId);

    /// <summary>
    /// The patient needs a bed at this level (A&amp;E admissions, or after an operation). They stay where they are
    /// (an A&amp;E bed or a recovery trolley) until one is free. Falls back to a lower level the hospital has.
    /// </summary>
    public void RequestBed(Patient p, string level = "ward", bool chargeAttendance = true)
    {
        if (chargeAttendance) AE.ChargeAttendance(p, paid: true);
        p.BedRequestedAt = Now;
        p.BedWaitAlerted = false;
        p.RequestedLevel = Available(level);
        _sim.State.Stats.Admissions++;
        AE.SetState(p, PatientState.AwaitingBed);
        AE.Log(p, $"Needs admitting: {(p.RequestedLevel == "ward" ? "a ward" : "an " + LevelName(p.RequestedLevel))} bed has been requested");
    }

    /// <summary>The level asked for, or the nearest one below it that the hospital has.</summary>
    private string Available(string level)
    {
        if (level == "icu" && !HasLevel("icu")) level = "hdu";
        if (level == "hdu" && !HasLevel("hdu")) level = "ward";
        return level;
    }

    /// <summary>An admitted patient needs to move up (escalation) or down (step-down) a level.</summary>
    private void RequestMove(Patient p, string level, string why)
    {
        level = level == "ward" ? "ward" : HasLevel(level) ? level : level == "icu" ? (HasLevel("hdu") ? "hdu" : "") : "ward";
        if (level == "" || level == p.CareLevel || p.RequestedLevel == level) return;
        ReleaseReservation(p);
        p.RequestedLevel = level;
        p.BedRequestedAt = Now;
        AE.Log(p, $"{why}: {(level == "ward" ? "a ward" : "an " + LevelName(level))} bed requested");
    }

    /// <summary>Lets go of a reserved ward bed (the patient died, left or lost their A&amp;E bed).</summary>
    public void ReleaseReservation(Patient p)
    {
        var bed = _sim.FurnitureById(p.WardBedId);
        if (bed != null && bed.OccupantId == p.Id) bed.OccupantId = 0;
        p.WardBedId = 0;
    }

    private void AllocateBeds()
    {
        // Escalations to ICU first, then by urgency and how long they have waited.
        var waiting = _sim.State.Patients.Where(p => p.WardBedId == 0 && p.RequestedLevel != ""
                && (p.State == PatientState.AwaitingBed || (p.State == PatientState.OnWard && p.RequestedLevel != p.CareLevel)))
            .OrderBy(p => p.RequestedLevel == "icu" ? 0 : 1)
            .ThenBy(p => p.TriageCategory == 0 ? 5 : p.TriageCategory).ThenBy(p => p.BedRequestedAt).ToList();
        if (waiting.Count == 0) return;
        var free = Beds(null).Where(b => b.Patient == null && b.Bed.OccupantId == 0).ToList();
        foreach (var p in waiting)
        {
            bool isolate = Diagnosed(p)?.Ward?.Isolation == true;
            var pick = free.Where(b => b.Level == p.RequestedLevel && GroupFits(p, b.Room, b.Level))
                .OrderBy(b => WardFit(p, b.Room))
                .ThenBy(b => (_sim.Db.Rooms[b.Room.DefId].Function is "side_room" || _sim.Db.Rooms[b.Room.DefId].Name.Contains("Side")) == isolate ? 0 : 1)
                .ThenBy(b => b.Bed.Id).FirstOrDefault();
            if (pick == null) continue;
            free.Remove(pick);
            pick.Bed.OccupantId = p.Id;
            p.WardBedId = pick.Bed.Id;
            AE.Log(p, $"Bed found in {_sim.Db.Rooms[pick.Room.DefId].Name}");
            if (p.State == PatientState.OnWard) _sim.Tasks.CancelForPatient(p.Id);
            StartTransfer(p);
        }
    }

    private void StartTransfer(Patient p)
    {
        var aeBed = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (_sim.State.Staff.Any(s => s.RoleId == "porter") && aeBed != null)
        {
            var task = _sim.Tasks.Create(TaskType.CollectForWard, p.Id, 3, 3, AE.BedsideTile(aeBed), roleId: "porter");
            p.TaskId = task.Id;
            return;
        }
        // No porters: a nurse walks them up.
        WalkToWard(p);
    }

    private void WalkToWard(Patient p)
    {
        var bed = _sim.FurnitureById(p.WardBedId);
        if (bed == null) { ReleaseReservation(p); return; }
        AE.ReleaseBed(p);
        AE.SetState(p, PatientState.ToWard);
        AE.Walk(p, AE.BedsideTile(bed));
    }

    private void UpdateAwaitingBed(Patient p)
    {
        double waited = (Now - p.BedRequestedAt) / 60.0;
        _sim.State.Stats.LongestBedWaitMinutes = Math.Max(_sim.State.Stats.LongestBedWaitMinutes, waited);
        if (p.WardBedId != 0)
        {
            // Bed found: make sure somebody is coming to take them up.
            if (_sim.Tasks.ById(p.TaskId) == null) StartTransfer(p);
            return;
        }
        if (!p.BedWaitAlerted && waited >= Cfg.BedWaitAlertHours * 60)
        {
            p.BedWaitAlerted = true;
            _sim.State.Stats.BedWaitBreaches++;
            _sim.State.Reputation = Math.Max(0, _sim.State.Reputation - 1);
            AE.Log(p, $"Waited {Cfg.BedWaitAlertHours:0} hours for a ward bed");
            _sim.Events.Publish(new AlertEvent($"{p.Name} has waited over {Cfg.BedWaitAlertHours:0} hours in A&E for a ward bed. Build more beds.", AlertLevel.Warning));
        }
        if (waited >= Cfg.BedWaitTransferHours * 60)
        {
            _sim.State.Stats.TransfersNoBed++;
            _sim.State.Stats.TransferredOut++;
            _sim.State.Reputation = Math.Max(0, _sim.State.Reputation - 2);
            AE.Log(p, "No ward bed after 12 hours: transferred to another hospital");
            _sim.Events.Publish(new AlertEvent($"{p.Name} was transferred out: no ward bed after {Cfg.BedWaitTransferHours:0} hours", AlertLevel.Problem));
            _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.PatientTransferredOut, "no ward bed"));
            AE.Finish(p, PatientOutcome.TransferredOut, paid: true);
        }
    }

    /// <summary>
    /// The porter wheeling a patient was called away (end of shift, a break): the move completes anyway, as somebody
    /// else takes the bed the rest of the way. Leaving them part way could strand them on a tile nobody can reach.
    /// </summary>
    public void OnPorterPulledAway(WorkTask task)
    {
        _sim.State.Tasks.Remove(task);
        var p = _sim.PatientById(task.PatientId);
        if (p == null) return;
        if (p.TaskId == task.Id) p.TaskId = 0;
        p.CarriedById = 0;
        var bed = _sim.FurnitureById(p.WardBedId);
        if (bed == null) { ReleaseReservation(p); AE.SetState(p, PatientState.OnWard); return; }
        _sim.Movement.Place(p, AE.BedsideTile(bed));
        Settle(p, bed);
    }

    private void Settle(Patient p, FurnitureInstance bed)
    {
        AE.HopOnto(p, bed);
        p.TreatmentFurnitureId = bed.Id;
        p.RoomId = bed.RoomId;
        p.WardBedId = 0;
        var bedRoom = _sim.RoomById(bed.RoomId);
        string newLevel = bedRoom == null ? "ward" : LevelOf(_sim.Db.Rooms[bedRoom.DefId]);
        if (p.AdmittedAt != 0 && newLevel != p.CareLevel)
            AE.Log(p, $"Moved to {(bedRoom == null ? "the ward" : _sim.Db.Rooms[bedRoom.DefId].Name)}");
        if (newLevel != p.CareLevel) p.LevelMinutes = 0;
        p.CareLevel = newLevel;
        p.RequestedLevel = newLevel;
        if (p.AdmittedAt == 0)
        {
            p.AdmittedAt = Now;
            var illness = Diagnosed(p);
            double days = illness?.Ward?.Days ?? 1;
            days *= Cfg.SeverityDays.GetValueOrDefault(p.Severity, 1);
            // Somebody admitted because they were very unwell takes a little longer.
            if (illness?.Disposition != "admit") days = Math.Max(days, 1);
            // A successful procedure first (a stent for a heart attack) shortens the stay.
            if (p.ProcedureId != "" && _sim.Db.Procedures.TryGetValue(p.ProcedureId, out var proc)) days *= proc.WardDaysFactor;
            p.WardDaysNeeded = Math.Max(0.5, days);
            p.LastObsAt = 0;
            p.LastDoseAt = 0;
            p.NextBathroomAt = Now + (long)(_sim.Rng.Range(Cfg.BathroomEveryHoursMin, Cfg.BathroomEveryHoursMax) * 3600);
            var room = _sim.RoomById(bed.RoomId);
            AE.Log(p, $"Admitted to the {(room == null ? "ward" : _sim.Db.Rooms[room.DefId].Name)}; expected stay about {p.WardDaysNeeded:0.#} days");
        }
        AE.SetState(p, PatientState.OnWard);
    }

    // ---------------------------------------------------------------- minute update

    public void UpdateMinute()
    {
        bool any = false;
        foreach (var p in _sim.State.Patients)
            if (p.State == PatientState.AwaitingBed || IsWardState(p.State)) { any = true; break; }
        if (!any) return;
        AllocateBeds();
        foreach (var p in _sim.State.Patients.ToList())
        {
            switch (p.State)
            {
                case PatientState.AwaitingBed: UpdateAwaitingBed(p); break;
                case PatientState.ToWard: UpdateToWard(p); break;
                case PatientState.OnWard: UpdateOnWard(p); break;
                case PatientState.WardTrip: UpdateTrip(p); break;
                case PatientState.ReturningToWardBed: UpdateReturning(p); break;
            }
        }
    }

    private void UpdateToWard(Patient p)
    {
        UpdateRecovery(p);
        if (p.State != PatientState.ToWard) return;
        if (p.CarriedById != 0 || _sim.Tasks.ById(p.TaskId) != null) return;
        var bed = _sim.FurnitureById(p.WardBedId);
        if (bed == null)
        {
            // The ward bed went (demolished): back into the queue for another, waiting where they are.
            p.WardBedId = 0;
            AE.SetState(p, PatientState.OnWard);
            return;
        }
        if (p.HasTarget) return;
        if (p.Tile == AE.BedsideTile(bed)) Settle(p, bed);
        else AE.Walk(p, AE.BedsideTile(bed));
    }

    private void UpdateOnWard(Patient p)
    {
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (bed == null)
        {
            // Their bed was removed: find them another on the ward.
            _sim.Tasks.CancelForPatient(p.Id);
            p.TaskId = 0;
            var other = Beds().FirstOrDefault(b => b.Patient == null && b.Bed.OccupantId == 0 && GroupFits(p, b.Room, "ward"));
            if (other == null) return;
            other.Bed.OccupantId = p.Id;
            p.WardBedId = other.Bed.Id;
            p.TreatmentFurnitureId = 0;
            AE.SetState(p, PatientState.ToWard);
            AE.Walk(p, AE.BedsideTile(other.Bed));
            return;
        }
        UpdateRecovery(p);
        if (p.State != PatientState.OnWard) return;
        if (_sim.Tasks.ById(p.TaskId) == null)
        {
            p.TaskId = 0;
            CreateCareTask(p, bed);
        }
        if (p.TaskId == 0) MaybeBathroom(p, bed);
    }

    /// <summary>Recovery while admitted: steady on the right treatment, slowed by missed doses and checks.</summary>
    private void UpdateRecovery(Patient p)
    {
        if (p.AdmittedAt == 0) return;
        p.LevelMinutes++;
        if (p.CareLevel == "icu") p.IcuMinutes++;
        else if (p.CareLevel == "hdu") p.HduMinutes++;
        bool correct = p.DiagnosisIllnessId == p.IllnessId;
        if (!correct)
        {
            // Treated for the wrong thing: good care slows the decline but cannot stop it.
            double slow = p.CareLevel == "icu" ? 0.15 : p.CareLevel == "hdu" ? 0.22 : 0.3;
            p.Condition -= _sim.Condition.DeclinePerMinute(p) * slow;
        }
        else
        {
            double factor = 1.0;
            var meds = Diagnosed(p) is { } ill ? WardMedicines(ill).ToList() : new List<string>();
            if (meds.Count > 0 && p.LastDoseAt != 0 && Now - p.LastDoseAt > (Cfg.DoseEveryHours + 2) * 3600) factor *= 0.6;
            if (meds.Count > 0 && p.LastDoseAt == 0 && Now - p.AdmittedAt > 3 * 3600) factor *= 0.6;
            if (Now - Math.Max(p.LastObsAt, p.AdmittedAt) > (ObsHours(p) + 2) * 3600) factor *= 0.8;
            // Patients who need rehabilitation (a fractured hip) recover slowly without daily physiotherapy.
            if ((Diagnosed(p)?.Ward?.TherapyRole ?? "") != "" && Now - p.AdmittedAt > 1440 * 60 && _sim.Clock.Day - p.LastPhysioDay > 1) factor *= 0.7;
            var room = _sim.RoomById(p.RoomId);
            if (room != null)
            {
                var def = _sim.Db.Rooms[room.DefId];
                if (def.Function == "side_room") factor *= 1.1;
                if (def.TracksCleanliness && room.Cleanliness < 50) factor *= 0.85;
                factor *= 1 + _sim.Db.QualityOrDefault(room.Quality).EfficiencyBonus;
            }
            p.RecoveryProgress = Math.Min(100, p.RecoveryProgress + factor * 100.0 / (p.WardDaysNeeded * 1440));
            double gain = p.CareLevel == "icu" ? Crit.IcuConditionPerMinute : p.CareLevel == "hdu" ? Crit.HduConditionPerMinute : 0.03;
            p.Condition = Math.Min(100, p.Condition + gain * factor);
        }
        if (p.Condition <= 0)
        {
            p.Condition = 0;
            AE.OnPatientDied(p);
            return;
        }
        if (p.Condition < Cfg.EscalateBelowCondition && !p.NeedsReview && Now - p.LastObsAt < 3600) p.NeedsReview = true;
    }

    private double ObsHours(Patient p) => p.CareLevel switch
    {
        "icu" => Crit.IcuObsEveryHours,
        "hdu" => Crit.HduObsEveryHours,
        _ => p.Condition < Cfg.EscalateBelowCondition + 10 ? 1 : Cfg.ObsEveryHours
    };

    /// <summary>A care task for the right team: ward floor staff, or the nurses and doctors stationed in HDU and ICU.</summary>
    private WorkTask NewTask(Patient p, TaskType type, int minutes, int priority, TilePos tile, string kind)
    {
        if (p.CareLevel == "icu" || (p.CareLevel == "hdu" && kind == "doctor"))
        {
            // ICU doctors cover HDU too; without one, the ward doctors do.
            if (kind == "nurse" || _sim.State.Staff.Any(s => _sim.RoomById(s.RoomId) is { } r && _sim.Db.Rooms[r.DefId].Function == "icu" && _sim.Db.Roles[s.RoleId].Kind == "doctor"))
            {
                var t = _sim.Tasks.Create(type, p.Id, minutes, priority, tile, staffKind: kind);
                t.StationFunction = "icu";
                return t;
            }
        }
        else if (p.CareLevel == "hdu")
        {
            var t = _sim.Tasks.Create(type, p.Id, minutes, priority, tile, staffKind: kind);
            t.StationFunction = "hdu";
            return t;
        }
        // The ward's own team; a specialist ward with nobody of that kind on shift borrows the general ward team.
        string dept = WardDept(p);
        if (dept != Dept && !_sim.State.Staff.Any(s => s.RoomId == 0 && s.DepartmentId == dept && _sim.Db.Roles[s.RoleId].Kind == kind && s.Available))
            dept = Dept;
        return _sim.Tasks.Create(type, p.Id, minutes, priority, tile, departmentId: dept, staffKind: kind);
    }

    /// <summary>
    /// Daily therapy on the ward: physiotherapy after a fractured hip or stroke, talking therapy with a psychologist on
    /// the mental health ward. Therapists either work the floor or are stationed in a clinic; either can come up.
    /// </summary>
    private bool PhysioDue(Patient p)
    {
        string role = Diagnosed(p)?.Ward?.TherapyRole ?? "";
        if (role == "" || p.CareLevel != "ward" || p.LastPhysioDay == _sim.Clock.Day) return false;
        int hour = _sim.Clock.Hour;
        if (hour < 9 || hour >= 17 || Now - p.AdmittedAt < 3 * 3600 || p.Condition < 40) return false;
        return _sim.State.Staff.Any(s => s.RoleId == role && s.Available);
    }

    private WorkTask NewPhysioTask(Patient p, TilePos tile)
    {
        string role = Diagnosed(p)!.Ward!.TherapyRole;
        var t = _sim.Tasks.Create(TaskType.Physiotherapy, p.Id, Cfg.PhysioMinutes, 4, tile, roleId: role);
        if (!_sim.State.Staff.Any(s => s.RoleId == role && s.RoomId == 0))
        {
            // Only stationed physios: one of them comes up from the physio area between clinic patients.
            t.StationFunction = "clinic";
        }
        return t;
    }

    private bool RoundDue(Patient p)
    {
        int hour = _sim.Clock.Hour;
        if (p.CareLevel is "icu" or "hdu")
            return Crit.IcuReviewHours.Any(h => hour >= h && hour < h + 3) && Now - p.LastWardRoundAt >= 6 * 3600 && Now - p.AdmittedAt >= 3600;
        if (p.LastWardRoundDay != _sim.Clock.Day && hour >= Cfg.WardRoundStartHour && hour < Cfg.WardRoundEndHour && Now - p.AdmittedAt >= 2 * 3600)
            return true;
        // Patients who become well later in the day get a quick discharge check from the day team.
        return p.RecoveryProgress >= 100 && hour >= Cfg.WardRoundStartHour && hour < 20 && Now - p.LastWardRoundAt >= 2 * 3600;
    }

    private void CreateCareTask(Patient p, FurnitureInstance bed)
    {
        var tile = AE.BedsideTile(bed);
        WorkTask? task = null;
        var illness = Diagnosed(p);
        bool sick = p.Condition < Cfg.EscalateBelowCondition + 10;
        if (p.NeedsReview)
            task = NewTask(p, TaskType.WardReview, Cfg.ReviewMinutes, 1, tile, "doctor");
        else if (illness != null && WardMedicines(illness).Any() && (p.LastDoseAt == 0 || Now - p.LastDoseAt >= Cfg.DoseEveryHours * 3600))
            task = NewTask(p, TaskType.WardMedication, Cfg.DoseMinutes, 3, tile, "nurse");
        else if (p.LastObsAt == 0 || Now - p.LastObsAt >= ObsHours(p) * 3600)
            task = NewTask(p, TaskType.WardObs, Cfg.ObsMinutes, sick || p.CareLevel == "icu" ? 2 : 3, tile, "nurse");
        else if (RoundDue(p))
            task = NewTask(p, TaskType.WardRound, Cfg.WardRoundMinutes, 4, tile, "doctor");
        else if (PhysioDue(p))
            task = NewPhysioTask(p, tile);
        if (task != null) p.TaskId = task.Id;
    }

    // ---------------------------------------------------------------- bathroom trips

    private void MaybeBathroom(Patient p, FurnitureInstance bed)
    {
        if (p.NextBathroomAt == 0 || Now < p.NextBathroomAt || p.Condition < 45) return;
        var rooms = _sim.RoomsWithFunction("ward_bathroom", operationalOnly: true).ToList();
        if (_sim.RoomsWithFunction("ward_bathroom", operationalOnly: false).All(r => r.Status == RoomStatus.UnderConstruction))
        {
            // No bathroom: a commode by the bed. It works, but nobody likes it.
            p.SatisfactionAdjust -= Cfg.NoBathroomSatisfactionPenalty;
            p.NextBathroomAt = Now + (long)(_sim.Rng.Range(Cfg.BathroomEveryHoursMin, Cfg.BathroomEveryHoursMax) * 3600);
            return;
        }
        string want = _sim.Rng.Chance(0.4) ? "shower" : "toilet";
        FurnitureInstance? pick = null;
        foreach (var room in rooms.OrderBy(r => Math.Abs(r.X - bed.X) + Math.Abs(r.Y - bed.Y)))
        {
            var items = _sim.FurnitureIn(room.Id).Where(f => f.OccupantId == 0 && FurnitureGeometry.AccessTile(_sim.Db.Furniture[f.DefId], f, "user").HasValue).ToList();
            pick = items.FirstOrDefault(f => _sim.Db.Furniture[f.DefId].Tags.Contains(want))
                   ?? items.FirstOrDefault(f => _sim.Db.Furniture[f.DefId].Tags.Contains("toilet"));
            if (pick != null) break;
        }
        if (pick == null)
        {
            p.NextBathroomAt = Now + 10 * 60; // busy: try again shortly
            return;
        }
        pick.OccupantId = p.Id;
        p.WardTripFurnitureId = pick.Id;
        p.WardTripUntil = 0;
        AE.SetState(p, PatientState.WardTrip);
        AE.Walk(p, FurnitureGeometry.AccessTile(_sim.Db.Furniture[pick.DefId], pick, "user")!.Value);
    }

    private void UpdateTrip(Patient p)
    {
        UpdateRecovery(p);
        if (p.State != PatientState.WardTrip) return;
        var f = _sim.FurnitureById(p.WardTripFurnitureId);
        if (f == null || (p.Stuck && p.WardTripUntil == 0))
        {
            EndBathroomTrip(p);
            ReturnToBed(p);
            return;
        }
        if (p.HasTarget) return;
        if (p.WardTripUntil == 0)
        {
            bool shower = _sim.Db.Furniture[f.DefId].Tags.Contains("shower");
            p.WardTripUntil = Now + (shower ? Cfg.ShowerMinutes : Cfg.ToiletMinutes) * 60L;
            return;
        }
        if (Now < p.WardTripUntil) return;
        if (_sim.RoomById(f.RoomId) is { } room)
        {
            _sim.Amenities.RecordUse(room, 2.5);
            if (room.Cleanliness < 40) p.SatisfactionAdjust -= 1;
        }
        p.SatisfactionAdjust += 0.5;
        EndBathroomTrip(p);
        ReturnToBed(p);
    }

    /// <summary>Frees the toilet or shower a patient was using.</summary>
    public void EndBathroomTrip(Patient p)
    {
        var f = _sim.FurnitureById(p.WardTripFurnitureId);
        if (f != null && f.OccupantId == p.Id) f.OccupantId = 0;
        p.WardTripFurnitureId = 0;
        p.WardTripUntil = 0;
    }

    private void ReturnToBed(Patient p)
    {
        p.NextBathroomAt = Now + (long)(_sim.Rng.Range(Cfg.BathroomEveryHoursMin, Cfg.BathroomEveryHoursMax) * 3600);
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        AE.SetState(p, PatientState.ReturningToWardBed);
        if (bed != null) AE.Walk(p, AE.BedsideTile(bed));
    }

    private void UpdateReturning(Patient p)
    {
        UpdateRecovery(p);
        if (p.State != PatientState.ReturningToWardBed) return;
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (bed == null) { AE.SetState(p, PatientState.OnWard); return; }
        if (p.HasTarget && !p.Stuck) return;
        if (p.Tile == AE.BedsideTile(bed) || p.Stuck)
        {
            AE.HopOnto(p, bed);
            AE.SetState(p, PatientState.OnWard);
        }
        else AE.Walk(p, AE.BedsideTile(bed));
    }

    // ---------------------------------------------------------------- tasks

    public void OnTaskStarted(WorkTask task, StaffMember staff)
    {
        var p = _sim.PatientById(task.PatientId);
        if (p == null) return;
        string kind = _sim.Db.Roles[staff.RoleId].Kind;
        if (kind == "doctor") p.AssignedDoctorId = staff.Id;
        else if (kind == "nurse") p.AssignedNurseId = staff.Id;
    }

    public void OnTaskCompleted(WorkTask task, StaffMember staff)
    {
        var p = _sim.PatientById(task.PatientId);
        if (p == null) return;
        if (p.TaskId == task.Id) p.TaskId = 0;
        switch (task.Type)
        {
            case TaskType.CollectForWard:
            {
                var bed = _sim.FurnitureById(p.WardBedId);
                if (bed == null) { ReleaseReservation(p); break; }
                AE.ReleaseSpot(p);
                AE.ReleaseBed(p);
                _sim.Movement.Stop(p);
                p.CarriedById = staff.Id;
                AE.SetState(p, PatientState.ToWard);
                AE.Log(p, $"Wheeled up to the ward by {staff.Name}");
                var target = AE.BedsideTile(bed);
                var wheel = _sim.Tasks.Create(TaskType.WheelToWard, p.Id, 1, 3, target, roleId: "porter");
                wheel.StaffId = staff.Id;
                wheel.State = TaskState.StaffTravelling;
                staff.TaskId = wheel.Id;
                p.TaskId = wheel.Id;
                _sim.Movement.MoveTo(staff, target);
                break;
            }
            case TaskType.WheelToWard:
            {
                p.CarriedById = 0;
                var bed = _sim.FurnitureById(p.WardBedId);
                if (bed != null) Settle(p, bed);
                break;
            }
            case TaskType.WardObs:
                p.LastObsAt = Now;
                if (p.Condition < Cfg.EscalateBelowCondition && !p.NeedsReview)
                {
                    p.NeedsReview = true;
                    AE.Log(p, $"Observations worrying: {staff.Name} called a doctor");
                }
                // HDU nurses step patients down to the ward once they are stable.
                if (p.CareLevel == "hdu" && ReadyToStepDown(p))
                    RequestMove(p, "ward", "Stable enough for a ward");
                break;
            case TaskType.WardMedication:
                GiveDoses(p, staff);
                break;
            case TaskType.Physiotherapy:
                p.LastPhysioDay = _sim.Clock.Day;
                p.PhysioSessions++;
                if (staff.RoleId == "physiotherapist") _sim.State.Stats.PhysioSessions++;
                p.RecoveryProgress = Math.Min(100, p.RecoveryProgress + Cfg.PhysioRecoveryBoost);
                p.SatisfactionAdjust += 0.5;
                if (staff.RoleId == "physiotherapist")
                    AE.Log(p, $"Physiotherapy with {staff.Name}: up and walking ({p.PhysioSessions} session{(p.PhysioSessions == 1 ? "" : "s")} so far)");
                else
                {
                    _sim.State.Stats.TherapySessions++;
                    AE.Log(p, $"Therapy session with {staff.Name} ({p.PhysioSessions} so far)");
                }
                break;
            case TaskType.WardRound:
                WardRound(p, staff);
                break;
            case TaskType.WardReview:
                p.NeedsReview = false;
                p.Condition = Math.Min(100, p.Condition + 15);
                if (p.CareLevel == "icu") _sim.Pharmacy.UseWardDose(DeptOf("icu"), "noradrenaline");
                AE.Log(p, $"Reviewed urgently by {staff.Name} and stabilised");
                Rethink(p, staff, 0.5);
                // Still very unwell outside intensive care: move them up.
                if (p.CareLevel != "icu" && p.Condition < Crit.EscalateToIcuBelowCondition + 15)
                    RequestMove(p, p.CareLevel == "ward" && !HasLevel("icu") ? "hdu" : "icu", "Too unwell for the " + LevelName(p.CareLevel));
                break;
        }
    }

    private void GiveDoses(Patient p, StaffMember nurse)
    {
        var illness = Diagnosed(p);
        if (illness == null) return;
        var missing = new List<string>();
        foreach (var m in WardMedicines(illness))
            if (!_sim.Pharmacy.UseWardDose(WardDept(p), m)) missing.Add(_sim.Db.Medicines[m].Name);
        p.LastDoseAt = Now;
        if (missing.Count == 0)
        {
            p.DosesGiven++;
            _sim.State.Stats.DosesGiven++;
        }
        else
        {
            p.DosesMissed++;
            _sim.State.Stats.DosesMissed++;
            AE.Log(p, $"Dose missed: the ward had no {string.Join(", ", missing)}");
            // Try again sooner once stock arrives.
            p.LastDoseAt = Now - (long)(Cfg.DoseEveryHours * 3600) + 3600;
        }
    }

    /// <summary>Stable, correctly diagnosed and past the minimum stay for their level of critical care.</summary>
    private bool ReadyToStepDown(Patient p) => p.DiagnosisIllnessId == p.IllnessId && (p.CareLevel == "icu"
        ? p.Condition >= Crit.StepDownFromIcuCondition && p.LevelMinutes >= Crit.MinIcuHours * 60
        : p.Condition >= Crit.StepDownFromHduCondition && p.LevelMinutes >= Crit.MinHduHours * 60);

    private void WardRound(Patient p, StaffMember doctor)
    {
        p.LastWardRoundDay = _sim.Clock.Day;
        p.LastWardRoundAt = Now;
        _sim.State.Stats.WardRounds++;
        Rethink(p, doctor, 0.3);
        if (p.CareLevel == "icu")
        {
            if (ReadyToStepDown(p))
                RequestMove(p, HasLevel("hdu") ? "hdu" : "ward", "Improving on ICU");
            else AE.Log(p, $"ICU review with {doctor.Name}: {(p.Condition < 30 ? "still on the ventilator" : "not ready to step down yet")}");
            return;
        }
        if (p.CareLevel == "hdu")
        {
            if (ReadyToStepDown(p)) RequestMove(p, "ward", "Stable enough for a ward");
            else AE.Log(p, $"HDU review with {doctor.Name}");
            return;
        }
        if (p.RecoveryProgress >= 100 && p.DiagnosisIllnessId == p.IllnessId)
        {
            Discharge(p, doctor);
            return;
        }
        AE.Log(p, $"Ward round with {doctor.Name}: {(p.RecoveryProgress >= 100 ? "not yet well enough" : $"recovering ({p.RecoveryProgress:0}%)")}");
    }

    /// <summary>A patient not getting better makes the doctor think again: sometimes the diagnosis was wrong.</summary>
    private void Rethink(Patient p, StaffMember doctor, double baseChance)
    {
        if (p.DiagnosisIllnessId == p.IllnessId) return;
        double chance = baseChance + 0.5 * _sim.Clinical.ClinicalSkill(doctor, p);
        if (!_sim.Rng.Chance(chance)) return;
        string old = Diagnosed(p)?.Name ?? "unknown";
        if (!p.FailedDiagnoses.Contains(p.DiagnosisIllnessId)) p.FailedDiagnoses.Add(p.DiagnosisIllnessId);
        p.DiagnosisIllnessId = p.IllnessId;
        p.DiagnosisConfidence = 0.9;
        p.Responding = true;
        var illness = _sim.Db.Illnesses[p.IllnessId];
        p.WardDaysNeeded = Math.Max(p.WardDaysNeeded, (illness.Ward?.Days ?? 1) * Cfg.SeverityDays.GetValueOrDefault(p.Severity, 1));
        p.RecoveryProgress = Math.Min(p.RecoveryProgress, 50);
        p.LastDoseAt = 0;
        _sim.State.Stats.WardRediagnoses++;
        AE.Log(p, $"{doctor.Name} revised the diagnosis from {old} to {illness.Name}");
        _sim.Events.Publish(new AlertEvent($"Ward round: {p.Name}'s diagnosis was corrected to {illness.Name}", AlertLevel.Info));
    }

    private void Discharge(Patient p, StaffMember doctor)
    {
        double days = (Now - p.AdmittedAt) / (double)SimulationClock.SecondsPerDay;
        _sim.State.Stats.InpatientDischarges++;
        _sim.State.Stats.BedDays += days;
        // Planned operations are paid for by their procedure tariff; emergency admissions by the bed day.
        double wardDays = Math.Max(0, days - (p.IcuMinutes + p.HduMinutes) / 1440.0);
        if (!p.IsBounceBack && !p.Elective)
            _sim.Finance.Earn(FinanceCategory.InpatientActivity, Cfg.AdmissionTariff + Cfg.BedDayTariff * Math.Max(1, Math.Ceiling(wardDays)), WardDept(p));
        double critical = Crit.IcuBedDayTariff * p.IcuMinutes / 1440.0 + Crit.HduBedDayTariff * p.HduMinutes / 1440.0;
        if (!p.IsBounceBack && critical > 0) _sim.Finance.Earn(FinanceCategory.CriticalCare, critical, "surgery");
        AE.Log(p, $"Discharged home by {doctor.Name} after {days:0.0} days on the ward");
        _sim.Outpatients.OnWardDischarge(p, Diagnosed(p));
        AE.Finish(p, p.Condition >= 70 ? PatientOutcome.Recovered : PatientOutcome.Improved, paid: true);
    }

    // ---------------------------------------------------------------- reporting

    public double AverageStayDays => _sim.State.Stats.InpatientDischarges == 0 ? 0 : _sim.State.Stats.BedDays / _sim.State.Stats.InpatientDischarges;

    public List<string> Summary()
    {
        var beds = Beds();
        var st = _sim.State.Stats;
        int occupied = beds.Count(b => b.Patient != null);
        var waiting = WaitingForBed.ToList();
        var lines = new List<string>
        {
            $"Beds: {beds.Count} ({occupied} occupied or reserved, {beds.Count - occupied} free)",
            waiting.Count == 0 ? "Nobody is waiting in A&E for a bed." :
                $"Waiting in A&E for a bed: {waiting.Count} (longest {(Now - waiting.Min(p => p.BedRequestedAt)) / 60} min)",
            $"Admissions: {st.Admissions}    Discharged: {st.InpatientDischarges}    Average stay: {AverageStayDays:0.0} days",
            $"Doses given: {st.DosesGiven}    Missed: {st.DosesMissed}    Ward rounds: {st.WardRounds}    Diagnoses corrected on the ward: {st.WardRediagnoses}",
            $"Waits over {Cfg.BedWaitAlertHours:0} hours for a bed: {st.BedWaitBreaches}    Transferred out for lack of a bed: {st.TransfersNoBed}    Deaths on the ward: {st.WardDeaths}"
        };
        return lines;
    }

    /// <summary>Lines about one patient's stay, for the patient panel.</summary>
    public List<string> PatientLines(Patient p)
    {
        var lines = new List<string>();
        if (p.State == PatientState.AwaitingBed)
        {
            lines.Add($"Waiting for a ward bed for {(Now - p.BedRequestedAt) / 60} min{(p.WardBedId != 0 ? " (bed found, porter on the way)" : "")}");
            return lines;
        }
        if (p.AdmittedAt == 0) return lines;
        var room = _sim.RoomById(p.RoomId);
        double days = (Now - p.AdmittedAt) / (double)SimulationClock.SecondsPerDay;
        lines.Add($"{(room == null ? "Ward" : _sim.Db.Rooms[room.DefId].Name)}, day {Math.Floor(days) + 1} of about {Math.Ceiling(p.WardDaysNeeded)}");
        lines.Add($"Recovery: {p.RecoveryProgress:0}%{(p.RecoveryProgress >= 100 ? " (going home after the next ward round)" : "")}");
        lines.Add($"Doses given {p.DosesGiven}, missed {p.DosesMissed}. Last obs {(p.LastObsAt == 0 ? "not yet" : $"{(Now - p.LastObsAt) / 60} min ago")}");
        lines.Add(p.LastWardRoundDay == _sim.Clock.Day ? "Seen on today's ward round" : "Not yet seen on today's ward round");
        if ((Diagnosed(p)?.Ward?.TherapyRole ?? "") != "")
            lines.Add($"{(Diagnosed(p)!.Ward!.TherapyRole == "physiotherapist" ? "Physiotherapy" : "Therapy")}: {p.PhysioSessions} session{(p.PhysioSessions == 1 ? "" : "s")}{(p.LastPhysioDay == _sim.Clock.Day ? ", seen today" : ", due today")}");
        if (p.IcuMinutes + p.HduMinutes > 0 || p.CareLevel != "ward")
            lines.Add($"Care level: {LevelName(p.CareLevel)}. Time in ICU {p.IcuMinutes / 60:0} h, HDU {p.HduMinutes / 60:0} h" +
                      (p.RequestedLevel != p.CareLevel && p.RequestedLevel != "" ? $" (moving to {LevelName(p.RequestedLevel)})" : ""));
        return lines;
    }
}
