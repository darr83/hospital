using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Staff;

/// <summary>
/// Recruitment as the brief describes it: doctors and nurses are found by grade then speciality, everyone
/// else by job role. Each search has its own small candidate pool that refreshes daily.
/// </summary>
public sealed class StaffRecruitmentManager
{
    private readonly Simulation _sim;

    public StaffRecruitmentManager(Simulation sim) => _sim = sim;

    public IEnumerable<StaffRoleDefinition> HireableRoles(string kind) =>
        _sim.Db.Roles.Values.Where(r => r.Kind == kind && IsRoleAvailable(r));

    public bool IsRoleAvailable(StaffRoleDefinition role) =>
        role.Departments.Contains("*") || role.Departments.Any(d => _sim.State.UnlockedDepartments.Contains(d));

    /// <summary>Only specialities relevant to an unlocked department are offered.</summary>
    public IEnumerable<SpecialityDefinition> AvailableSpecialities(string kind) =>
        _sim.Db.Specialities.Values.Where(s => s.Kind == kind && s.Departments.Any(d => _sim.State.UnlockedDepartments.Contains(d)));

    public List<StaffCandidate> GetCandidates(string roleId, string gradeId, string specialityId)
    {
        string key = $"{roleId}|{gradeId}|{specialityId}";
        int today = _sim.Clock.Day;
        _sim.State.Candidates.RemoveAll(c => c.Key == key && c.GeneratedDay != today);
        var pool = _sim.State.Candidates.Where(c => c.Key == key).ToList();
        if (pool.Count > 0) return pool;

        var role = _sim.Db.Roles[roleId];
        var grade = role.Grades.Find(g => g.Id == gradeId) ?? role.Grades[0];
        // Better reputation attracts stronger applicants.
        double reputationBoost = (_sim.State.Reputation - 50) / 500.0;
        // An HR office widens the search and screens applicants better.
        bool hr = _sim.Offices.HrActive;
        if (hr) reputationBoost += _sim.Db.SharedFacilities.HrCandidateSkillBonus;
        // Reputation and recruitment campaigns bring more (and, for a campaign, better) applicants.
        reputationBoost += _sim.Hr.CandidateSkillBonus(role.Kind);
        int count = Math.Max(1, _sim.Db.Settings.CandidatesPerSearch + (hr ? _sim.Db.SharedFacilities.HrExtraCandidates : 0) + _sim.Hr.ExtraCandidates(role.Kind));
        for (int i = 0; i < count; i++)
        {
            double quality = _sim.Rng.NextDouble();
            double skill = Math.Clamp(grade.SkillMin + (grade.SkillMax - grade.SkillMin) * quality + reputationBoost, 0.05, 0.99);
            double salary = grade.SalaryMin + (grade.SalaryMax - grade.SalaryMin) * Math.Clamp(quality + _sim.Rng.Range(-0.15, 0.15), 0, 1);
            var candidate = new StaffCandidate
            {
                Id = _sim.State.AllocateId(),
                Key = key,
                GeneratedDay = today,
                Name = $"{_sim.Rng.Pick(_sim.Db.Names.FirstNames)} {_sim.Rng.Pick(_sim.Db.Names.LastNames)}",
                RoleId = roleId,
                GradeId = grade.Id,
                SpecialityId = specialityId,
                Salary = Math.Round(salary / 100) * 100,
                ExperienceYears = _sim.Rng.Range(grade.ExperienceMin, grade.ExperienceMax + 1),
                Skill = Math.Round(skill, 2),
                Efficiency = Math.Round(_sim.Rng.Range(0.85, 1.15), 2),
                Qualifications = new List<string>(grade.Qualifications)
            };
            _sim.State.Candidates.Add(candidate);
            pool.Add(candidate);
        }
        return pool;
    }

    public (StaffMember? Staff, string Message) Hire(int candidateId)
    {
        var c = _sim.State.Candidates.FirstOrDefault(x => x.Id == candidateId);
        if (c == null) return (null, "That candidate is no longer available");
        var role = _sim.Db.Roles[c.RoleId];
        var grade = role.Grades.Find(g => g.Id == c.GradeId) ?? role.Grades[0];
        var staff = new StaffMember
        {
            Id = _sim.State.AllocateId(),
            Name = c.Name,
            RoleId = c.RoleId,
            GradeId = c.GradeId,
            GradeRank = grade.Rank,
            SpecialityId = c.SpecialityId,
            Salary = c.Salary,
            ExperienceYears = c.ExperienceYears,
            Skill = c.Skill,
            Efficiency = c.Efficiency,
            Qualifications = c.Qualifications,
            Shift = _sim.Shifts.BalancedShift(c.RoleId),
            // They arrive for their first shift; the shift manager brings them on site when it starts.
            Duty = StaffDuty.OffDuty,
            LastPayDecisionDay = _sim.Clock.Day,
            HiredDay = _sim.Clock.Day
        };
        var entrance = _sim.SiteEntrance;
        _sim.Movement.Place(staff, entrance);
        _sim.State.Staff.Add(staff);
        _sim.State.Candidates.Remove(c);
        _sim.Events.Publish(new StaffChangedEvent());
        return (staff, $"{staff.Name} hired as {StaffMatcher.Title(_sim.Db, staff)}");
    }

    /// <summary>Hires the first candidate from a search. Used by tests and the demo scenario.</summary>
    public StaffMember? HireFirst(string roleId, string gradeId, string specialityId)
    {
        var pool = GetCandidates(roleId, gradeId, specialityId);
        return pool.Count == 0 ? null : Hire(pool[0].Id).Staff;
    }
}
