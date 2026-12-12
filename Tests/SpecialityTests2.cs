using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Dev;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Save;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Tests;

/// <summary>Phase 10 part 2: ENT, Gynaecology, Gastroenterology and Oncology.</summary>
public static class SpecialityTests2
{
    private static readonly string[] Depts = { "ent", "gynaecology", "gastroenterology", "oncology" };

    internal static Simulation Full(ulong seed)
    {
        var sim = Simulation.NewGame(TestRunner.LoadDb(), seed);
        void Ok(List<string> log) { foreach (var line in log) Check.True(!line.Contains("FAILED"), line); }
        Ok(DemoHospital.Build(sim)); DemoHospital.Staff(sim);
        Ok(DemoHospital.BuildShared(sim)); DemoHospital.StaffShared(sim);
        Ok(DemoHospital.BuildDiagnostics(sim)); DemoHospital.StaffDiagnostics(sim);
        Ok(DemoHospital.BuildInpatient(sim)); DemoHospital.StaffInpatient(sim);
        Ok(DemoHospital.BuildSurgery(sim)); DemoHospital.StaffSurgery(sim);
        Ok(DemoHospital.BuildDaySurgery(sim)); DemoHospital.StaffDaySurgery(sim);
        Ok(DemoHospital.BuildOutpatients(sim)); DemoHospital.StaffOutpatients(sim);
        Ok(DemoHospital.BuildSpecialities(sim)); DemoHospital.StaffSpecialities(sim);
        Ok(DemoHospital.BuildSpecialities2(sim)); DemoHospital.StaffSpecialities2(sim);
        return sim;
    }

    private static List<List<HistoryEntry>> Histories(Simulation sim) =>
        sim.State.PatientRecords.Select(r => r.History).Concat(sim.State.Patients.Select(p => p.History)).ToList();

    private static void Print(Simulation sim)
    {
        foreach (var d in Depts)
            foreach (var line in sim.Specialist.Summary(d)) Console.WriteLine($"        {d}: {line}");
    }

    [Test]
    public static void Specialities2_RoomsOperateWithStaff()
    {
        var sim = Full(71);
        sim.RunMinutes(150);
        foreach (var room in sim.State.Rooms.Where(r => Depts.Contains(sim.Db.Rooms[r.DefId].DepartmentId)))
            Check.Equal(RoomStatus.Operational, room.Status, sim.Db.Rooms[room.DefId].Name + ": " +
                string.Join("; ", sim.Operational.Evaluate(room).Items.Where(i => !i.Ok).Select(i => i.Text)));
        foreach (var d in Depts)
            Check.True(sim.Departments.IsOperational(d), d + " open: " + string.Join("; ", sim.Departments.Evaluate(d).Items.Where(i => !i.Ok).Select(i => i.Text)));
        foreach (var c in sim.Db.Clinics.Values.Where(c => sim.State.Rooms.Any(r => r.DefId == c.RoomId)))
            Check.True(sim.Outpatients.ClinicOpen(c.Id), c.Name + " open");
        Check.True(sim.Assignment.Shortages().Count == 0, "all posts covered: " + string.Join("; ", sim.Assignment.Shortages()));
        Check.True(sim.State.Staff.Any(s => s.SpecialityId == "ent" && s.RoomId == 0 && s.DepartmentId == "ent"), "an ENT surgeon on the ENT floor team");
    }

    [Test]
    public static void Gastro_BleedGetsEmergencyEndoscopy()
    {
        var sim = Full(72);
        sim.RunMinutes(150);
        for (int i = 0; i < 3; i++) { sim.Arrivals.SpawnWalkIn("upper_gi_bleed"); sim.RunMinutes(5); }
        sim.RunMinutes(2 * 1440);
        Print(sim);
        Check.True(sim.State.Stats.EmergencyEndoscopies >= 2, "emergency endoscopies: " + sim.State.Stats.EmergencyEndoscopies);
        Check.True(Histories(sim).Any(h => h.Any(e => e.Text.Contains("endoscopy room"))), "endoscopy room logged");
        foreach (var p in sim.State.Patients.Where(p => p.State is not (PatientState.OnWard or PatientState.AwaitingBed)))
            Check.True(sim.State.TimeSeconds - p.StateSince < 12 * 3600, $"{p.Name} stuck in {p.State}");
    }

    [Test]
    public static void Gynae_EctopicOperatedByGynaecologist()
    {
        var sim = Full(73);
        sim.RunMinutes(150);
        var spawned = new List<Patient>();
        for (int i = 0; i < 3; i++) { spawned.Add(sim.Arrivals.SpawnWalkIn("ectopic_pregnancy")); sim.RunMinutes(5); }
        Check.True(spawned.All(p => p.Gender == "Female"), "ectopic patients are women");
        sim.RunMinutes(2 * 1440);
        Print(sim);
        var all = Histories(sim);
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("gynaecology surgeons"))), "referred to the gynaecology surgeons");
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("salpingectomy"))), "operation logged");
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("Gynaecology Ward"))), "gynaecology ward used");
    }

    [Test]
    public static void Clinics2_ScopesChemoAndElectives()
    {
        var sim = Full(74);
        // Theatre lists take the longest waiters first and general surgery fills them, so one ENT patient has waited a month.
        sim.Surgery.AddToWaitingList("Long Waiter", 30, "Female", "recurrent_tonsillitis", sim.State.TimeSeconds - 30L * 86400);
        // Only the last 150 patient records are kept, so note planned ENT and gynae operations as they happen.
        var electives = new HashSet<string>();
        // Clinic referrals are random, so allow a few more days if the rarer tests have not come up yet.
        for (int h = 0; h < 6 * 24 || (h < 10 * 24 && new[] { "hearing_test", "colposcopy", "chemotherapy" }.Any(t => sim.State.Outpatients.TestCounts.GetValueOrDefault(t) == 0)); h++)
        {
            sim.RunMinutes(60);
            foreach (var hist in Histories(sim))
                foreach (var e in hist.Where(e => e.Text.Contains("Tonsillectomy") || e.Text.Contains("Hysterectomy") || e.Text.Contains("listed for tonsillectomy") || e.Text.Contains("listed for hysterectomy")))
                    electives.Add(e.Text);
        }
        Print(sim);
        var tests = sim.State.Outpatients.TestCounts;
        Console.WriteLine("        tests: " + string.Join(", ", tests.Select(kv => $"{kv.Key} {kv.Value}")));
        foreach (var t in new[] { "hearing_test", "colposcopy", "chemotherapy" })
            Check.True(tests.GetValueOrDefault(t) >= 1, t + " done");
        Check.True(tests.GetValueOrDefault("gastroscopy") + tests.GetValueOrDefault("colonoscopy") >= 1, "a scope done");
        var gynaeRefs = sim.State.Outpatients.Appointments.Where(a => a.ClinicId == "gynae_clinic").ToList();
        Check.True(gynaeRefs.Count > 0 && gynaeRefs.All(a => a.Gender == "Female"), "gynaecology patients are women");
        Check.True(electives.Any(t => t.Contains("listed for")), "ENT or gynae clinic lists a patient for surgery");
        Check.True(electives.Any(t => t.Contains("Tonsillectomy") || t.Contains("Hysterectomy")), "ENT or gynae elective operation done");
        foreach (var p in sim.State.Patients.Where(p => p.State is >= PatientState.OpArriving and <= PatientState.OpSleepStudy))
            Check.True(sim.State.TimeSeconds - p.StateSince < 12 * 3600, $"{p.Name} stuck in {p.State}");
    }

    [Test]
    public static void Specialities2_SaveLoadContinues()
    {
        var sim = Full(75);
        sim.RunMinutes(1440 + 3 * 60);
        { sim.Arrivals.SpawnWalkIn("upper_gi_bleed"); sim.RunMinutes(5); }
        sim.RunMinutes(60);
        string json = SaveManager.Serialize(sim.State);
        var loaded = Simulation.FromState(TestRunner.LoadDb(), SaveManager.Deserialize(json));
        loaded.RunMinutes(1440);
        sim.RunMinutes(1440);
        Check.Equal(sim.State.Stats.EmergencyEndoscopies, loaded.State.Stats.EmergencyEndoscopies, "same endoscopies after reload");
        Check.Equal(sim.State.Stats.OpTests, loaded.State.Stats.OpTests, "same tests after reload");
    }
}
