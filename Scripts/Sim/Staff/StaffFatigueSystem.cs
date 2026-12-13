using System;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Staff;

/// <summary>How fatigue and morale change the way someone works. Kept in one place so every system agrees.</summary>
public static class StaffPerformance
{
    /// <summary>Above 50 fatigue, work slows, down to 65% speed when exhausted.</summary>
    public static double FatigueSpeed(StaffMember s) => 1 - 0.35 * Math.Clamp((s.Fatigue - 50) / 50, 0, 1);

    /// <summary>Unhappy staff work up to 15% slower; very happy staff a little faster.</summary>
    public static double MoraleSpeed(StaffMember s) =>
        s.Morale < 50 ? 0.85 + 0.15 * s.Morale / 50 : 1 + 0.05 * (s.Morale - 50) / 50;

    public static double Speed(StaffMember s) => FatigueSpeed(s) * MoraleSpeed(s);

    /// <summary>Above 60 fatigue, judgement suffers: effective skill falls by up to a quarter.</summary>
    public static double SkillFactor(StaffMember s) => 1 - 0.25 * Math.Clamp((s.Fatigue - 60) / 40, 0, 1);

    public static string FatigueLabel(double f) => f < 25 ? "Fresh" : f < 50 ? "Fine" : f < 75 ? "Tired" : "Exhausted";
    public static string MoraleLabel(double m) => m < 25 ? "Miserable" : m < 45 ? "Unhappy" : m < 65 ? "Content" : m < 85 ? "Happy" : "Delighted";
}

/// <summary>
/// Fatigue builds through a shift (faster when busy and on nights) and falls on breaks and at home. Staff take
/// their breaks in the staff room for their kind of work when someone can cover for them.
/// </summary>
public sealed class StaffFatigueSystem
{
    private readonly Simulation _sim;

    public StaffFatigueSystem(Simulation sim) => _sim = sim;

    private StaffingSettings Cfg => _sim.Db.Staffing;

    public void UpdateMinute()
    {
        long now = _sim.State.TimeSeconds;
        bool hr = _sim.Offices.HrActive;
        var staffRoom = StaffRoom();
        foreach (var s in _sim.State.Staff)
        {
            switch (s.Duty)
            {
                case StaffDuty.OnDuty:
                {
                    var task = _sim.Tasks.ById(s.TaskId);
                    double rate = task == null ? Cfg.FatiguePerMinuteIdle
                        : task.State == TaskState.InProgress ? Cfg.FatiguePerMinuteWorking
                        : (Cfg.FatiguePerMinuteWorking + Cfg.FatiguePerMinuteIdle) / 2;
                    if (_sim.Shifts.IsNight(s)) rate *= Cfg.NightFatigueMultiplier;
                    if (hr) rate *= _sim.Db.SharedFacilities.HrFatigueMultiplier;
                    s.Fatigue += rate;
                    break;
                }
                case StaffDuty.OnBreak:
                    var room = BreakRoom(s);
                    bool inStaffRoom = room != null && _sim.Grid.RoomIdAt(s.Tile.X, s.Tile.Y) == room.Id;
                    double recovery = inStaffRoom ? Cfg.FatigueRecoveryPerMinuteBreak : Cfg.FatigueRecoveryPerMinuteBreakNoStaffRoom;
                    if (inStaffRoom && room == staffRoom) recovery *= _sim.Db.SharedFacilities.StaffRoomRecoveryMultiplier;
                    s.Fatigue -= recovery;
                    if (now >= s.BreakEndsAt)
                    {
                        s.Duty = StaffDuty.OnDuty;
                        _sim.Events.Publish(new StaffChangedEvent());
                    }
                    break;
                case StaffDuty.GoingHome:
                    s.Fatigue += Cfg.FatiguePerMinuteIdle;
                    break;
                default:
                    s.Fatigue -= Cfg.FatigueRecoveryPerMinuteOffDuty;
                    break;
            }
            s.Fatigue = Math.Clamp(s.Fatigue, 0, 100);
            if (s.OnSite)
            {
                s.FatigueSum += s.Fatigue;
                s.FatigueSamples++;
            }
            if (s.Duty == StaffDuty.OnDuty && s.TaskId == 0 && WantsBreak(s) && CanBeCovered(s)) StartBreak(s);
        }
    }

    private bool WantsBreak(StaffMember s)
    {
        if (s.BreaksTaken >= Cfg.BreaksPerShift) return false;
        double minutes = _sim.Shifts.MinutesOnShift(s);
        double left = _sim.Shifts.ShiftOf(s).Hours * 60 + Cfg.ArriveMinutesEarly - minutes;
        if (left < Cfg.BreakMinutes + 15) return false;
        // Staggered a little per person so a whole team does not down tools at once.
        double stagger = s.Id % 4 * 15;
        if (minutes >= Cfg.HoursBeforeEachBreak * 60 * (s.BreaksTaken + 1) + stagger) return true;
        bool restedRecently = s.BreaksTaken > 0 && _sim.State.TimeSeconds - s.BreakEndsAt < 90 * 60;
        return s.Fatigue >= Cfg.UrgentBreakFatigue && minutes >= 90 && !restedRecently;
    }

    /// <summary>Somebody has to hold the fort: a colleague on the same team, or no work waiting at their post.</summary>
    public bool CanBeCovered(StaffMember s)
    {
        if (s.RoomId != 0)
        {
            if (_sim.State.Tasks.Any(t => t.StationRoomId == s.RoomId && t.StaffId == 0)) return false;
            return !_sim.State.Staff.Any(o => o.Id != s.Id && o.RoomId == s.RoomId && o.Duty == StaffDuty.OnBreak);
        }
        var role = _sim.Db.Roles[s.RoleId];
        if (_sim.Assignment.IsHospitalWide(s))
        {
            bool pending = _sim.State.Tasks.Any(t => t.RoleId == s.RoleId && t.StaffId == 0);
            bool colleague = _sim.State.Staff.Any(o => o.Id != s.Id && o.RoleId == s.RoleId && o.Available);
            return colleague || !pending;
        }
        if (s.DepartmentId == "") return true;
        var team = _sim.State.Staff.Where(o => o.Id != s.Id && o.RoomId == 0 && o.DepartmentId == s.DepartmentId
                                              && _sim.Db.Roles[o.RoleId].Kind == role.Kind).ToList();
        int working = team.Count(o => o.Available);
        int onBreak = team.Count(o => o.Duty == StaffDuty.OnBreak);
        return working > 0 && onBreak < working;
    }

    /// <summary>The nearest working Staff Room, or null.</summary>
    public Room? StaffRoom() => _sim.State.Rooms.FirstOrDefault(r => r.Status == RoomStatus.Operational && _sim.Db.Rooms[r.DefId].Function == "staff_room");

    public void StartBreak(StaffMember s)
    {
        if (BreakRoom(s) is { } room && _sim.Db.Rooms[room.DefId].TracksCleanliness) _sim.Amenities.RecordUse(room, 0.6);
        s.Duty = StaffDuty.OnBreak;
        s.BreakEndsAt = _sim.State.TimeSeconds + Cfg.BreakMinutes * 60L;
        s.BreaksTaken++;
        _sim.Movement.Stop(s);
        _sim.Events.Publish(new StaffChangedEvent());
    }

    /// <summary>
    /// A proper Staff Room if there is one; otherwise doctors rest in the doctors' office and everyone else in the
    /// nurses' room, their own department's first.
    /// </summary>
    public Room? BreakRoom(StaffMember s)
    {
        var staffRoom = StaffRoom();
        if (staffRoom != null) return staffRoom;
        string function = _sim.Db.Roles[s.RoleId].Kind == "doctor" ? "doctor_base" : "nurse_base";
        var rooms = _sim.State.Rooms.Where(r => r.Status != RoomStatus.UnderConstruction && _sim.Db.Rooms[r.DefId].Function == function).ToList();
        return rooms.FirstOrDefault(r => _sim.Db.Rooms[r.DefId].DepartmentId == s.DepartmentId) ?? rooms.FirstOrDefault();
    }
}
