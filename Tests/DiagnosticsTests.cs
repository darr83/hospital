using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Dev;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Tests;

/// <summary>Phase 6: Radiology imaging and the Pharmacy.</summary>
public static class DiagnosticsTests
{
    private static Simulation Full(ulong seed)
    {
        var sim = Simulation.NewGame(TestRunner.LoadDb(), seed);
        foreach (var line in DemoHospital.Build(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.Staff(sim);
        foreach (var line in DemoHospital.BuildShared(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffShared(sim);
        foreach (var line in DemoHospital.BuildDiagnostics(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffDiagnostics(sim);
        return sim;
    }

    [Test]
    public static void Radiology_RoomsOperateAndNewIllnessesUnlock()
    {
        var sim = Full(21);
        sim.RunMinutes(120);
        foreach (var room in sim.State.Rooms.Where(r => sim.Db.Rooms[r.DefId].DepartmentId is "radiology" or "pharmacy"))
            Check.Equal(RoomStatus.Operational, room.Status, sim.Db.Rooms[room.DefId].Name + ": " +
                string.Join("; ", sim.Operational.Evaluate(room).Items.Where(i => !i.Ok).Select(i => i.Text)));
        Check.True(sim.Departments.IsOperational("radiology"), "radiology operational");
        Check.True(sim.Departments.IsOperational("pharmacy"), "pharmacy operational");
        var radiologist = sim.State.Staff.First(s => s.SpecialityId == "radiology");
        Check.True(sim.RoomById(radiologist.RoomId)?.DefId == "rad_reporting", "radiologist in the reporting room");
        Check.True(sim.Clinical.UnlockedIllnesses().Any(i => i.Id == "stroke"), "stroke can now be diagnosed");
        Check.True(sim.Assignment.Shortages().Count == 0, "all posts covered: " + string.Join("; ", sim.Assignment.Shortages()));
    }

    [Test]
    public static void Imaging_PatientGoesForScanAndComesBack()
    {
        var sim = Full(22);
        sim.RunMinutes(3 * 1440);
        var st = sim.State.Stats;
        var records = sim.State.PatientRecords;
        int fractures = records.Count(r => r.Illness.Contains("ractured"));
        Console.WriteLine($"        arrivals {st.Arrivals}, treated {st.Treated}, scans {st.Scans} ({st.ScansUnreported} read by A&E), transferred {st.TransferredOut}, " +
                          $"diagnoses {st.DiagnosesCorrect}/{st.DiagnosesMade}, fractures seen {fractures}, prescriptions {st.Prescriptions}, shortages {st.MedicineShortages}, " +
                          $"avg wait {st.AverageWaitMinutes:F0}, deaths {st.Deaths}");
        Check.True(st.Scans > 10, "scans done");
        Check.True(records.Any(r => r.History.Any(h => h.Text.Contains("images sent to the radiologist"))), "a radiologist reported a scan");
        Check.True(records.Any(r => r.History.Any(h => h.Text.StartsWith("X-ray: "))), "X-ray results recorded");
        Check.True(st.DiagnosesCorrect >= st.DiagnosesMade * 0.75, "diagnoses mostly right");
        Check.True(st.Treated > st.Arrivals * 0.7, "patients get through");
        foreach (var p in sim.State.Patients)
            Check.True(sim.State.TimeSeconds - p.StateSince < 12 * 3600, $"{p.Name} stuck in {p.State}");
        // Nobody is left lying on a scanner.
        foreach (var f in sim.State.Furniture.Where(f => sim.Db.Furniture[f.DefId].Category == "Imaging" && f.OccupantId != 0))
            Check.True(sim.PatientById(f.OccupantId)?.State is PatientState.ToImaging or PatientState.Imaging, "scanner held by a patient having a scan");
    }

    [Test]
    public static void Pharmacy_StocksWardAndDispensesPrescriptions()
    {
        var sim = Full(23);
        sim.RunMinutes(2 * 1440);
        var ward = sim.Pharmacy.WardStock("ae");
        Console.WriteLine("        A&E ward stock: " + string.Join(", ", ward.Select(kv => $"{kv.Key} {kv.Value}")));
        Check.True(ward.Values.Sum() > 0, "porters delivered medicines to A&E");
        Check.True(sim.State.Stats.Prescriptions > 0, "patients collected prescriptions");
        var days = sim.State.Finance.History;
        Check.True(days.Sum(d => d.Expenses.GetValueOrDefault(FinanceCategory.Medicines)) > 0, "medicines bought wholesale");
        Check.True(sim.State.PatientRecords.Any(r => r.History.Any(h => h.Text.Contains("from") && h.Text.Contains("at the pharmacy"))), "collection logged");
        Check.True(sim.State.Patients.All(p => p.PrescriptionStage == 0 || p.State == PatientState.Leaving), "only leaving patients collect");
    }

    [Test]
    public static void Pharmacy_TreatmentsCheaperThanCupboard()
    {
        var sim = Full(24);
        var treatment = sim.Db.Treatments["acs_protocol"];
        double before = sim.Finance.Balance;
        sim.Pharmacy.ChargeTreatment(treatment, "ae", null);
        double cupboard = before - sim.Finance.Balance;
        sim.RunMinutes(60);
        var ward = sim.Pharmacy.WardStock("ae");
        foreach (var m in treatment.Medicines) ward[m] = 5;
        before = sim.Finance.Balance;
        sim.Pharmacy.ChargeTreatment(treatment, "ae", null);
        double stocked = before - sim.Finance.Balance;
        Check.True(sim.Pharmacy.Active, "pharmacy open");
        Check.True(stocked < cupboard, $"ward stock is cheaper: {stocked} < {cupboard}");
        Check.Equal(4, ward["aspirin"], "one dose used");
    }
}
