using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Dev;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Tests;

/// <summary>Phase 7: inpatient wards.</summary>
public static class InpatientTests
{
    private static Simulation Full(ulong seed, bool sideRoomsOnly = false)
    {
        var sim = Simulation.NewGame(TestRunner.LoadDb(), seed);
        foreach (var line in DemoHospital.Build(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.Staff(sim);
        foreach (var line in DemoHospital.BuildShared(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffShared(sim);
        foreach (var line in DemoHospital.BuildDiagnostics(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffDiagnostics(sim);
        foreach (var line in DemoHospital.BuildInpatient(sim, sideRoomsOnly: sideRoomsOnly)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffInpatient(sim);
        return sim;
    }

    private static void Print(Simulation sim)
    {
        var st = sim.State.Stats;
        Console.WriteLine($"        arrivals {st.Arrivals}, treated {st.Treated}, admissions {st.Admissions}, discharged {st.InpatientDischarges}, " +
                          $"avg stay {sim.Inpatient.AverageStayDays:0.0} d, doses {st.DosesGiven} (missed {st.DosesMissed}), rounds {st.WardRounds}, " +
                          $"rediagnosed {st.WardRediagnoses}, bed waits >4h {st.BedWaitBreaches}, no-bed transfers {st.TransfersNoBed}, " +
                          $"longest bed wait {st.LongestBedWaitMinutes:0} min, transferred {st.TransferredOut}, deaths {st.Deaths} (ward {st.WardDeaths})");
    }

    [Test]
    public static void Wards_OperateWithStaff()
    {
        var sim = Full(31);
        sim.RunMinutes(180); // the 9 x 12 ward takes longer to build than the old 9 x 6 one
        foreach (var room in sim.State.Rooms.Where(r => sim.Db.Rooms[r.DefId].DepartmentId == "inpatient"))
            Check.Equal(RoomStatus.Operational, room.Status, sim.Db.Rooms[room.DefId].Name + ": " +
                string.Join("; ", sim.Operational.Evaluate(room).Items.Where(i => !i.Ok).Select(i => i.Text)));
        Check.True(sim.Inpatient.CanAdmit, "wards open: " + string.Join("; ", sim.Departments.Evaluate("inpatient").Items.Where(i => !i.Ok).Select(i => i.Text)));
        Check.True(sim.Inpatient.Beds().Count >= 8, "beds counted: " + sim.Inpatient.Beds().Count);
        Check.True(sim.Assignment.Shortages().Count == 0, "all posts covered: " + string.Join("; ", sim.Assignment.Shortages()));
    }

    [Test]
    public static void Inpatients_AdmittedCaredForAndDischarged()
    {
        var sim = Full(32);
        sim.RunMinutes(5 * 1440 + 6 * 60); // ends after the sixth morning's ward round
        Print(sim);
        var st = sim.State.Stats;
        Check.True(st.Admissions >= 5, "patients admitted");
        Check.True(st.InpatientDischarges >= 6, "inpatients discharged");
        Check.True(st.DosesGiven > st.Admissions, "drug rounds given");
        Check.True(st.WardRounds > 0, "ward rounds done");
        var records = sim.State.PatientRecords;
        Check.True(records.Any(r => r.History.Any(h => h.Text.StartsWith("Admitted to the"))), "admission logged");
        Check.True(records.Any(r => r.History.Any(h => h.Text.StartsWith("Wheeled up to the ward"))), "porter took a patient up");
        Check.True(records.Any(r => r.History.Any(h => h.Text.Contains("days on the ward"))), "discharge logged");
        double income = sim.State.Finance.History.Sum(d => d.Income.GetValueOrDefault(FinanceCategory.InpatientActivity));
        Check.True(income > 0, "inpatient activity paid");
        // Nobody admitted is sent away just for needing a bed when there are beds.
        Check.True(!records.Any(r => r.History.Any(h => h.Text.Contains("no inpatient beds yet"))), "no transfers for lack of wards");
        foreach (var p in sim.State.Patients.Where(p => p.State is not (PatientState.OnWard or PatientState.AwaitingBed)))
            Check.True(sim.State.TimeSeconds - p.StateSince < 12 * 3600, $"{p.Name} stuck in {p.State}");
        // Every ward bed is held by somebody actually using it.
        foreach (var b in sim.Inpatient.Beds().Where(b => b.Bed.OccupantId != 0))
        {
            var p = sim.PatientById(b.Bed.OccupantId);
            Check.True(p != null && (p.WardBedId == b.Bed.Id || p.TreatmentFurnitureId == b.Bed.Id), "bed occupant consistent");
        }
    }

    [Test]
    public static void Inpatients_OnlyLeaveWhenDischarged()
    {
        var sim = Full(35);
        var seen = new HashSet<int>();
        for (int m = 0; m < 3 * 1440; m++)
        {
            sim.RunMinutes(1);
            foreach (var p in sim.State.Patients.Where(p => p.AdmittedAt > 0 && p.State == PatientState.Leaving && seen.Add(p.Id)))
            {
                bool ok = p.History.Any(h => h.Text.Contains("days on the ward"));
                if (!ok) Console.WriteLine("          " + string.Join(" | ", p.History.TakeLast(6).Select(h => h.Text)));
                Check.True(ok, $"{p.Name} left the ward without being discharged (recovery {p.RecoveryProgress:0}%)");
            }
        }
    }

    [Test]
    public static void Inpatients_FullWardsBackUpIntoAE()
    {
        var sim = Full(33, sideRoomsOnly: true);
        // Only the general ward and two side rooms: fill every bed so new admissions must wait in A&E.
        sim.RunMinutes(3 * 1440);
        Print(sim);
        var st = sim.State.Stats;
        Check.True(st.LongestBedWaitMinutes > 30, "patients waited in A&E for a bed");
        Check.True(sim.State.PatientRecords.Concat(sim.State.Patients.Select(p => new PatientRecord { History = p.History }))
            .Any(r => r.History.Any(h => h.Text.StartsWith("Bed found"))), "beds allocated as they free up");
    }

    [Test]
    public static void SaveLoad_KeepsWardPatients()
    {
        var sim = Full(34);
        sim.RunMinutes(2 * 1440);
        int onWard = sim.State.Patients.Count(p => p.State == PatientState.OnWard);
        Check.True(onWard > 0, "patients on the ward");
        string json = BlueprintHospital.Sim.Save.SaveManager.Serialize(sim.State);
        var loaded = BlueprintHospital.Sim.Save.SaveManager.Deserialize(json);
        Check.Equal(onWard, loaded.Patients.Count(p => p.State == PatientState.OnWard), "ward patients kept");
        var b = Simulation.FromState(TestRunner.LoadDb(), loaded);
        b.RunMinutes(600);
        Check.True(b.State.Stats.DosesGiven > sim.State.Stats.DosesGiven, "care carries on after loading");
        Check.True(loaded.Patients.Where(p => p.State == PatientState.OnWard).All(p => p.AdmittedAt > 0 && p.WardDaysNeeded > 0), "stay details kept");
    }
}
