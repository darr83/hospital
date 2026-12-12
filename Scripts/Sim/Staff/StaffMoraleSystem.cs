using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;

namespace BlueprintHospital.Sim.Staff;

public readonly record struct MoraleFactor(string Label, double Value);

/// <summary>
/// Morale is reviewed once a day. Each person drifts towards a target made of pay, workload, breaks, the staff
/// room, department conditions, staffing levels and the hospital's reputation. Unhappy staff ask for pay rises
/// and the most unhappy hand in their notice. An HR office softens all of this.
/// </summary>
public sealed class StaffMoraleSystem
{
    private readonly Simulation _sim;

    public StaffMoraleSystem(Simulation sim) => _sim = sim;

    private StaffingSettings Cfg => _sim.Db.Staffing;

    public List<MoraleFactor> Factors(StaffMember s)
    {
        var list = new List<MoraleFactor>();
        int today = _sim.Clock.Day;

        var role = _sim.Db.Roles[s.RoleId];
        var grade = role.Grades.Find(g => g.Id == s.GradeId) ?? role.Grades[0];
        double mid = (grade.SalaryMin + grade.SalaryMax) / 2, half = (grade.SalaryMax - grade.SalaryMin) / 2;
        double pay = half > 0 ? Math.Clamp((s.Salary - mid) / half, -1.5, 1.5) * 8 : 0;
        list.Add(new MoraleFactor("Pay for their grade", pay));

        double workload = -Math.Clamp(s.AverageFatigueYesterday - 35, 0, 65) * 0.35;
        list.Add(new MoraleFactor("Workload and tiredness", workload));

        var shared = _sim.Db.SharedFacilities;
        bool hr = _sim.Offices.HrActive;
        if (_sim.Fatigue.StaffRoom() != null) list.Add(new MoraleFactor("Proper staff room", shared.StaffRoomMorale));
        else if (_sim.Fatigue.BreakRoom(s) != null) list.Add(new MoraleFactor("Makeshift staff room", shared.MakeshiftStaffRoomMorale));
        else list.Add(new MoraleFactor("No staff room", shared.NoStaffRoomMorale));

        if (s.MissedBreaksYesterday > 0)
            list.Add(new MoraleFactor($"Missed breaks ({s.MissedBreaksYesterday})" + (hr ? ", HR follows up" : ""),
                -Math.Min(16, 4 * s.MissedBreaksYesterday) * (hr ? shared.HrMissedBreakMultiplier : 1)));
        if (hr) list.Add(new MoraleFactor("HR wellbeing support", shared.HrMoraleBonus));

        var deptRooms = _sim.State.Rooms.Where(r => _sim.Db.Rooms[r.DefId].DepartmentId == s.DepartmentId && s.DepartmentId != "").ToList();
        if (deptRooms.Count > 0)
            list.Add(new MoraleFactor("Department conditions", deptRooms.Average(r => _sim.Db.QualityOrDefault(r.Quality).EfficiencyBonus) * 60 + 2));

        int gaps = _sim.Assignment.ShortageCount(s.DepartmentId);
        if (gaps > 0) list.Add(new MoraleFactor("Short-staffed team", -Math.Min(10, 2.5 * gaps)));

        list.Add(new MoraleFactor("Hospital reputation", (_sim.State.Reputation - 50) * 0.2));

        if (s.PayRiseBoostUntilDay >= today) list.Add(new MoraleFactor("Recent pay rise", 10));
        if (s.PayRiseRefusedUntilDay >= today) list.Add(new MoraleFactor("Pay rise refused", -6));
        list.AddRange(_sim.Hr.MoraleFactors(s));
        return list;
    }

    public double Target(StaffMember s) => Math.Clamp(Cfg.BaseMorale + Factors(s).Sum(f => f.Value), 0, 100);

    public void EndOfDay()
    {
        int today = _sim.Clock.Day;
        foreach (var s in _sim.State.Staff.Where(x => !x.Agency).ToList())
        {
            s.AverageFatigueYesterday = s.FatigueSamples > 0 ? s.FatigueSum / s.FatigueSamples : s.Fatigue;
            s.FatigueSum = 0;
            s.FatigueSamples = 0;
            s.MissedBreaksYesterday = s.MissedBreaks;
            s.MissedBreaks = 0;

            s.Morale = Math.Clamp(s.Morale + (Target(s) - s.Morale) * Cfg.MoraleDailyChange, 0, 100);

            if (s.PayRiseRequested > 0 && today - s.PayRiseRequestedDay >= Cfg.PayRiseRequestDays)
                DeclinePayRise(s.Id, unanswered: true);
            else if (s.PayRiseRequested <= 0 && !s.Leaving && s.Morale < Cfg.PayRiseMoraleThreshold
                     && today - s.LastPayDecisionDay >= Cfg.PayRiseCooldownDays && _sim.Rng.Chance(Cfg.PayRiseRequestChance))
            {
                // HR negotiates: asks are smaller when an HR office is open.
                double fraction = Cfg.PayRiseFraction * (_sim.Offices.HrActive ? _sim.Db.SharedFacilities.HrPayRiseFraction : 1);
                s.PayRiseRequested = Math.Max(500, Math.Round(s.Salary * fraction / 100) * 100);
                s.PayRiseRequestedDay = today;
                _sim.Events.Publish(new AlertEvent(
                    $"{s.Name} ({StaffMatcher.Title(_sim.Db, s)}) is asking for a pay rise of £{s.PayRiseRequested:N0} a year. Answer on the Staff screen.",
                    AlertLevel.Warning));
            }

            double resignChance = Cfg.ResignChancePerDay * (_sim.Offices.HrActive ? _sim.Db.SharedFacilities.HrResignChanceMultiplier : 1);
            if (!s.Leaving && s.Morale < Cfg.ResignMoraleThreshold && _sim.Rng.Chance(resignChance))
            {
                s.Leaving = true;
                s.EmploymentStatus = "Working notice";
                s.LeavingReason = _sim.Hr.MainComplaint(s);
                s.PayRiseRequested = 0;
                _sim.Events.Publish(new AlertEvent(
                    $"{s.Name} ({StaffMatcher.Title(_sim.Db, s)}) has resigned ({s.LeavingReason.ToLowerInvariant()}) and will leave after their next shift. HR can make a counter-offer.", AlertLevel.Problem));
            }
        }
        // HR keeps an eye on retention: a warning for anyone heading towards resigning.
        if (_sim.Offices.HrActive)
        {
            var atRisk = AtRisk();
            if (atRisk.Count > 0)
                _sim.Events.Publish(new AlertEvent(
                    $"HR: {atRisk.Count} staff are at risk of leaving ({string.Join(", ", atRisk.Take(3).Select(x => x.Name))}{(atRisk.Count > 3 ? "..." : "")}). See the HR report on the Staff screen.",
                    AlertLevel.Warning));
        }
        // A contented workforce shows: staff morale nudges the hospital's reputation.
        if (_sim.State.Staff.Count > 0)
        {
            double avg = _sim.State.Staff.Where(x => !x.Agency).DefaultIfEmpty().Average(x => x?.Morale ?? 60);
            _sim.State.Reputation = Math.Clamp(_sim.State.Reputation + (avg - 60) * 0.01, 0, 100);
        }
        _sim.Events.Publish(new StaffChangedEvent());
    }

    /// <summary>Staff whose morale is low enough that they may resign.</summary>
    public List<StaffMember> AtRisk() => _sim.State.Staff
        .Where(x => !x.Agency && !x.Leaving && x.Morale < _sim.Db.SharedFacilities.HrAtRiskMorale).OrderBy(x => x.Morale).ToList();

    public (bool Ok, string Message) AcceptPayRise(int staffId)
    {
        var s = _sim.StaffById(staffId);
        if (s == null || s.PayRiseRequested <= 0) return (false, "There is no pay rise request to answer");
        double amount = s.PayRiseRequested;
        s.Salary += amount;
        s.PayRiseRequested = 0;
        s.LastPayDecisionDay = _sim.Clock.Day;
        s.PayRiseBoostUntilDay = _sim.Clock.Day + 14;
        s.Morale = Math.Min(100, s.Morale + 12);
        _sim.Events.Publish(new StaffChangedEvent());
        return (true, $"{s.Name}'s pay rises by £{amount:N0} to £{s.Salary:N0} a year");
    }

    public (bool Ok, string Message) DeclinePayRise(int staffId, bool unanswered = false)
    {
        var s = _sim.StaffById(staffId);
        if (s == null || s.PayRiseRequested <= 0) return (false, "There is no pay rise request to answer");
        s.PayRiseRequested = 0;
        s.LastPayDecisionDay = _sim.Clock.Day;
        s.PayRiseRefusedUntilDay = _sim.Clock.Day + 7;
        s.Morale = Math.Max(0, s.Morale - 8);
        string msg = unanswered ? $"{s.Name}'s pay rise request went unanswered, which has hurt their morale"
                                : $"{s.Name}'s pay rise request was turned down";
        if (unanswered) _sim.Events.Publish(new AlertEvent(msg, AlertLevel.Warning));
        _sim.Events.Publish(new StaffChangedEvent());
        return (true, msg);
    }
}
