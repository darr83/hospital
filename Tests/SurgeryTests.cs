using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Dev;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Save;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Tests;

/// <summary>Phase 8: surgery, critical care and day surgery.</summary>
public static class SurgeryTests
{
    private static Simulation Full(ulong seed, bool daySurgery = true, bool staffSurgery = true)
    {
        var sim = Simulation.NewGame(TestRunner.LoadDb(), seed);
        foreach (var line in DemoHospital.Build(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.Staff(sim);
        foreach (var line in DemoHospital.BuildShared(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffShared(sim);
        foreach (var line in DemoHospital.BuildDiagnostics(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffDiagnostics(sim);
        foreach (var line in DemoHospital.BuildInpatient(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffInpatient(sim);
        foreach (var line in DemoHospital.BuildSurgery(sim)) Check.True(!line.Contains("FAILED"), line);
        if (staffSurgery) DemoHospital.StaffSurgery(sim);
        if (daySurgery)
        {
            foreach (var line in DemoHospital.BuildDaySurgery(sim)) Check.True(!line.Contains("FAILED"), line);
            DemoHospital.StaffDaySurgery(sim);
        }
        return sim;
    }

    private static void Print(Simulation sim)
    {
        var st = sim.State.Stats;
        Console.WriteLine($"        arrivals {st.Arrivals}, theatre requests {st.TheatreRequests}, operations {st.Operations} " +
                          $"(emergency {st.EmergencyOperations}, elective {st.ElectiveOperations}), day cases {st.DayCases}, " +
                          $"complications {st.Complications}, negative {st.NegativeOperations}, theatre transfers {st.TheatreTransfers}, " +
                          $"referrals {st.Referrals}, cancellations {st.Cancellations}, admissions {st.Admissions}, deaths {st.Deaths}");
    }

    [Test]
    public static void Surgery_RoomsOperateWithTeam()
    {
        var sim = Full(41);
        sim.RunMinutes(120);
        foreach (var room in sim.State.Rooms.Where(r => sim.Db.Rooms[r.DefId].DepartmentId is "surgery" or "day_surgery"))
            Check.Equal(RoomStatus.Operational, room.Status, sim.Db.Rooms[room.DefId].Name + ": " +
                string.Join("; ", sim.Operational.Evaluate(room).Items.Where(i => !i.Ok).Select(i => i.Text)));
        Check.True(sim.Surgery.CanOperate, "surgery open: " + string.Join("; ", sim.Departments.Evaluate("surgery").Items.Where(i => !i.Ok).Select(i => i.Text)));
        Check.True(sim.Surgery.ElectivesOpen, "day surgery open: " + string.Join("; ", sim.Departments.Evaluate("day_surgery").Items.Where(i => !i.Ok).Select(i => i.Text)));
        Check.True(sim.Inpatient.Beds("icu").Count >= 2, "ICU beds: " + sim.Inpatient.Beds("icu").Count);
        Check.True(sim.Inpatient.Beds("hdu").Count >= 2, "HDU beds: " + sim.Inpatient.Beds("hdu").Count);
        Check.True(sim.Assignment.Shortages().Count == 0, "all posts covered: " + string.Join("; ", sim.Assignment.Shortages()));
    }

    [Test]
    public static void Emergency_AppendicitisIsOperatedOn()
    {
        var sim = Full(42, daySurgery: false);
        sim.RunMinutes(60);
        for (int i = 0; i < 4; i++) { sim.Arrivals.SpawnWalkIn("appendicitis"); sim.RunMinutes(5); }
        sim.RunMinutes(2 * 1440);
        Print(sim);
        var st = sim.State.Stats;
        var all = sim.State.PatientRecords.Select(r => r.History).Concat(sim.State.Patients.Select(p => p.History)).ToList();
        Check.True(st.TheatreRequests >= 3, "surgeons asked to operate");
        Check.True(st.EmergencyOperations >= 3, "emergency operations done");
        Check.True(all.Any(h => h.Any(e => e.Text.StartsWith("Anaesthetised"))), "anaesthetic logged");
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("in recovery") || e.Text.Contains("Recovery"))), "recovery logged");
        Check.True(!all.Any(h => h.Any(e => e.Text.Contains("no theatres yet"))), "no transfers for lack of theatres");
        double income = sim.State.Finance.History.Sum(d => d.Income.GetValueOrDefault(FinanceCategory.SurgicalActivity));
        Check.True(income > 0, "surgical activity paid");
        foreach (var p in sim.State.Patients.Where(p => p.State is not (PatientState.OnWard or PatientState.AwaitingBed)))
            Check.True(sim.State.TimeSeconds - p.StateSince < 12 * 3600, $"{p.Name} stuck in {p.State}");
    }

    [Test]
    public static void Theatre_WaitsWithoutTeam_ThenTransfers()
    {
        var sim = Full(43, daySurgery: false, staffSurgery: false);
        sim.RunMinutes(60);
        Check.True(!sim.Surgery.CanOperate, "no team, no surgery");
        { sim.Arrivals.SpawnWalkIn("appendicitis"); sim.RunMinutes(5); }
        sim.RunMinutes(1440);
        Check.Equal(0, sim.State.Stats.Operations, "nobody operated");
        Check.True(!sim.State.Patients.Any(p => p.State is PatientState.ToAnaesthetic or PatientState.InTheatre), "nobody in theatre");
    }

    [Test]
    public static void CriticalCare_AdmitsAndStepsDown()
    {
        var sim = Full(44, daySurgery: false);
        sim.RunMinutes(60);
        for (int i = 0; i < 4; i++) { sim.Arrivals.SpawnWalkIn("sepsis", "severe"); sim.RunMinutes(5); }
        for (int i = 0; i < 2; i++) { sim.Arrivals.SpawnWalkIn("bowel_obstruction"); sim.RunMinutes(5); }
        sim.RunMinutes(4 * 1440);
        Print(sim);
        var all = sim.State.PatientRecords.Select(r => r.History).Concat(sim.State.Patients.Select(p => p.History)).ToList();
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("HDU") || e.Text.Contains("ICU") || e.Text.Contains("intensive care") || e.Text.Contains("high dependency"))),
            "critical care used");
        Check.True(sim.State.Patients.Any(p => p.IcuMinutes + p.HduMinutes > 0) ||
                   sim.State.PatientRecords.Any(r => r.History.Any(e => e.Text.Contains("Moved to"))), "critical care time counted");
        double cc = sim.State.Finance.History.Sum(d => d.Income.GetValueOrDefault(FinanceCategory.CriticalCare));
        Console.WriteLine($"        critical care income £{cc:0}");
    }

    [Test]
    public static void DaySurgery_ElectivesBookedAndDone()
    {
        var sim = Full(45);
        sim.RunMinutes(3 * 1440 + 20 * 60);
        Print(sim);
        var st = sim.State.Stats;
        Check.True(st.Referrals >= 5, "GP referrals arrive");
        Check.True(st.ElectiveOperations >= 3, "planned operations done");
        Check.True(st.DayCases >= 2, "day cases sent home the same day");
        var records = sim.State.PatientRecords;
        Check.True(records.Any(r => r.History.Any(h => h.Text.StartsWith("Pre-operative checks"))), "pre-op check logged");
        foreach (var p in sim.State.Patients.Where(p => p.Elective && p.State is not (PatientState.OnWard or PatientState.AwaitingBed)))
            Check.True(sim.State.TimeSeconds - p.StateSince < 8 * 3600, $"{p.Name} stuck in {p.State}");
    }

    [Test]
    public static void Surgery_SaveLoadContinues()
    {
        var sim = Full(46);
        sim.RunMinutes(1440 + 10 * 60);
        { sim.Arrivals.SpawnWalkIn("appendicitis"); sim.RunMinutes(5); }
        sim.RunMinutes(90);
        string json = SaveManager.Serialize(sim.State);
        var loaded = Simulation.FromState(TestRunner.LoadDb(), SaveManager.Deserialize(json));
        Check.Equal(sim.State.Surgery.WaitingList.Count, loaded.State.Surgery.WaitingList.Count, "waiting list kept");
        loaded.RunMinutes(1440);
        sim.RunMinutes(1440);
        Check.Equal(sim.State.Stats.Operations, loaded.State.Stats.Operations, "same operations after reload");
    }
}
