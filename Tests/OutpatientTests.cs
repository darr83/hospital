using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Dev;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Outpatients;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Save;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Tests;

/// <summary>Phase 9: outpatients.</summary>
public static class OutpatientTests
{
    private static Simulation Full(ulong seed, bool surgery = false)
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
        if (surgery)
        {
            foreach (var line in DemoHospital.BuildSurgery(sim)) Check.True(!line.Contains("FAILED"), line);
            DemoHospital.StaffSurgery(sim);
            foreach (var line in DemoHospital.BuildDaySurgery(sim)) Check.True(!line.Contains("FAILED"), line);
            DemoHospital.StaffDaySurgery(sim);
        }
        foreach (var line in DemoHospital.BuildOutpatients(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffOutpatients(sim);
        return sim;
    }

    private static void Print(Simulation sim)
    {
        foreach (var line in sim.Outpatients.Summary()) Console.WriteLine("        " + line);
    }

    [Test]
    public static void Outpatients_ClinicsOpenWithStaff()
    {
        var sim = Full(51);
        sim.RunMinutes(9 * 60);
        foreach (var room in sim.State.Rooms.Where(r => sim.Db.Rooms[r.DefId].DepartmentId == "outpatients"))
            Check.Equal(RoomStatus.Operational, room.Status, sim.Db.Rooms[room.DefId].Name + ": " +
                string.Join("; ", sim.Operational.Evaluate(room).Items.Where(i => !i.Ok).Select(i => i.Text)));
        Check.True(sim.Outpatients.Open, "outpatients open: " + string.Join("; ", sim.Departments.Evaluate("outpatients").Items.Where(i => !i.Ok).Select(i => i.Text)));
        foreach (var c in sim.Db.Clinics.Values.Where(c => sim.State.Rooms.Any(r => r.DefId == c.RoomId)))
        {
            Check.True(sim.Outpatients.ClinicOpen(c.Id), c.Name + " open");
            Check.True(sim.Outpatients.CapacitySlots(c) >= 12, c.Name + " capacity " + sim.Outpatients.CapacitySlots(c));
        }
        Check.True(sim.Assignment.Shortages().Count == 0, "all posts covered: " + string.Join("; ", sim.Assignment.Shortages()));
    }

    [Test]
    public static void GpReferrals_BookedSeenAndNeverDoubleBooked()
    {
        var sim = Full(52);
        sim.RunMinutes(5 * 1440);
        Print(sim);
        var st = sim.State.Stats;
        Check.True(st.OpReferrals >= 20, "GP referrals arrive");
        Check.True(st.OpBooked >= 15, "referrals booked");
        Check.True(st.OpAttended >= 10, "patients seen in clinic");
        Check.True(st.OpNewSeen > 0 && st.OpDischarged > 0, "new patients seen and discharged");
        double income = sim.State.Finance.History.Sum(d => d.Income.GetValueOrDefault(FinanceCategory.OutpatientActivity));
        Check.True(income > 0, "outpatient activity paid");
        var live = sim.State.Outpatients.Appointments.Where(a => a.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.Rescheduled)).ToList();
        foreach (var g in live.GroupBy(a => (a.RoomId, a.Day)))
        {
            var list = g.OrderBy(a => a.Start).ToList();
            for (int i = 1; i < list.Count; i++)
                Check.True(list[i].Start >= list[i - 1].Start + list[i - 1].Minutes, $"room {g.Key.RoomId} day {g.Key.Day} double-booked at {list[i].Start}");
        }
        foreach (var g in live.GroupBy(a => (a.DoctorId, a.Day)))
        {
            var list = g.OrderBy(a => a.Start).ToList();
            for (int i = 1; i < list.Count; i++)
                Check.True(list[i].Start >= list[i - 1].Start + list[i - 1].Minutes, $"doctor double-booked day {g.Key.Day}");
        }
        foreach (var a in live)
        {
            bool inSession = sim.Db.Outpatients.Sessions.Any(s => a.Start >= s[0] * 60 + s[1] && a.Start + a.Minutes <= s[2] * 60 + s[3]);
            Check.True(inSession, $"appointment at {a.Start} inside clinic hours");
        }
        var records = sim.State.PatientRecords;
        Check.True(records.Any(r => r.History.Any(h => h.Text.StartsWith("Checked in at Outpatients Reception"))), "check-in logged");
        foreach (var p in sim.State.Patients.Where(p => OutpatientSystem.IsOutpatientState(p.State)))
            Check.True(sim.State.TimeSeconds - p.StateSince < 4 * 3600, $"{p.Name} stuck in {p.State}");
    }

    [Test]
    public static void AE_NurseBooksFractureClinic()
    {
        var sim = Full(53);
        sim.RunMinutes(8 * 60);
        for (int i = 0; i < 4; i++) { sim.Arrivals.SpawnWalkIn(i % 2 == 0 ? "fractured_wrist" : "fractured_ankle"); sim.RunMinutes(5); }
        sim.RunMinutes(3 * 1440);
        Print(sim);
        Check.True(sim.State.Stats.OpAeBookings >= 2, "A&E nurse booked clinic follow-ups");
        var all = sim.State.PatientRecords.Select(r => r.History).Concat(sim.State.Patients.Select(p => p.History)).ToList();
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("booked a Fracture Clinic appointment"))), "booking logged");
        Check.True(sim.State.Outpatients.Appointments.Any(a => a.Source == ReferralSource.AE && a.ClinicId == "fracture_clinic"), "on the fracture clinic calendar");
    }

    [Test]
    public static void SurgicalClinic_ListsForSurgery()
    {
        var sim = Full(54, surgery: true);
        sim.RunMinutes(5 * 1440 + 16 * 60);
        Print(sim);
        Check.True(sim.State.Stats.OpListedForSurgery >= 2, "surgeons listed clinic patients for an operation");
        Check.True(sim.State.Stats.ElectiveOperations >= 1, "planned operations still happen");
    }

    [Test]
    public static void SickDoctor_ClinicRescheduled()
    {
        var sim = Full(55);
        sim.RunMinutes(2 * 1440);
        while (!(sim.Clock.Day == 4 && sim.Clock.Hour == 2)) sim.RunMinutes(10); // before the morning planning
        var room = sim.State.Rooms.First(r => r.DefId == "clinic_cardiac");
        var doctor = sim.State.Staff.First(s => s.RoomId == room.Id && s.RoleId == "doctor");
        int booked = sim.State.Outpatients.Appointments.Count(a => a.RoomId == room.Id && a.Day == 4 && a.Status == AppointmentStatus.Scheduled);
        doctor.SickUntil = sim.State.TimeSeconds + 30 * 3600;
        doctor.Duty = StaffDuty.Sick;
        sim.RunMinutes(5 * 60);
        Check.True(booked > 0, "cardiac clinic had a list for day 4");
        Check.Equal(0, sim.State.Outpatients.Appointments.Count(a => a.RoomId == room.Id && a.Day == 4 && a.Status == AppointmentStatus.Scheduled),
            "day 4 cardiac list moved");
        var moved = sim.State.Outpatients.Appointments.Where(a => a.RoomId == room.Id && a.Day == 4).Select(a => a.Status + ":" + a.Outcome).ToList();
        Check.True(sim.State.Stats.OpCancelledByHospital >= booked, $"counted as hospital cancellations {sim.State.Stats.OpCancelledByHospital}/{booked}: " + string.Join(", ", moved));
    }

    [Test]
    public static void Outpatients_SaveLoadContinues()
    {
        var sim = Full(56);
        sim.RunMinutes(2 * 1440 + 10 * 60);
        string json = SaveManager.Serialize(sim.State);
        var loaded = Simulation.FromState(TestRunner.LoadDb(), SaveManager.Deserialize(json));
        Check.Equal(sim.State.Outpatients.Appointments.Count, loaded.State.Outpatients.Appointments.Count, "calendar kept");
        sim.RunMinutes(1440);
        loaded.RunMinutes(1440);
        Check.Equal(sim.State.Stats.OpAttended, loaded.State.Stats.OpAttended, "same clinic visits after reload");
    }
}
