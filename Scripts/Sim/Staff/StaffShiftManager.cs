using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Staff;

/// <summary>
/// Shift patterns. Staff arrive at the site entrance a little before their shift, work it, finish the job in
/// hand (up to an overtime limit) and walk home. Off-duty and sick staff are off site. Every post needs cover
/// on each shift, so a 24 hour A&E needs a day team and a night team.
/// </summary>
public sealed class StaffShiftManager
{
    private readonly Simulation _sim;

    public StaffShiftManager(Simulation sim) => _sim = sim;

    private StaffingSettings Cfg => _sim.Db.Staffing;
    public IReadOnlyList<ShiftDefinition> Shifts => Cfg.Shifts;
    public ShiftDefinition ShiftOf(StaffMember s) => Cfg.ShiftOrDefault(s.Shift);
    public string ShiftName(string id) => Cfg.ShiftOrDefault(id).Name;

    /// <summary>True while the time of day falls inside the shift, optionally counting a few minutes before it starts.</summary>
    public bool IsShiftTime(string shiftId, long timeSeconds, int leadMinutes = 0)
    {
        var sh = Cfg.ShiftOrDefault(shiftId);
        long tod = timeSeconds % SimulationClock.SecondsPerDay;
        long start = sh.StartHour * 3600L - leadMinutes * 60L;
        long length = sh.Hours * 3600L + leadMinutes * 60L;
        long rel = ((tod - start) % SimulationClock.SecondsPerDay + SimulationClock.SecondsPerDay) % SimulationClock.SecondsPerDay;
        return rel < length;
    }

    public bool IsNight(StaffMember s)
    {
        var sh = ShiftOf(s);
        return sh.StartHour >= 18 || sh.StartHour < 5;
    }

    /// <summary>The shift that is running now (the first that matches).</summary>
    public ShiftDefinition CurrentShift => Shifts.FirstOrDefault(sh => IsShiftTime(sh.Id, _sim.State.TimeSeconds)) ?? Shifts[0];

    public double MinutesOnShift(StaffMember s) => (_sim.State.TimeSeconds - s.ShiftStartedAt) / 60.0;

    /// <summary>The shift with the fewest people in this role, so new starters fill the thinner team.</summary>
    public string BalancedShift(string roleId)
    {
        // Office roles only work the shifts their rooms are open (HR and Finance are day work).
        var rooms = _sim.Db.Rooms.Values.Where(r => r.StationedStaff.Any(q => q.AnyOf.Any(m => m.RoleId == roleId))).ToList();
        var allowed = Shifts.Where(sh => rooms.Count == 0 || rooms.Any(r => StaffAssignmentManager.RoomNeedsShift(r, sh.Id))).ToList();
        if (allowed.Count == 0) allowed = Shifts.ToList();
        return allowed.OrderBy(sh => _sim.State.Staff.Count(s => s.RoleId == roleId && s.Shift == sh.Id)).First().Id;
    }

    public void UpdateMinute()
    {
        long now = _sim.State.TimeSeconds;
        foreach (var s in _sim.State.Staff.ToList())
        {
            switch (s.Duty)
            {
                case StaffDuty.Sick:
                    if (now >= s.SickUntil)
                    {
                        s.Duty = StaffDuty.OffDuty;
                        _sim.Events.Publish(new StaffChangedEvent());
                    }
                    break;
                case StaffDuty.OffDuty:
                    if (IsShiftTime(s.Shift, now, Cfg.ArriveMinutesEarly)) ComeOnDuty(s);
                    break;
                case StaffDuty.OnDuty:
                case StaffDuty.OnBreak:
                    if (!IsShiftTime(s.Shift, now, Cfg.ArriveMinutesEarly)) TryFinishShift(s);
                    break;
                case StaffDuty.GoingHome:
                    if (!s.HasTarget || s.Stuck) LeaveSite(s);
                    break;
            }
        }
    }

    private void ComeOnDuty(StaffMember s)
    {
        if (!s.Agency && CallsInSick(s)) return;
        var entrance = _sim.SiteEntrance;
        _sim.Movement.Place(s, new TilePos(entrance.X + _sim.Rng.Range(-3, 4), entrance.Y));
        s.Duty = StaffDuty.OnDuty;
        s.ShiftStartedAt = _sim.State.TimeSeconds;
        s.BreaksTaken = 0;
        _sim.Events.Publish(new StaffChangedEvent());
    }

    /// <summary>Tired, unhappy staff are more likely to ring in sick at the start of a shift.</summary>
    private bool CallsInSick(StaffMember s)
    {
        double tired = Math.Clamp((Math.Max(s.Fatigue, s.AverageFatigueYesterday) - 40) / 60, 0, 1);
        double chance = Cfg.BaseSicknessChancePerShift + Cfg.FatigueSicknessChancePerShift * tired + (s.Morale < 30 ? 0.01 : 0);
        if (_sim.Offices.HrActive) chance *= _sim.Db.SharedFacilities.HrSicknessMultiplier;
        if (!_sim.Rng.Chance(chance)) return false;
        int days = _sim.Rng.Range(Cfg.SickDaysMin, Cfg.SickDaysMax + 1);
        s.Duty = StaffDuty.Sick;
        s.SickUntil = _sim.State.TimeSeconds + days * (long)SimulationClock.SecondsPerDay - 3600;
        _sim.State.Stats.SickDays += days;
        _sim.Events.Publish(new AlertEvent(
            $"{s.Name} ({StaffMatcher.Title(_sim.Db, s)}) has called in sick for {days} day{(days == 1 ? "" : "s")}. Their {ShiftName(s.Shift).ToLowerInvariant()} shift is short.",
            AlertLevel.Warning));
        _sim.Events.Publish(new StaffChangedEvent());
        return true;
    }

    private void TryFinishShift(StaffMember s)
    {
        var task = _sim.Tasks.ById(s.TaskId);
        if (task != null)
        {
            double limit = ShiftOf(s).Hours * 60 + Cfg.ArriveMinutesEarly + Cfg.OvertimeLimitMinutes;
            // Finish the patient in front of them before going home, within reason.
            if (task.State == TaskState.InProgress && MinutesOnShift(s) < limit) return;
            _sim.Tasks.ReleaseStaff(s);
        }
        SendHome(s);
    }

    /// <summary>Ends the shift now: missed breaks are counted for the morale review and they walk off site.</summary>
    public void SendHome(StaffMember s)
    {
        if (s.TaskId != 0) _sim.Tasks.ReleaseStaff(s);
        if (s.Duty == StaffDuty.OnDuty || s.Duty == StaffDuty.OnBreak)
            s.MissedBreaks += Math.Max(0, Cfg.BreaksPerShift - s.BreaksTaken);
        s.Duty = StaffDuty.GoingHome;
        // Hand the desk or chair over to the next shift.
        s.StationFurnitureId = 0;
        if (!_sim.Movement.MoveTo(s, _sim.SiteEntrance)) LeaveSite(s);
        _sim.Events.Publish(new StaffChangedEvent());
    }

    private void LeaveSite(StaffMember s)
    {
        _sim.Movement.Stop(s);
        s.Duty = StaffDuty.OffDuty;
        if (s.Agency)
        {
            _sim.Hr.AgencyShiftEnded(s);
        }
        else if (s.Leaving)
        {
            _sim.Hr.RecordLeaver(s, s.LeavingReason == "" ? "Resigned" : s.LeavingReason);
            string post = _sim.Assignment.AssignmentText(s);
            _sim.Assignment.Dismiss(s.Id);
            _sim.Events.Publish(new AlertEvent($"{s.Name} has worked their notice and left. Their post ({post}) is now vacant.", AlertLevel.Warning));
        }
        _sim.Events.Publish(new StaffChangedEvent());
    }

    public (bool Ok, string Message) SetShift(int staffId, string shiftId)
    {
        var s = _sim.StaffById(staffId);
        if (s == null) return (false, "Staff member no longer exists");
        if (!Shifts.Any(sh => sh.Id == shiftId)) return (false, "Unknown shift");
        if (s.Shift == shiftId) return (true, $"{s.Name} already works {ShiftName(shiftId).ToLowerInvariant()}s");
        if (s.RoomId != 0 && _sim.RoomById(s.RoomId) is { } room && !_sim.Assignment.HasVacancyOnShift(s, room, shiftId))
            return (false, $"The {_sim.Db.Rooms[room.DefId].Name} already has full {ShiftName(shiftId).ToLowerInvariant()} cover");
        s.Shift = shiftId;
        bool shiftNow = IsShiftTime(shiftId, _sim.State.TimeSeconds, Cfg.ArriveMinutesEarly);
        if (s.OnSite && s.Duty != StaffDuty.GoingHome && !shiftNow) SendHome(s);
        else if (s.Duty == StaffDuty.GoingHome && shiftNow)
        {
            // Changed their mind on the way out: straight back to work.
            _sim.Movement.Stop(s);
            s.Duty = StaffDuty.OnDuty;
        }
        _sim.Events.Publish(new StaffChangedEvent());
        return (true, $"{s.Name} moved to {ShiftName(shiftId).ToLowerInvariant()} shifts ({ShiftOf(s).Description})");
    }

    public string DutyText(StaffMember s) => s.Duty switch
    {
        StaffDuty.OnDuty => "On duty",
        StaffDuty.OnBreak => "On a break",
        StaffDuty.GoingHome => "Going home",
        StaffDuty.Sick => $"Off sick until {SimulationClock.FormatTime(s.SickUntil)}",
        _ => $"Off duty, next shift {ShiftOf(s).StartHour:00}:00"
    };
}
