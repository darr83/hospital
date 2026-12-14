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

/// <summary>Phase 10 part 1: Cardiology, Neurology, Respiratory, Orthopaedics and the Mortuary.</summary>
public static class SpecialityTests
{
    private static Simulation Full(ulong seed, bool mortuaryStaff = true)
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
        DemoHospital.StaffSurgery(sim);
        foreach (var line in DemoHospital.BuildDaySurgery(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffDaySurgery(sim);
        foreach (var line in DemoHospital.BuildOutpatients(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffOutpatients(sim);
        foreach (var line in DemoHospital.BuildSpecialities(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffSpecialities(sim);
        if (!mortuaryStaff)
            foreach (var s in sim.State.Staff.Where(s => s.RoleId == "mortuary_technician").ToList()) sim.Assignment.Dismiss(s.Id);
        return sim;
    }

    private static List<List<HistoryEntry>> Histories(Simulation sim) =>
        sim.State.PatientRecords.Select(r => r.History).Concat(sim.State.Patients.Select(p => p.History)).ToList();

    private static void Print(Simulation sim)
    {
        foreach (var d in SpecialistDepartments())
            foreach (var line in sim.Specialist.Summary(d)) Console.WriteLine($"        {d}: {line}");
        foreach (var line in sim.Mortuary.Summary()) Console.WriteLine("        mortuary: " + line);
    }

    private static string[] SpecialistDepartments() => BlueprintHospital.Sim.Specialities.SpecialistDepartments.Ids;

    [Test]
    public static void Specialities_RoomsOperateWithStaff()
    {
        var sim = Full(61);
        sim.RunMinutes(150);
        foreach (var room in sim.State.Rooms.Where(r => sim.Db.Rooms[r.DefId].DepartmentId is "cardiology" or "neurology" or "respiratory" or "orthopaedics" or "mortuary"))
        {
            var def = sim.Db.Rooms[room.DefId];
            if (def.Shifts.Count > 0 && !def.Shifts.Contains("day")) continue; // the sleep lab runs at night
            Check.Equal(RoomStatus.Operational, room.Status, def.Name + ": " +
                string.Join("; ", sim.Operational.Evaluate(room).Items.Where(i => !i.Ok).Select(i => i.Text)));
        }
        foreach (var d in new[] { "cardiology", "neurology", "respiratory", "orthopaedics", "mortuary" })
            Check.True(sim.Departments.IsOperational(d), d + " open: " + string.Join("; ", sim.Departments.Evaluate(d).Items.Where(i => !i.Ok).Select(i => i.Text)));
        foreach (var c in sim.Db.Clinics.Values.Where(c => sim.State.Rooms.Any(r => r.DefId == c.RoomId))) Check.True(sim.Outpatients.ClinicOpen(c.Id), c.Name + " open");
        Check.True(sim.Assignment.Shortages().Count == 0, "all posts covered: " + string.Join("; ", sim.Assignment.Shortages()));
    }

    [Test]
    public static void Cardiology_HeartAttackGetsStentAndHeartWard()
    {
        var sim = Full(62);
        sim.RunMinutes(60);
        for (int i = 0; i < 3; i++) { sim.Arrivals.SpawnWalkIn("heart_attack"); sim.RunMinutes(5); }
        sim.RunMinutes(2 * 1440);
        Print(sim);
        var st = sim.State.Stats;
        var all = Histories(sim);
        Check.True(st.PciProcedures >= 2, "primary PCI done: " + st.PciProcedures);
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("cath lab"))), "cath lab logged");
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("Heart Ward"))), "heart ward used");
        double cardio = sim.State.Finance.History.Sum(d => d.IncomeByDept.GetValueOrDefault("cardiology"));
        Check.True(cardio > 0, "cardiology earns");
        foreach (var p in sim.State.Patients.Where(p => p.State is not (PatientState.OnWard or PatientState.AwaitingBed)))
            Check.True(sim.State.TimeSeconds - p.StateSince < 12 * 3600, $"{p.Name} stuck in {p.State}");
    }

    [Test]
    public static void Orthopaedics_HipFractureOperatedWithPhysio()
    {
        var sim = Full(63);
        sim.RunMinutes(60);
        for (int i = 0; i < 3; i++) { sim.Arrivals.SpawnWalkIn("fractured_hip"); sim.RunMinutes(5); }
        sim.RunMinutes(4 * 1440);
        Print(sim);
        var all = Histories(sim);
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("orthopaedic") && e.Text.Contains("referred"))), "orthopaedic surgeons referred");
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("Hemiarthroplasty") || e.Text.Contains("hemiarthroplasty"))), "hip operation logged");
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("Orthopaedic Ward"))), "orthopaedic ward used");
        Check.True(sim.State.Stats.PhysioSessions >= 2, "physiotherapy given: " + sim.State.Stats.PhysioSessions);
    }

    [Test]
    public static void Clinics_TestsAndSleepStudies()
    {
        var sim = Full(64);
        sim.RunMinutes(5 * 1440);
        // Sleep studies come from a random share of respiratory referrals, so allow a few more nights if needed.
        for (int d = 0; d < 4 && sim.State.Outpatients.TestCounts.GetValueOrDefault("sleep_study") == 0; d++) sim.RunMinutes(1440);
        Print(sim);
        var tests = sim.State.Outpatients.TestCounts;
        Console.WriteLine("        tests: " + string.Join(", ", tests.Select(kv => $"{kv.Key} {kv.Value}")));
        Check.True(tests.Values.Sum() >= 5, "clinic tests done");
        Check.True(tests.Keys.Count(k => k != "sleep_study") >= 3, "several kinds of test");
        Check.True(tests.GetValueOrDefault("sleep_study") >= 1, "a sleep study done overnight");
        Check.True(sim.State.Stats.OpTests >= 5, "op tests counted");
        foreach (var p in sim.State.Patients.Where(p => p.State is >= PatientState.OpArriving and <= PatientState.OpSleepStudy))
            Check.True(sim.State.TimeSeconds - p.StateSince < 12 * 3600, $"{p.Name} stuck in {p.State}");
    }

    [Test]
    public static void Mortuary_StoresAndReleases()
    {
        var sim = Full(65);
        sim.RunMinutes(60);
        var victims = new List<Patient>();
        for (int i = 0; i < 2; i++)
        {
            var p = sim.Arrivals.SpawnWalkIn("heart_attack");
            sim.RunMinutes(30);
            if (p != null) { victims.Add(p); sim.AEFlow.OnPatientDied(p); }
        }
        sim.RunMinutes(60);
        Check.True(sim.State.Stats.MortuaryAdmissions >= 2, "bodies stored: " + sim.State.Stats.MortuaryAdmissions);
        Check.Equal(0, sim.State.Stats.MortuaryFullDiversions, "no diversions");
        sim.RunMinutes(2 * 1440);
        Print(sim);
        Check.True(sim.State.Stats.MortuaryReleases >= 2, "funeral director collected: " + sim.State.Stats.MortuaryReleases);
        foreach (var v in victims)
            Check.True(sim.State.Mortuary.Bodies.All(b => b.Name != v.Name), v.Name + " collected by the funeral director");
    }

    [Test]
    public static void Mortuary_FullDivertsWithoutTechnician()
    {
        var sim = Full(66, mortuaryStaff: false);
        sim.RunMinutes(60);
        int cap = sim.Mortuary.Capacity;
        Check.True(cap >= 3, "capacity " + cap);
        for (int i = 0; i < cap + 2; i++)
        {
            var p = sim.Arrivals.SpawnWalkIn("migraine");
            sim.RunMinutes(10);
            if (p != null && p.State is not (PatientState.Deceased or PatientState.BeingRemoved)) sim.AEFlow.OnPatientDied(p);
            sim.RunMinutes(20);
        }
        sim.RunMinutes(120);
        Print(sim);
        Check.True(sim.State.Mortuary.Bodies.Count <= cap, "never over capacity");
        Check.True(sim.State.Stats.MortuaryFullDiversions >= 1, "diverted when full");
        Check.Equal(0, sim.State.Stats.MortuaryReleases, "no releases without paperwork");
    }

    [Test]
    public static void Specialities_SaveLoadContinues()
    {
        var sim = Full(67);
        sim.RunMinutes(1440 + 3 * 60);
        { sim.Arrivals.SpawnWalkIn("heart_attack"); sim.RunMinutes(5); }
        sim.RunMinutes(60);
        string json = SaveManager.Serialize(sim.State);
        var loaded = Simulation.FromState(TestRunner.LoadDb(), SaveManager.Deserialize(json));
        Check.Equal(sim.State.Mortuary.Bodies.Count, loaded.State.Mortuary.Bodies.Count, "mortuary kept");
        Check.Equal(sim.State.Outpatients.TestCounts.Values.Sum(), loaded.State.Outpatients.TestCounts.Values.Sum(), "test counts kept");
        loaded.RunMinutes(1440);
        sim.RunMinutes(1440);
        Check.Equal(sim.State.Stats.PciProcedures, loaded.State.Stats.PciProcedures, "same PCIs after reload");
        Check.Equal(sim.State.Stats.OpTests, loaded.State.Stats.OpTests, "same tests after reload");
    }
}
