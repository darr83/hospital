using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Inpatient;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Staff;

public enum TaskType
{
    CheckIn, Triage, Handover, Assess, Stabilise, BloodDrawBedside, BloodDrawRoom, BedsideTest, ProcessSample, Diagnose, Treat,
    CollectDeceased, TransportDeceased, Clean,
    ImagingScan, Dispense, CollectMedicines, DeliverMedicines, DispensePrescription,
    CollectForWard, WheelToWard, WardObs, WardMedication, WardRound, WardReview,
    CollectForTheatre, WheelToAnaesthetic, Anaesthetise, WheelToTheatre, Operate, WheelToRecovery, RecoveryObs,
    PreOpCheck, MinorProcedure, WheelToCathLab,
    BookFollowUp, OpCheckIn, OpConsult,
    OpTest, SleepStudySetup, Physiotherapy, MortuaryPaperwork, MortuaryRelease,
    MaternityAssess, LabourCheck, Delivery, CollectBaby, CarryBaby, NicuObs, NicuReview
}

public enum TaskState { Pending, StaffTravelling, InProgress }

/// <summary>One piece of work that needs a member of staff at a place for a length of simulation time.</summary>
public sealed class WorkTask
{
    public int Id { get; set; }
    public TaskType Type { get; set; }
    public TaskState State { get; set; }
    public int PatientId { get; set; }
    /// <summary>Non-zero: must be done by someone stationed in this room.</summary>
    public int StationRoomId { get; set; }
    /// <summary>Non-zero: must be done by the person working at this specific desk or chair.</summary>
    public int StationFurnitureId { get; set; }
    /// <summary>For floor-team work: the department and "doctor" or "nurse".</summary>
    public string DepartmentId { get; set; } = "";
    public string StaffKind { get; set; } = "";
    /// <summary>For hospital-wide roles such as porters: any free member of this role.</summary>
    public string RoleId { get; set; } = "";
    public int MinGradeRank { get; set; } = 1;
    public int TargetX { get; set; }
    public int TargetY { get; set; }
    public double RemainingSeconds { get; set; }
    public int StaffId { get; set; }
    /// <summary>Lower is more urgent (matches triage category).</summary>
    public int Priority { get; set; } = 3;
    public long CreatedAt { get; set; }
    public string Param { get; set; } = "";
    /// <summary>Non-empty: done by someone stationed in any room with this function (ICU nurses for an ICU side room).</summary>
    public string StationFunction { get; set; } = "";
    /// <summary>Non-empty: only staff with this speciality (the surgeon rather than the anaesthetist).</summary>
    public string SpecialityId { get; set; } = "";
}

/// <summary>Matches waiting work to free staff, walks them there and counts the work down in simulation time.</summary>
public sealed class TaskSystem
{
    private readonly Simulation _sim;

    public TaskSystem(Simulation sim) => _sim = sim;

    public WorkTask Create(TaskType type, int patientId, int durationMinutes, int priority, TilePos target,
        int stationRoomId = 0, int stationFurnitureId = 0, string departmentId = "", string staffKind = "", string param = "",
        string roleId = "", int minGradeRank = 1)
    {
        var task = new WorkTask
        {
            Id = _sim.State.AllocateId(), Type = type, PatientId = patientId, RemainingSeconds = durationMinutes * 60,
            Priority = priority, TargetX = target.X, TargetY = target.Y, StationRoomId = stationRoomId,
            StationFurnitureId = stationFurnitureId, DepartmentId = departmentId, StaffKind = staffKind,
            Param = param, CreatedAt = _sim.State.TimeSeconds, RoleId = roleId, MinGradeRank = minGradeRank
        };
        _sim.State.Tasks.Add(task);
        return task;
    }

    public WorkTask? ById(int id) => id == 0 ? null : _sim.State.Tasks.FirstOrDefault(t => t.Id == id);

    public void Cancel(int taskId)
    {
        var task = ById(taskId);
        if (task == null) return;
        var staff = _sim.StaffById(task.StaffId);
        if (staff != null)
        {
            staff.TaskId = 0;
            _sim.Movement.Stop(staff);
        }
        _sim.State.Tasks.Remove(task);
    }

    public void CancelForPatient(int patientId)
    {
        foreach (var t in _sim.State.Tasks.Where(t => t.PatientId == patientId).ToList()) Cancel(t.Id);
    }

    /// <summary>Takes a member of staff off their task; the task goes back in the queue for someone else.</summary>
    public void ReleaseStaff(StaffMember staff)
    {
        var task = ById(staff.TaskId);
        staff.TaskId = 0;
        if (task == null) return;
        task.StaffId = 0;
        task.State = TaskState.Pending;
        if (task.Type == TaskType.WheelToWard)
        {
            _sim.Inpatient.OnPorterPulledAway(task);
            return;
        }
        if (task.Type is TaskType.WheelToAnaesthetic or TaskType.WheelToTheatre or TaskType.WheelToRecovery or TaskType.WheelToCathLab)
        {
            // Somebody else finishes the move: the patient is never left on a trolley in a corridor.
            _sim.Surgery.FinishMoveNow(task);
            return;
        }
        if (task.Type == TaskType.CarryBaby)
        {
            _sim.Maternity.FinishCarryNow(task);
            return;
        }
        if (task.Type == TaskType.TransportDeceased)
        {
            // The porter was pulled away mid-journey: somebody else must come and collect the stretcher.
            var patient = _sim.PatientById(task.PatientId);
            if (patient != null)
            {
                patient.CarriedById = 0;
                task.Type = TaskType.CollectDeceased;
                task.TargetX = patient.Tile.X;
                task.TargetY = patient.Tile.Y;
                task.RemainingSeconds = 60;
            }
        }
    }

    public void DispatchMinute()
    {
        var pending = _sim.State.Tasks.Where(t => t.State == TaskState.Pending)
            .OrderBy(t => t.Priority).ThenBy(t => t.CreatedAt).ToList();
        foreach (var task in pending)
        {
            var staff = FindStaff(task);
            if (staff == null) continue;
            task.StaffId = staff.Id;
            task.State = TaskState.StaffTravelling;
            staff.TaskId = task.Id;
            var target = new TilePos(task.TargetX, task.TargetY);
            if (task.StationRoomId != 0)
            {
                // Stationed work happens at the person's own post.
                var post = _sim.StaffBehaviour.StationTile(staff);
                if (post.HasValue)
                {
                    target = post.Value;
                    task.TargetX = target.X;
                    task.TargetY = target.Y;
                }
            }
            if (staff.Tile != target || staff.HasTarget) _sim.Movement.MoveTo(staff, target);
        }
    }

    private StaffMember? FindStaff(WorkTask task)
    {
        if (task.StationRoomId != 0)
        {
            return _sim.State.Staff.FirstOrDefault(s =>
                s.TaskId == 0 && s.Available && s.RoomId == task.StationRoomId
                && (task.StationFurnitureId == 0 || s.StationFurnitureId == task.StationFurnitureId)
                && (task.RoleId == "" || s.RoleId == task.RoleId || _sim.Db.Roles[s.RoleId].Kind == task.RoleId)
                && (task.SpecialityId == "" || s.SpecialityId == task.SpecialityId));
        }
        if (task.StationFunction != "")
        {
            var target0 = new TilePos(task.TargetX, task.TargetY);
            return _sim.State.Staff.Where(s =>
                    s.TaskId == 0 && s.Available && s.RoomId != 0
                    && _sim.RoomById(s.RoomId) is { } r && _sim.Db.Rooms[r.DefId].Function == task.StationFunction
                    && (task.StaffKind == "" || _sim.Db.Roles[s.RoleId].Kind == task.StaffKind)
                    && (task.RoleId == "" || s.RoleId == task.RoleId))
                .OrderBy(s => s.Tile.ManhattanTo(target0)).FirstOrDefault();
        }

        StaffMember? best = null;
        double bestScore = double.MaxValue;
        var target = new TilePos(task.TargetX, task.TargetY);
        // A grade requirement is waived when nobody of that grade works here, so care is never blocked outright.
        int minRank = task.MinGradeRank;
        if (minRank > 1 && !_sim.State.Staff.Any(x => Eligible(x, task, minRank, ignoreBusy: true))) minRank = 1;
        foreach (var s in _sim.State.Staff)
        {
            if (!Eligible(s, task, minRank, ignoreBusy: false)) continue;
            double score = s.Tile.ManhattanTo(target);
            // The sickest patients get the most senior clinician available.
            if (task.Priority <= 2) score -= s.GradeRank * 60;
            if (score < bestScore)
            {
                bestScore = score;
                best = s;
            }
        }
        return best;
    }

    private bool Eligible(StaffMember s, WorkTask task, int minRank, bool ignoreBusy)
    {
        if (!s.Available) return false;
        if (!ignoreBusy && s.TaskId != 0) return false;
        if (s.RoomId != 0 || s.GradeRank < minRank) return false;
        if (task.SpecialityId != "" && s.SpecialityId != task.SpecialityId) return false;
        if (task.RoleId != "") return s.RoleId == task.RoleId;
        return s.DepartmentId == task.DepartmentId && _sim.Db.Roles[s.RoleId].Kind == task.StaffKind;
    }

    /// <summary>True when the hospital employs somebody who could do this floor-team task at the grade asked for.</summary>
    public bool HasGrade(string departmentId, string staffKind, int minRank) =>
        _sim.State.Staff.Any(s => s.RoomId == 0 && s.DepartmentId == departmentId && s.GradeRank >= minRank
                                  && _sim.Db.Roles[s.RoleId].Kind == staffKind);

    public void Step()
    {
        var tasks = _sim.State.Tasks;
        for (int i = tasks.Count - 1; i >= 0; i--)
        {
            if (i >= tasks.Count) continue; // a callback may have removed other tasks
            var task = tasks[i];
            if (task.State == TaskState.Pending) continue;
            var staff = _sim.StaffById(task.StaffId);
            if (staff == null)
            {
                task.State = TaskState.Pending;
                task.StaffId = 0;
                continue;
            }
            if (task.State == TaskState.StaffTravelling)
            {
                if (staff.Stuck)
                {
                    _sim.Movement.Stop(staff);
                    ReleaseStaff(staff);
                    continue;
                }
                if (staff.HasTarget) continue;
                var patient = task.PatientId == 0 ? null : _sim.PatientById(task.PatientId);
                if (task.PatientId != 0 && patient == null)
                {
                    Cancel(task.Id);
                    continue;
                }
                if (patient != null && patient.HasTarget) continue;
                task.State = TaskState.InProgress;
                if (InpatientSystem.IsWardTask(task.Type)) _sim.Inpatient.OnTaskStarted(task, staff);
                else if (Surgery.SurgerySystem.IsSurgeryTask(task.Type)) _sim.Surgery.OnTaskStarted(task, staff);
                else if (Outpatients.OutpatientSystem.IsOutpatientTask(task.Type)) _sim.Outpatients.OnTaskStarted(task, staff);
                else if (Mortuary.MortuarySystem.IsMortuaryTask(task.Type) || Maternity.MaternitySystem.IsMaternityTask(task.Type)) { }
                else if (task.Type is not (TaskType.Clean or TaskType.Dispense or TaskType.CollectMedicines or TaskType.DeliverMedicines or TaskType.DispensePrescription))
                    _sim.AEFlow.OnTaskStarted(task, staff);
            }
            else
            {
                double speed = staff.Efficiency * StaffPerformance.Speed(staff) * (1 + RoomEfficiencyBonus(staff));
                task.RemainingSeconds -= SimulationClock.StepSeconds * speed;
                if (task.RemainingSeconds > 0) continue;
                staff.TaskId = 0;
                tasks.Remove(task);
                // Exhausted staff are short with people, and patients notice.
                if (staff.Fatigue >= 75 && _sim.PatientById(task.PatientId) is { } seen) seen.SatisfactionAdjust -= 3;
                if (task.Type == TaskType.Clean) _sim.Amenities.OnCleaned(task);
                else if (InpatientSystem.IsWardTask(task.Type)) _sim.Inpatient.OnTaskCompleted(task, staff);
                else if (Surgery.SurgerySystem.IsSurgeryTask(task.Type)) _sim.Surgery.OnTaskCompleted(task, staff);
                else if (Outpatients.OutpatientSystem.IsOutpatientTask(task.Type)) _sim.Outpatients.OnTaskCompleted(task, staff);
                else if (Mortuary.MortuarySystem.IsMortuaryTask(task.Type)) _sim.Mortuary.OnTaskCompleted(task, staff);
                else if (Maternity.MaternitySystem.IsMaternityTask(task.Type)) _sim.Maternity.OnTaskCompleted(task, staff);
                else if (task.Type is TaskType.Dispense or TaskType.CollectMedicines or TaskType.DeliverMedicines or TaskType.DispensePrescription)
                    _sim.Pharmacy.OnTaskCompleted(task, staff);
                else _sim.AEFlow.OnTaskCompleted(task, staff);
            }
        }
    }

    private double RoomEfficiencyBonus(StaffMember staff)
    {
        var room = _sim.RoomById(_sim.Grid.RoomIdAt(staff.Tile.X, staff.Tile.Y));
        return room == null ? 0 : _sim.Db.QualityOrDefault(room.Quality).EfficiencyBonus;
    }
}
