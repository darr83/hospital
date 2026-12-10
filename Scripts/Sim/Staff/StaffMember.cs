using System.Collections.Generic;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Staff;

public sealed class StaffMember : Agent
{
    public string RoleId { get; set; } = "";
    public string GradeId { get; set; } = "";
    public int GradeRank { get; set; } = 1;
    public string SpecialityId { get; set; } = "";
    public double Salary { get; set; }
    public int ExperienceYears { get; set; }
    /// <summary>Clinical or professional skill, 0 to 1.</summary>
    public double Skill { get; set; }
    /// <summary>Work speed multiplier, about 0.8 to 1.2.</summary>
    public double Efficiency { get; set; } = 1;
    public List<string> Qualifications { get; set; } = new();
    public string DepartmentId { get; set; } = "";
    /// <summary>Room this person is stationed in, or 0 for the department floor team / unassigned.</summary>
    public int RoomId { get; set; }
    public int StationFurnitureId { get; set; }
    public string Shift { get; set; } = "All day";
    public double Fatigue { get; set; }
    public double Morale { get; set; } = 75;
    public string EmploymentStatus { get; set; } = "Employed";
    public int TaskId { get; set; }
}

public sealed class StaffCandidate
{
    public int Id { get; set; }
    public string Key { get; set; } = "";
    public int GeneratedDay { get; set; }
    public string Name { get; set; } = "";
    public string RoleId { get; set; } = "";
    public string GradeId { get; set; } = "";
    public string SpecialityId { get; set; } = "";
    public double Salary { get; set; }
    public int ExperienceYears { get; set; }
    public double Skill { get; set; }
    public double Efficiency { get; set; }
    public List<string> Qualifications { get; set; } = new();
}

public static class StaffMatcher
{
    public static bool Matches(StaffMember s, StaffMatch m) =>
        s.RoleId == m.RoleId
        && (m.SpecialityId == "" || s.SpecialityId == m.SpecialityId)
        && s.GradeRank >= m.MinGradeRank;

    public static bool MatchesAny(GameDatabase db, StaffMember s, List<StaffMatch> anyOf)
    {
        foreach (var m in anyOf)
            if (Matches(s, m)) return true;
        return false;
    }

    public static string Title(GameDatabase db, StaffMember s) => Title(db, s.RoleId, s.GradeId, s.SpecialityId);

    public static string Title(GameDatabase db, string roleId, string gradeId, string specialityId)
    {
        var role = db.Roles[roleId];
        string title = role.Name;
        if (role.Kind != "other")
        {
            var grade = role.Grades.Find(g => g.Id == gradeId);
            if (grade != null) title = grade.Name;
        }
        if (specialityId != "" && db.Specialities.TryGetValue(specialityId, out var spec)) title += $" ({spec.Name})";
        return title;
    }
}
