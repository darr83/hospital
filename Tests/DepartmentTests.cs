using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Dev;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Tests;

/// <summary>Phase 5: department unlocks and dependencies, shared facilities, HR and Finance.</summary>
public static class DepartmentTests
{
    private static Simulation New(ulong seed = 42) => Simulation.NewGame(TestRunner.LoadDb(), seed);

    [Test]
    public static void Departments_UnlockFromMilestonesAndNeedDependencies()
    {
        var sim = New(11);
        Check.True(sim.Departments.IsUnlocked("ae"), "A&E unlocked at start");
        Check.True(!sim.Departments.IsUnlocked("shared"), "Shared Facilities locked at start");
        var shared = sim.Db.Departments["shared"];
        Check.True(sim.Departments.Milestones(shared).Count >= 2, "shared has milestones");
        Check.True(sim.Departments.CheckUnlocks().Count == 0, "nothing unlocks on an empty plot");

        foreach (var line in DemoHospital.Build(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.Staff(sim);
        sim.RunMinutes(240);
        Check.True(sim.Departments.IsOperational("ae"), "A&E operational");
        sim.RunMinutes(1440);
        Check.True(sim.State.Stats.Treated >= 25, $"treated {sim.State.Stats.Treated}");
        Check.True(sim.Departments.IsUnlocked("shared"), "Shared Facilities unlocked once A&E is running: " +
            string.Join("; ", sim.Departments.Milestones(shared).Select(m => $"{m.Label} {m.Current}/{m.Target}")));

        // Unlocking never builds anything, and departments with no rooms in this build stay locked.
        Check.True(!sim.State.Rooms.Any(r => sim.Db.Rooms[r.DefId].DepartmentId == "shared"), "no shared rooms built for you");
        Check.True(!sim.Departments.IsUnlocked("radiology"), "radiology not unlocked yet");
        Check.True(!sim.Departments.IsOperational("shared"), "shared not operational without rooms");

        // A department is only operational while its dependencies are.
        foreach (var line in DemoHospital.BuildShared(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffShared(sim);
        sim.RunMinutes(240);
        var report = sim.Departments.Evaluate("shared");
        Check.True(report.Operational, "shared operational: " + string.Join("; ", report.Items.Where(i => !i.Ok).Select(i => i.Text)));
        foreach (var r in sim.State.Rooms.Where(r => r.Status == RoomStatus.Operational && sim.Db.Rooms[r.DefId].DepartmentId == "ae")) r.ClosedByPlayer = true;
        sim.RunMinutes(1);
        Check.True(!sim.Departments.IsOperational("ae"), "A&E closed");
        Check.True(!sim.Departments.IsOperational("shared"), "shared depends on A&E");
    }

    [Test]
    public static void SharedFacilities_ErrandsCleaningAndIncome()
    {
        var sim = New(5);
        DemoHospital.Build(sim);
        DemoHospital.Staff(sim);
        foreach (var line in DemoHospital.BuildShared(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffShared(sim);
        sim.RunMinutes(60);
        foreach (var room in sim.State.Rooms.Where(r => sim.Db.Rooms[r.DefId].DepartmentId == "shared"))
            Check.Equal(RoomStatus.Operational, room.Status, sim.Db.Rooms[room.DefId].Name + ": " +
                string.Join("; ", sim.Operational.Evaluate(room).Items.Where(i => !i.Ok).Select(i => i.Text)));
        Check.True(sim.Offices.HrActive && sim.Offices.FinanceActive, "HR and Finance offices open");
        Check.True(sim.Amenities.CafeOpen(), "café open in the day");

        sim.RunMinutes(2 * 1440);
        var toilets = sim.State.Rooms.Where(r => sim.Db.Rooms[r.DefId].Function == "toilet").ToList();
        int uses = toilets.Sum(r => r.UsesYesterday);
        double retail = sim.State.Finance.History.Sum(d => d.Income.GetValueOrDefault(FinanceCategory.Retail));
        Console.WriteLine($"        toilet uses yesterday {uses}, café and vending income £{retail:F0}, cleanliness " +
                          string.Join(", ", sim.State.Rooms.Where(sim.Amenities.Tracks).Select(r => $"{sim.Db.Rooms[r.DefId].Name} {r.Cleanliness:F0}")));
        Check.True(uses > 3, "patients use the toilets");
        Check.True(retail > 0, "café and vending earn money");
        Check.True(sim.State.Rooms.Where(sim.Amenities.Tracks).All(r => r.Cleanliness > 40), "cleaners keep rooms clean");
        Check.True(sim.State.Patients.All(p => !p.OnErrand || p.State is Sim.Patients.PatientState.WaitingTriage or Sim.Patients.PatientState.WaitingTreatment), "errands only while waiting");
        Check.True(sim.State.Stats.Treated > sim.State.Stats.Arrivals * 0.7, "errands do not stop patients being seen");

        // Staff on breaks use the Staff Room.
        var staffRoom = sim.Fatigue.StaffRoom();
        Check.True(staffRoom != null, "staff room");
        Check.True(sim.State.Staff.Where(s => s.Kind(sim) == "nurse").All(s => sim.Fatigue.BreakRoom(s) == staffRoom), "nurses rest in the staff room");

        // A dirty room gets a cleaner.
        var waiting = sim.State.Rooms.First(r => sim.Db.Rooms[r.DefId].Function == "waiting");
        waiting.Cleanliness = 30;
        sim.RunMinutes(90);
        Check.True(waiting.Cleanliness > 60, $"cleaned: {waiting.Cleanliness:F0}");
    }

    [Test]
    public static void HR_SoftensPayRisesAndAddsCandidates()
    {
        var sim = New(9);
        DemoHospital.Build(sim);
        DemoHospital.Staff(sim);
        sim.RunMinutes(60);
        sim.State.Candidates.Clear();
        int before = sim.Recruitment.GetCandidates("nurse", "registered_nurse", "emergency_nursing").Count;
        var nurse = sim.State.Staff.First(s => s.RoleId == "nurse");
        double targetBefore = sim.Morale.Target(nurse);

        foreach (var line in DemoHospital.BuildShared(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffShared(sim);
        sim.RunMinutes(120);
        Check.True(sim.Offices.HrActive, "HR open");
        Check.True(sim.Morale.Factors(nurse).Any(f => f.Label.StartsWith("HR")), "HR morale factor");
        Check.True(sim.Morale.Target(nurse) > targetBefore, $"morale target rises with HR and a staff room: {targetBefore:F0} -> {sim.Morale.Target(nurse):F0}");

        sim.State.Candidates.Clear();
        int after = sim.Recruitment.GetCandidates("nurse", "registered_nurse", "emergency_nursing").Count;
        Check.Equal(before + sim.Db.SharedFacilities.HrExtraCandidates, after, "HR widens the search");

        // Pay rise asks are smaller with HR.
        nurse.Morale = 10;
        nurse.LastPayDecisionDay = -100;
        for (int i = 0; i < 40 && nurse.PayRiseRequested <= 0; i++)
        {
            nurse.Morale = 10;
            nurse.Leaving = false;
            sim.Morale.EndOfDay();
        }
        nurse.Morale = 10;
        Check.True(nurse.PayRiseRequested > 0, "pay rise asked");
        double full = Math.Round(nurse.Salary * sim.Db.Staffing.PayRiseFraction / 100) * 100;
        Check.True(nurse.PayRiseRequested < full, $"smaller ask with HR: {nurse.PayRiseRequested} < {full}");
        Check.True(sim.Morale.AtRisk().Contains(nurse), "HR flags the nurse as at risk");
    }

    [Test]
    public static void Finance_TracksDepartmentsAndAdvises()
    {
        var sim = New(3);
        DemoHospital.Build(sim);
        DemoHospital.Staff(sim);
        foreach (var line in DemoHospital.BuildShared(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffShared(sim);
        sim.RunMinutes(2 * 1440);
        var accounts = sim.FinanceAnalysis.Profitability(7);
        Console.WriteLine("        " + string.Join("; ", accounts.Select(a => $"{a.Name} income £{a.Income:N0} costs £{a.Costs:N0}")));
        var ae = accounts.FirstOrDefault(a => a.DepartmentId == "ae");
        Check.True(ae != null && ae.Income > 0 && ae.Costs > 0, "A&E has income and costs");
        var shared = accounts.FirstOrDefault(a => a.DepartmentId == "shared");
        Check.True(shared != null && shared.Costs > 0, "shared facilities have costs");
        var day = sim.State.Finance.History.Last();
        Check.True(Math.Abs(day.IncomeByDept.Values.Sum() - day.RunningIncome) < 0.01, "department income adds up");
        Check.True(Math.Abs(day.ExpensesByDept.Values.Sum() - day.RunningExpenses) < 0.01, "department costs add up");
        Check.True(sim.FinanceAnalysis.StaffCosts().Sum(x => x.AnnualCost) - sim.State.Staff.Sum(s => s.Salary) < 0.01, "staff costs add up");
        Check.Equal(7, sim.FinanceAnalysis.Forecast(7).Count, "seven day forecast");
        Check.True(sim.FinanceAnalysis.Advice().Count > 0, "advice");
    }

    [Test]
    public static void RoomShifts_DayOnlyOfficesNeedNoNightCover()
    {
        var sim = New(4);
        DemoHospital.Build(sim);
        DemoHospital.Staff(sim);
        DemoHospital.BuildShared(sim);
        DemoHospital.StaffShared(sim);
        Check.True(sim.State.Staff.Where(s => s.RoleId.StartsWith("hr_") || s.RoleId.StartsWith("finance_") || s.RoleId == "catering_staff").All(s => s.Shift == "day"), "office staff work days");
        Check.True(sim.Assignment.Shortages().Count == 0, "no night gaps for day-only rooms: " + string.Join("; ", sim.Assignment.Shortages()));
        var hire = sim.Recruitment.HireFirst("hr_officer", "standard", "");
        Check.Equal("day", hire!.Shift, "new HR officer hired onto days");
    }
}

internal static class StaffKindExtensions
{
    public static string Kind(this StaffMember s, Simulation sim) => sim.Db.Roles[s.RoleId].Kind;
}
