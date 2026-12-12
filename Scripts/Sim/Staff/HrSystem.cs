using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Finance;

namespace BlueprintHospital.Sim.Staff;

/// <summary>HR tuning (Settings/hr.json).</summary>
public sealed class HrSettings
{
    /// <summary>Agency cost per shift as a multiple of a permanent employee's daily pay, by role kind.</summary>
    public Dictionary<string, double> AgencyPayMultiplier { get; set; } = new() { ["doctor"] = 3.0, ["nurse"] = 2.0, ["other"] = 1.6 };
    /// <summary>Agency workers do not know the hospital: a little less skilled and slower than the grade's average.</summary>
    public double AgencySkillPenalty { get; set; } = 0.08;
    public double AgencyEfficiency { get; set; } = 0.9;
    public double DefaultAgencyCapPerMonth { get; set; } = 150000;
    public double AgencyCapStep { get; set; } = 25000;

    public double StayInterviewMorale { get; set; } = 8;
    public int StayInterviewCooldownDays { get; set; } = 14;
    public double StayInterviewFactor { get; set; } = 4;
    public double RetentionBonusFraction { get; set; } = 0.05;
    public double RetentionBonusMorale { get; set; } = 12;
    public double RetentionBonusFactor { get; set; } = 6;
    public int RetentionBonusDays { get; set; } = 56;
    public double CounterOfferFraction { get; set; } = 0.08;
    public double CounterOfferChance { get; set; } = 0.5;
    public double CounterOfferChanceWithHr { get; set; } = 0.8;

    public double WellbeingCostPerStaffPerDay { get; set; } = 4;
    public double WellbeingMorale { get; set; } = 4;

    public Dictionary<string, double> CampaignCost { get; set; } = new() { ["doctor"] = 20000, ["nurse"] = 12000, ["other"] = 5000 };
    public int CampaignDays { get; set; } = 14;
    public int CampaignExtraCandidates { get; set; } = 2;
    public double CampaignSkillBonus { get; set; } = 0.05;
    /// <summary>Reputation at or above this attracts an extra applicant to every search; below the low mark, one fewer.</summary>
    public double ReputationAttractsAt { get; set; } = 70;
    public double ReputationDetersBelow { get; set; } = 30;
    /// <summary>Days of leavers counted in the turnover rate.</summary>
    public int TurnoverWindowDays { get; set; } = 28;
}

public sealed class LeaverRecord
{
    public string Name { get; set; } = "";
    public string Title { get; set; } = "";
    public int Day { get; set; }
    public string Reason { get; set; } = "";
    public int DaysServed { get; set; }
}

public sealed class AgencyBooking
{
    public int Day { get; set; }
    public string Shift { get; set; } = "";
    public string Title { get; set; } = "";
    public string Post { get; set; } = "";
    public double Cost { get; set; }
}

public sealed class HrState
{
    /// <summary>"off", "clinical" (doctors and nurses) or "all".</summary>
    public string AgencyPolicy { get; set; } = "off";
    /// <summary>Negative until first set: the default cap from hr.json.</summary>
    public double AgencyCapPerMonth { get; set; } = -1;
    public int AgencyMonth { get; set; }
    public double AgencySpendThisMonth { get; set; }
    public int AgencyShiftsThisMonth { get; set; }
    public double AgencySpendLastMonth { get; set; }
    public int AgencyShiftsTotal { get; set; }
    public int CapWarnedDay { get; set; }
    public List<AgencyBooking> AgencyLog { get; set; } = new();
    public List<LeaverRecord> Leavers { get; set; } = new();
    /// <summary>Recruitment campaigns by role kind: the last day each runs.</summary>
    public Dictionary<string, int> Campaigns { get; set; } = new();
    public bool Wellbeing { get; set; }
    public int StayInterviews { get; set; }
    public int RetentionBonuses { get; set; }
    public int CounterOffersWon { get; set; }
    public int CounterOffersLost { get; set; }
}

/// <summary>A gap on the current shift that an agency worker could fill.</summary>
public sealed record ShiftGap(string Post, int RoomId, string DepartmentId, StaffRequirement Requirement, int Missing);

/// <summary>
/// Phase 11 HR: agency and locum cover for gaps on each shift, recruitment campaigns, retention (stay interviews,
/// retention bonuses, counter-offers to people who resign, a wellbeing programme), and turnover with a leavers log.
/// Most retention tools need an HR office; agency cover does not.
/// </summary>
public sealed class HrSystem
{
    private readonly Simulation _sim;
    public HrSystem(Simulation sim) => _sim = sim;

    private HrSettings Cfg => _sim.Db.Hr;
    private HrState St => _sim.State.Hr;
    private int Today => _sim.Clock.Day;

    public static readonly (string Id, string Name)[] Policies = { ("off", "Off"), ("clinical", "Doctors and nurses"), ("all", "All staff") };

    public double AgencyCap => St.AgencyCapPerMonth < 0 ? Cfg.DefaultAgencyCapPerMonth : St.AgencyCapPerMonth;

    public string Kind(string roleId) => _sim.Db.Roles[roleId].Kind;

    // ---------------------------------------------------------------- agency cover

    public void SetPolicy(string policy)
    {
        if (Policies.Any(p => p.Id == policy)) St.AgencyPolicy = policy;
    }

    public void SetCap(double amount) => St.AgencyCapPerMonth = Math.Max(0, Math.Round(amount / 1000) * 1000);

    private bool PolicyCovers(string roleId) => St.AgencyPolicy switch
    {
        "all" => true,
        "clinical" => Kind(roleId) is "doctor" or "nurse",
        _ => false
    };

    /// <summary>Someone who is actually working this shift's post (not off sick, not gone).</summary>
    private static bool Present(StaffMember s) => s.Duty != StaffDuty.Sick && s.Working;

    /// <summary>Every post short of people on the shift running now, after counting agency staff already booked.</summary>
    public List<ShiftGap> CurrentGaps()
    {
        string shift = _sim.Shifts.CurrentShift.Id;
        var gaps = new List<ShiftGap>();
        var staff = _sim.State.Staff.Where(s => s.Shift == shift).ToList();
        foreach (var room in _sim.State.Rooms.Where(r => r.Status != World.RoomStatus.UnderConstruction))
        {
            var def = _sim.Db.Rooms[room.DefId];
            if (!StaffAssignmentManager.RoomNeedsShift(def, shift)) continue;
            foreach (var req in def.StationedStaff)
            {
                int have = staff.Count(s => s.RoomId == room.Id && Present(s) && StaffMatcher.MatchesAny(_sim.Db, s, req.AnyOf));
                if (have < req.Count) gaps.Add(new ShiftGap(def.Name, room.Id, def.DepartmentId, req, req.Count - have));
            }
        }
        foreach (var dept in _sim.Db.Departments.Values.Where(d => _sim.State.UnlockedDepartments.Contains(d.Id)))
        {
            if (!_sim.State.Rooms.Any(r => _sim.Db.Rooms[r.DefId].DepartmentId == dept.Id && r.Status != World.RoomStatus.UnderConstruction)) continue;
            foreach (var req in dept.RequiredStaff)
            {
                int have = staff.Count(s => s.DepartmentId == dept.Id && s.RoomId == 0 && Present(s) && StaffMatcher.MatchesAny(_sim.Db, s, req.AnyOf));
                if (have < req.Count) gaps.Add(new ShiftGap($"{dept.Name} floor team", 0, dept.Id, req, req.Count - have));
            }
        }
        return gaps;
    }

    /// <summary>Every hour: book agency staff for the gaps on this shift, within the policy and the monthly cap.</summary>
    public void UpdateHour()
    {
        RollMonth();
        // Anyone booked for a shift that has already ended without them goes off the books.
        foreach (var a in _sim.State.Staff.Where(x => x.Agency && x.Duty == StaffDuty.OffDuty && !_sim.Shifts.IsShiftTime(x.Shift, _sim.State.TimeSeconds)).ToList())
            AgencyShiftEnded(a);
        if (St.AgencyPolicy == "off") return;
        // Not in the last hour of a shift: nobody would come in for it.
        var sh = _sim.Shifts.CurrentShift;
        long tod = _sim.State.TimeSeconds % SimulationClock.SecondsPerDay;
        double hoursIn = ((tod / 3600.0 - sh.StartHour) % 24 + 24) % 24;
        if (hoursIn > sh.Hours - 2) return;
        foreach (var gap in CurrentGaps())
        {
            var match = PickMatch(gap);
            if (match == null || !PolicyCovers(match.Value.Role.Id)) continue;
            for (int i = 0; i < gap.Missing; i++)
            {
                double cost = AgencyShiftCost(match.Value.Role, match.Value.Grade);
                if (St.AgencySpendThisMonth + cost > AgencyCap)
                {
                    if (St.CapWarnedDay != Today)
                    {
                        St.CapWarnedDay = Today;
                        _sim.Events.Publish(new AlertEvent($"Agency spending has reached this month's cap of £{AgencyCap:N0}. Gaps are going unfilled (HR, Agency).", AlertLevel.Warning));
                    }
                    return;
                }
                Book(gap, match.Value.Role, match.Value.Grade, match.Value.Speciality, cost);
            }
        }
    }

    private void RollMonth()
    {
        int month = _sim.State.Contract.Month;
        if (St.AgencyMonth == month) return;
        if (St.AgencyMonth != 0) St.AgencySpendLastMonth = St.AgencySpendThisMonth;
        St.AgencyMonth = month;
        St.AgencySpendThisMonth = 0;
        St.AgencyShiftsThisMonth = 0;
    }

    public double AgencyShiftCost(StaffRoleDefinition role, GradeDefinition grade) =>
        Math.Round((grade.SalaryMin + grade.SalaryMax) / 2 / 365.0 * Cfg.AgencyPayMultiplier.GetValueOrDefault(role.Kind, 2.0));

    /// <summary>The lowest grade (and a fitting speciality) the agency can send for a post.</summary>
    private (StaffRoleDefinition Role, GradeDefinition Grade, string Speciality)? PickMatch(ShiftGap gap)
    {
        foreach (var m in gap.Requirement.AnyOf)
        {
            if (!_sim.Db.Roles.TryGetValue(m.RoleId, out var role)) continue;
            var grade = role.Grades.Where(g => g.Rank >= m.MinGradeRank).OrderBy(g => g.Rank).FirstOrDefault();
            if (grade == null) continue;
            string spec = m.SpecialityId;
            if (spec == "" && role.Kind != "other")
            {
                // Floor teams need a speciality that belongs to the department; rooms take any of the kind.
                var specs = _sim.Db.Specialities.Values.Where(s => s.Kind == role.Kind).OrderBy(s => s.Id).ToList();
                var fit = specs.FirstOrDefault(s => s.Departments.Contains(gap.DepartmentId)) ?? (gap.RoomId != 0 ? specs.FirstOrDefault() : null);
                if (fit == null) continue;
                spec = fit.Id;
            }
            return (role, grade, spec);
        }
        return null;
    }

    private void Book(ShiftGap gap, StaffRoleDefinition role, GradeDefinition grade, string speciality, double cost)
    {
        var names = _sim.Db.Names;
        var s = new StaffMember
        {
            Id = _sim.State.AllocateId(),
            Name = $"{_sim.Rng.Pick(names.FirstNames)} {_sim.Rng.Pick(names.LastNames)}",
            RoleId = role.Id, GradeId = grade.Id, GradeRank = grade.Rank, SpecialityId = speciality,
            Salary = 0, ExperienceYears = _sim.Rng.Range(grade.ExperienceMin, grade.ExperienceMax + 1),
            Skill = Math.Round(Math.Clamp((grade.SkillMin + grade.SkillMax) / 2 - Cfg.AgencySkillPenalty, 0.05, 0.95), 2),
            Efficiency = Cfg.AgencyEfficiency, Qualifications = new List<string>(grade.Qualifications),
            Shift = _sim.Shifts.CurrentShift.Id, Duty = StaffDuty.OffDuty, Agency = true, EmploymentStatus = "Agency",
            Morale = 60, HiredDay = Today, LastPayDecisionDay = Today,
            RoomId = gap.RoomId, DepartmentId = gap.DepartmentId
        };
        _sim.Movement.Place(s, _sim.SiteEntrance);
        _sim.State.Staff.Add(s);
        _sim.Finance.Spend(FinanceCategory.Agency, cost, gap.DepartmentId);
        St.AgencySpendThisMonth += cost;
        St.AgencyShiftsThisMonth++;
        St.AgencyShiftsTotal++;
        _sim.State.Stats.AgencyShifts++;
        string title = StaffMatcher.Title(_sim.Db, s);
        St.AgencyLog.Add(new AgencyBooking { Day = Today, Shift = s.Shift, Title = title, Post = gap.Post, Cost = cost });
        if (St.AgencyLog.Count > 60) St.AgencyLog.RemoveAt(0);
        _sim.Events.Publish(new StaffChangedEvent());
    }

    public List<StaffMember> AgencyOnShift() => _sim.State.Staff.Where(s => s.Agency).ToList();

    /// <summary>An agency worker's shift is over: they leave the hospital's books.</summary>
    public void AgencyShiftEnded(StaffMember s) => _sim.Assignment.Dismiss(s.Id);

    // ---------------------------------------------------------------- recruitment

    public bool CampaignRunning(string kind) => St.Campaigns.GetValueOrDefault(kind) >= Today;

    public (bool Ok, string Message) StartCampaign(string kind)
    {
        if (!_sim.Offices.HrActive) return (false, "Recruitment campaigns are run by the HR office. Build and staff one first.");
        if (CampaignRunning(kind)) return (false, "A campaign is already running for those staff.");
        double cost = Cfg.CampaignCost.GetValueOrDefault(kind, 10000);
        _sim.Finance.Spend(FinanceCategory.Recruitment, cost, "shared");
        St.Campaigns[kind] = Today + Cfg.CampaignDays - 1;
        string who = kind switch { "doctor" => "doctors", "nurse" => "nurses", _ => "other staff" };
        _sim.Events.Publish(new AlertEvent($"Recruitment campaign for {who} launched (£{cost:N0}): more and better applicants for {Cfg.CampaignDays} days.", AlertLevel.Info));
        return (true, $"Campaign for {who} launched");
    }

    /// <summary>Extra applicants per search: reputation and any running campaign.</summary>
    public int ExtraCandidates(string kind)
    {
        int n = 0;
        if (_sim.State.Reputation >= Cfg.ReputationAttractsAt) n++;
        else if (_sim.State.Reputation < Cfg.ReputationDetersBelow) n--;
        if (CampaignRunning(kind)) n += Cfg.CampaignExtraCandidates;
        return n;
    }

    public double CandidateSkillBonus(string kind) => CampaignRunning(kind) ? Cfg.CampaignSkillBonus : 0;

    /// <summary>Unfilled posts on the rota, by role kind, for the recruitment page.</summary>
    public List<string> Vacancies() => _sim.Assignment.Shortages();

    // ---------------------------------------------------------------- retention

    public bool CanStayInterview(StaffMember s) => !s.Agency && (s.LastStayInterviewDay == 0 || Today - s.LastStayInterviewDay >= Cfg.StayInterviewCooldownDays);

    public (bool Ok, string Message) StayInterview(int staffId)
    {
        var s = _sim.StaffById(staffId);
        if (s == null || s.Agency) return (false, "No such member of staff");
        if (!_sim.Offices.HrActive) return (false, "Stay interviews are held by the HR office. Build and staff one first.");
        if (!CanStayInterview(s)) return (false, $"{s.Name} had a stay interview recently");
        s.LastStayInterviewDay = Today;
        s.Morale = Math.Min(100, s.Morale + Cfg.StayInterviewMorale);
        St.StayInterviews++;
        _sim.Events.Publish(new StaffChangedEvent());
        return (true, $"HR held a stay interview with {s.Name}: they feel listened to");
    }

    public double RetentionBonusCost(StaffMember s) => Math.Round(s.Salary * Cfg.RetentionBonusFraction / 100) * 100;

    public bool CanRetentionBonus(StaffMember s) => !s.Agency && !s.Leaving && s.RetentionBonusUntilDay < Today;

    public (bool Ok, string Message) RetentionBonus(int staffId)
    {
        var s = _sim.StaffById(staffId);
        if (s == null || s.Agency) return (false, "No such member of staff");
        if (!CanRetentionBonus(s)) return (false, $"{s.Name} already has a retention bonus");
        double cost = RetentionBonusCost(s);
        _sim.Finance.Spend(FinanceCategory.Recruitment, cost, _sim.Finance.CostCentre(s));
        s.RetentionBonusUntilDay = Today + Cfg.RetentionBonusDays;
        s.Morale = Math.Min(100, s.Morale + Cfg.RetentionBonusMorale);
        St.RetentionBonuses++;
        _sim.Events.Publish(new StaffChangedEvent());
        return (true, $"{s.Name} paid a £{cost:N0} retention bonus");
    }

    public double CounterOfferRaise(StaffMember s) => Math.Max(500, Math.Round(s.Salary * Cfg.CounterOfferFraction / 100) * 100);

    public bool CanCounterOffer(StaffMember s) => !s.Agency && s.Leaving && !s.CounterOfferMade;

    /// <summary>Someone working their notice is offered a pay rise to stay; they may take it.</summary>
    public (bool Ok, string Message) CounterOffer(int staffId)
    {
        var s = _sim.StaffById(staffId);
        if (s == null || !CanCounterOffer(s)) return (false, "There is nobody to make that offer to");
        s.CounterOfferMade = true;
        double raise = CounterOfferRaise(s);
        double chance = _sim.Offices.HrActive ? Cfg.CounterOfferChanceWithHr : Cfg.CounterOfferChance;
        if (_sim.Rng.Chance(chance))
        {
            s.Leaving = false;
            s.EmploymentStatus = "Employed";
            s.LeavingReason = "";
            s.Salary += raise;
            s.PayRiseBoostUntilDay = Today + 14;
            s.LastPayDecisionDay = Today;
            s.Morale = Math.Min(100, Math.Max(s.Morale, 40) + 15);
            St.CounterOffersWon++;
            _sim.Events.Publish(new StaffChangedEvent());
            return (true, $"{s.Name} accepted £{raise:N0} more a year and is staying");
        }
        St.CounterOffersLost++;
        _sim.Events.Publish(new StaffChangedEvent());
        return (false, $"{s.Name} turned the offer down and is still leaving");
    }

    public void SetWellbeing(bool on) => St.Wellbeing = on;

    public double WellbeingDailyCost => St.Wellbeing ? Cfg.WellbeingCostPerStaffPerDay * _sim.State.Staff.Count(s => !s.Agency) : 0;

    /// <summary>HR's extra morale factors for one person.</summary>
    public IEnumerable<MoraleFactor> MoraleFactors(StaffMember s)
    {
        if (St.Wellbeing) yield return new MoraleFactor("Wellbeing programme", Cfg.WellbeingMorale);
        if (s.LastStayInterviewDay > 0 && Today - s.LastStayInterviewDay < Cfg.StayInterviewCooldownDays)
            yield return new MoraleFactor("Recent stay interview", Cfg.StayInterviewFactor);
        if (s.RetentionBonusUntilDay >= Today) yield return new MoraleFactor("Retention bonus", Cfg.RetentionBonusFactor);
    }

    public void EndOfDay()
    {
        if (St.Wellbeing && WellbeingDailyCost > 0) _sim.Finance.Spend(FinanceCategory.Wellbeing, WellbeingDailyCost, "shared");
    }

    // ---------------------------------------------------------------- leavers and turnover

    public void RecordLeaver(StaffMember s, string reason)
    {
        if (s.Agency) return;
        St.Leavers.Add(new LeaverRecord
        {
            Name = s.Name, Title = StaffMatcher.Title(_sim.Db, s), Day = Today, Reason = reason,
            DaysServed = Math.Max(0, Today - s.HiredDay)
        });
        if (St.Leavers.Count > 80) St.Leavers.RemoveAt(0);
        _sim.State.Stats.Leavers++;
    }

    /// <summary>The player lets someone go: recorded as a dismissal.</summary>
    public (bool Ok, string Message) Dismiss(int staffId)
    {
        var s = _sim.StaffById(staffId);
        if (s == null) return (false, "Staff member no longer exists");
        RecordLeaver(s, "Dismissed");
        return _sim.Assignment.Dismiss(staffId);
    }

    public int PermanentHeadcount => _sim.State.Staff.Count(s => !s.Agency);

    public int LeaversInWindow => St.Leavers.Count(l => Today - l.Day < Cfg.TurnoverWindowDays);

    /// <summary>Leavers over the last four weeks as a share of the workforce.</summary>
    public double TurnoverRate => PermanentHeadcount == 0 ? 0 : (double)LeaversInWindow / PermanentHeadcount;

    /// <summary>The worst thing about someone's job, as HR records it when they resign.</summary>
    public string MainComplaint(StaffMember s)
    {
        var worst = _sim.Morale.Factors(s).Where(f => f.Value < 0).OrderBy(f => f.Value).FirstOrDefault();
        return worst.Label ?? "Personal reasons";
    }
}
