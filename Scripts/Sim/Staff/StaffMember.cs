using System.Collections.Generic;
using System.Text.Json.Serialization;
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
    /// <summary>Shift pattern id from staffing.json ("day" or "night").</summary>
    public string Shift { get; set; } = "day";
    public StaffDuty Duty { get; set; } = StaffDuty.OnDuty;
    /// <summary>0 fresh to 100 exhausted.</summary>
    public double Fatigue { get; set; }
    /// <summary>0 miserable to 100 delighted.</summary>
    public double Morale { get; set; } = 70;
    public string EmploymentStatus { get; set; } = "Employed";
    public int TaskId { get; set; }

    public long ShiftStartedAt { get; set; }
    public int BreaksTaken { get; set; }
    public long BreakEndsAt { get; set; }
    public long SickUntil { get; set; }
    /// <summary>Set once they have handed in their notice: they leave for good at the end of their next shift.</summary>
    public bool Leaving { get; set; }
    public double PayRiseRequested { get; set; }
    public int PayRiseRequestedDay { get; set; }
    public int LastPayDecisionDay { get; set; } = -100;
    public int PayRiseBoostUntilDay { get; set; }
    public int PayRiseRefusedUntilDay { get; set; }

    /// <summary>An agency or locum worker booked for one shift; leaves the books when the shift ends.</summary>
    public bool Agency { get; set; }
    public int HiredDay { get; set; }
    public int LastStayInterviewDay { get; set; }
    public int RetentionBonusUntilDay { get; set; }
    public bool CounterOfferMade { get; set; }
    /// <summary>What HR recorded as their main reason when they resigned.</summary>
    public string LeavingReason { get; set; } = "";

    // Rolling figures for the daily morale review.
    public double FatigueSum { get; set; }
    public int FatigueSamples { get; set; }
    public double AverageFatigueYesterday { get; set; }
    public int MissedBreaks { get; set; }
    public int MissedBreaksYesterday { get; set; }

    [JsonIgnore] public bool OnSite => Duty is StaffDuty.OnDuty or StaffDuty.OnBreak or StaffDuty.GoingHome;
    /// <summary>On site and able to take work right now.</summary>
    [JsonIgnore] public bool Available => Duty == StaffDuty.OnDuty && Working;
    /// <summary>Employed or agency: not working their notice.</summary>
    [JsonIgnore] public bool Working => EmploymentStatus is "Employed" or "Agency";
}

public enum StaffDuty { OffDuty, OnDuty, OnBreak, GoingHome, Sick }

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
