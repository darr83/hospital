using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Dev;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Save;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Tests;

/// <summary>Phase 10 part 3: Maternity (labour, postnatal cots, NICU), Paediatrics and Mental Health.</summary>
public static class SpecialityTests3
{
    private static readonly string[] Depts = { "maternity", "paediatrics", "mental_health" };

    internal static Simulation Full(ulong seed)
    {
        var sim = SpecialityTests2.Full(seed);
        foreach (var line in DemoHospital.BuildSpecialities3(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffSpecialities3(sim);
        return sim;
    }

    private static List<List<HistoryEntry>> Histories(Simulation sim) =>
        sim.State.PatientRecords.Select(r => r.History).Concat(sim.State.Patients.Select(p => p.History)).ToList();

    private static string RoomFn(Simulation sim, int furnitureId) =>
        sim.FurnitureById(furnitureId) is { } f && sim.RoomById(f.RoomId) is { } r ? sim.Db.Rooms[r.DefId].Id : "";

    private static void Print(Simulation sim)
    {
        foreach (var line in sim.Maternity.Summary()) Console.WriteLine("        " + line);
    }

    [Test]
    public static void Specialities3_RoomsOperateWithStaff()
    {
        var sim = Full(81);
        sim.RunMinutes(150);
        foreach (var room in sim.State.Rooms.Where(r => Depts.Contains(sim.Db.Rooms[r.DefId].DepartmentId)))
            Check.Equal(RoomStatus.Operational, room.Status, sim.Db.Rooms[room.DefId].Name + ": " +
                string.Join("; ", sim.Operational.Evaluate(room).Items.Where(i => !i.Ok).Select(i => i.Text)));
        foreach (var d in Depts)
            Check.True(sim.Departments.IsOperational(d), d + " open: " + string.Join("; ", sim.Departments.Evaluate(d).Items.Where(i => !i.Ok).Select(i => i.Text)));
        foreach (var c in sim.Db.Clinics.Values) Check.True(sim.Outpatients.ClinicOpen(c.Id), c.Name + " open");
        Check.True(sim.Assignment.Shortages().Count == 0, "all posts covered: " + string.Join("; ", sim.Assignment.Shortages()));
        // Every bed on the postnatal ward has a cot right beside it.
        var ward = sim.State.Rooms.First(r => r.DefId == "mat_postnatal");
        var items = sim.FurnitureIn(ward.Id);
        int beds = items.Count(f => f.DefId == "ward_bed"), cots = items.Count(f => f.DefId == "baby_cot");
        Check.True(beds >= 4 && cots >= beds - 1, $"postnatal ward: {beds} beds, {cots} cots");
    }

    [Test]
    public static void Maternity_BirthAndBabyInCotBesideMum()
    {
        var sim = Full(82);
        sim.Db.Maternity.NotInLabourChance = 0;
        sim.Db.Maternity.CaesareanChance = 0;
        sim.Db.Maternity.UnwellBabyChance = 0;
        sim.RunMinutes(150);
        var mums = new List<Patient>();
        for (int i = 0; i < 3; i++) { mums.Add(sim.Maternity.SpawnLabour()); sim.RunMinutes(10); }
        Check.True(mums.All(m => m.Gender == "Female" && m.Age >= 18 && m.Age <= 44), "women of childbearing age");
        bool sawCot = false;
        for (int t = 0; t < 30 * 60 && !(sawCot && sim.State.Stats.Births >= 2); t += 10)
        {
            sim.RunMinutes(10);
            foreach (var b in sim.State.Patients.Where(p => p.MotherId != 0 && p.State == PatientState.BabyWithMum && p.TreatmentFurnitureId != 0))
            {
                var mum = sim.PatientById(b.MotherId);
                var cot = sim.FurnitureById(b.TreatmentFurnitureId)!;
                var bed = mum == null ? null : sim.FurnitureById(mum.TreatmentFurnitureId);
                Check.True(sim.Db.Furniture[cot.DefId].Tags.Contains("baby_cot"), "baby is in a cot");
                Check.True(bed != null && bed.RoomId == cot.RoomId && RoomFn(sim, bed.Id) == "mat_postnatal", "cot is on mum's postnatal ward");
                Check.True(Math.Abs(bed!.X - cot.X) + Math.Abs(bed.Y - cot.Y) <= 3, $"cot beside mum's bed ({bed.X},{bed.Y}) vs ({cot.X},{cot.Y})");
                sawCot = true;
            }
        }
        // The other mums may still be in labour when the first baby reaches its cot.
        for (int t = 0; t < 30 * 60 && sim.State.Stats.Births < 2; t += 10) sim.RunMinutes(10);
        Print(sim);
        Check.True(sim.State.Stats.Births >= 2, "births: " + sim.State.Stats.Births);
        Check.True(sawCot, "a baby slept in a cot beside mum");
        var all = Histories(sim);
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("Postnatal Ward"))), "mum admitted to the postnatal ward");
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("gas and air"))), "midwife care in labour");
        // Two days later mum and baby have gone home together.
        sim.RunMinutes(3 * 1440);
        Print(sim);
        Check.True(sim.State.PatientRecords.Any(r => r.History.Any(e => e.Text.Contains("Went home with mum"))), "baby went home with mum");
        foreach (var p in sim.State.Patients.Where(p => p.State is >= PatientState.MatArriving and <= PatientState.BabyToMum))
            Check.True(sim.State.TimeSeconds - p.StateSince < 30 * 3600 || p.State == PatientState.BabyWithMum, $"{p.Name} stuck in {p.State}");
    }

    [Test]
    public static void Maternity_UnwellBabyCarriedToNicuIncubator()
    {
        var sim = Full(83);
        sim.Db.Maternity.NotInLabourChance = 0;
        sim.Db.Maternity.CaesareanChance = 0;
        sim.Db.Maternity.UnwellBabyChance = 1;
        sim.Db.Maternity.BirthsPerDay = 0;
        sim.RunMinutes(150);
        for (int i = 0; i < 2; i++) { sim.Maternity.SpawnLabour(); sim.RunMinutes(10); }
        bool inIncubator = false;
        for (int t = 0; t < 30 * 60 && !inIncubator; t += 10)
        {
            sim.RunMinutes(10);
            inIncubator = sim.State.Patients.Any(p => p.State == PatientState.BabyInNicu && RoomFn(sim, p.TreatmentFurnitureId) == "mat_nicu");
        }
        Print(sim);
        Check.True(inIncubator, "a baby is in an incubator on the NICU");
        var all = Histories(sim);
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("Carried to the neonatal unit"))), "carried by a neonatal nurse");
        sim.RunMinutes(4 * 1440);
        Print(sim);
        Check.True(sim.State.Stats.NicuDischarges >= 1, "a baby left the NICU well: " + sim.State.Stats.NicuDischarges);
        Check.Equal(0, sim.State.Stats.NicuTransfers, "no NICU transfers");
    }

    [Test]
    public static void Maternity_CaesareanInTheatre()
    {
        var sim = Full(84);
        sim.Db.Maternity.NotInLabourChance = 0;
        sim.Db.Maternity.CaesareanChance = 1;
        sim.Db.Maternity.BirthsPerDay = 0;
        sim.RunMinutes(150);
        for (int i = 0; i < 2; i++) { sim.Maternity.SpawnLabour(); sim.RunMinutes(10); }
        sim.RunMinutes(1440);
        Print(sim);
        Check.True(sim.State.Stats.Caesareans >= 1, "caesareans: " + sim.State.Stats.Caesareans);
        var all = Histories(sim);
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("aesarean") && (e.Text.Contains("went well") || e.Text.Contains("complication")))), "operation logged");
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("Born by caesarean"))), "baby born in theatre");
    }

    [Test]
    public static void Paediatrics_ChildrenGoToTheChildrensWard()
    {
        var sim = Full(85);
        sim.RunMinutes(150);
        var kids = new List<Patient>();
        for (int i = 0; i < 3; i++) { kids.Add(sim.Arrivals.SpawnWalkIn("febrile_convulsion")); sim.RunMinutes(5); }
        Check.True(kids.All(k => k.Age < 18), "children");
        bool seen = false;
        for (int t = 0; t < 2 * 1440; t += 15)
        {
            sim.RunMinutes(15);
            foreach (var p in sim.State.Patients.Where(p => p.State == PatientState.OnWard && p.CareLevel == "ward"))
            {
                string room = RoomFn(sim, p.TreatmentFurnitureId);
                if (p.Age < 18) { Check.Equal("paed_ward", room, p.Name + " (child) ward"); seen = true; }
                else Check.True(room != "paed_ward", $"{p.Name} (adult, {p.Age}) not on the children's ward");
            }
        }
        Check.True(seen, "a child was admitted to the Children's Ward");
        Check.True(sim.State.Stats.ChildAttendances > 0, "other children came to A&E: " + sim.State.Stats.ChildAttendances);
        var referrals = sim.State.Outpatients.Appointments.Where(a => a.ClinicId == "paediatric_clinic").ToList();
        Check.True(referrals.Count > 0 && referrals.All(a => a.Age >= 1 && a.Age <= 17), "children's clinic sees children");
    }

    [Test]
    public static void MentalHealth_WardWithPsychologist()
    {
        var sim = Full(86);
        sim.RunMinutes(150);
        for (int i = 0; i < 3; i++) { sim.Arrivals.SpawnWalkIn("acute_psychosis", "moderate"); sim.RunMinutes(5); }
        sim.RunMinutes(3 * 1440);
        var all = Histories(sim);
        Check.True(all.Any(h => h.Any(e => e.Text.Contains("Mental Health Ward"))), "admitted to the mental health ward");
        Check.True(sim.State.Stats.TherapySessions >= 1, "therapy sessions: " + sim.State.Stats.TherapySessions);
        foreach (var p in sim.State.Patients.Where(p => p.State == PatientState.OnWard && sim.Db.Illnesses[p.DiagnosisIllnessId].Ward?.Department == "mental_health"))
            Check.Equal("mh_ward", RoomFn(sim, p.TreatmentFurnitureId), p.Name + " on the mental health ward");
    }

    [Test]
    public static void Specialities3_SaveLoadContinues()
    {
        var sim = Full(87);
        sim.Db.Maternity.UnwellBabyChance = 0.5;
        sim.RunMinutes(150);
        for (int i = 0; i < 3; i++) { sim.Maternity.SpawnLabour(); sim.RunMinutes(10); }
        sim.RunMinutes(8 * 60);
        string json = SaveManager.Serialize(sim.State);
        var db = TestRunner.LoadDb();
        db.Maternity.UnwellBabyChance = 0.5;
        var loaded = Simulation.FromState(db, SaveManager.Deserialize(json));
        loaded.RunMinutes(1440);
        sim.RunMinutes(1440);
        Check.Equal(sim.State.Stats.Births, loaded.State.Stats.Births, "same births after reload");
        Check.Equal(sim.State.Stats.NicuAdmissions, loaded.State.Stats.NicuAdmissions, "same NICU admissions after reload");
        Check.Equal(sim.State.Patients.Count, loaded.State.Patients.Count, "same patients after reload");
    }
}
