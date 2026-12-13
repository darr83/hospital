using System;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Save;
using BlueprintHospital.Sim.Staff;

namespace BlueprintHospital.Tests;

/// <summary>Phase 12: the save format, persistence of every system, migration and damaged saves.</summary>
public static class SaveTests
{
    private static Simulation Busy(ulong seed)
    {
        var sim = SpecialityTests3.Full(seed);
        sim.RunMinutes(150);
        sim.Contract.Borrow(250000);
        sim.Contract.SetBudget("ae", 123400);
        sim.Hr.SetPolicy("clinical");
        sim.Hr.SetWellbeing(true);
        sim.RunMinutes(2 * 1440 + 425);
        return sim;
    }

    [Test]
    public static void Persistence_EverySystemSurvivesSaveAndLoad()
    {
        var a = Busy(301);
        var s = a.State;
        byte[] data = SaveManager.ToBytes(s);
        string json = SaveManager.Serialize(s);
        Console.WriteLine($"        save size {json.Length / 1024} KB as JSON, {data.Length / 1024} KB compressed");
        Check.True(data.Length * 4 < json.Length, "saves are compressed");

        var b = Simulation.FromState(TestRunner.LoadDb(), SaveManager.Load(data, TestRunner.LoadDb()));
        var t = b.State;
        // Every system the brief lists, checked by name so a failure says what was lost.
        Check.Equal(s.HospitalName, t.HospitalName, "hospital name");
        Check.Equal(s.TimeSeconds, t.TimeSeconds, "simulation time");
        Check.Equal(s.Rooms.Count, t.Rooms.Count, "rooms");
        Check.Equal(s.Doors.Count, t.Doors.Count, "doors");
        Check.Equal(s.Foundations.Count, t.Foundations.Count, "foundations");
        Check.Equal(s.Furniture.Count, t.Furniture.Count, "furniture and equipment");
        Check.Equal(string.Join(",", s.UnlockedDepartments), string.Join(",", t.UnlockedDepartments), "unlocked departments");
        Check.Equal(s.Staff.Count, t.Staff.Count, "staff");
        Check.True(s.Staff.Zip(t.Staff).All(p => p.First.Morale == p.Second.Morale && p.First.Shift == p.Second.Shift && p.First.RoomId == p.Second.RoomId), "staff posts, shifts and morale");
        Check.Equal(s.Patients.Count, t.Patients.Count, "patients on site");
        Check.True(s.Patients.Zip(t.Patients).All(p => p.First.State == p.Second.State && p.First.DiagnosisIllnessId == p.Second.DiagnosisIllnessId
            && p.First.KnownSymptoms.Count == p.Second.KnownSymptoms.Count), "patients' care, diagnoses and findings");
        Check.True(s.Patients.Any(p => p.DiagnosisIllnessId != ""), "some patients diagnosed");
        Check.Equal(s.PatientRecords.Count, t.PatientRecords.Count, "patient records");
        Check.Equal(s.Outpatients.Appointments.Count, t.Outpatients.Appointments.Count, "outpatient appointments and clinic calendars");
        Check.Equal(s.Outpatients.Referrals.Count, t.Outpatients.Referrals.Count, "GP referral queue");
        Check.Equal(s.Surgery.WaitingList.Count, t.Surgery.WaitingList.Count, "surgical waiting list");
        Check.Equal(s.Finance.Balance, t.Finance.Balance, "balance");
        Check.Equal(s.Finance.History.Count, t.Finance.History.Count, "accounts history");
        Check.Equal(s.Contract.Loans.Count, t.Contract.Loans.Count, "loans");
        Check.Equal(123400.0, t.Contract.Budgets["ae"], "budgets");
        Check.Equal(s.Reputation, t.Reputation, "reputation");
        Check.Equal("clinical", t.Hr.AgencyPolicy, "HR policy");
        Check.Equal(s.Stats.Treated, t.Stats.Treated, "statistics");
        Check.Equal(json, SaveManager.Serialize(t), "the loaded state is identical");

        a.RunMinutes(360);
        b.RunMinutes(360);
        Check.Equal(SaveManager.Serialize(a.State), SaveManager.Serialize(b.State), "and plays out identically for six hours");
    }

    [Test]
    public static void Format_OldPlainSavesMigrate()
    {
        var sim = Simulation.NewGame(TestRunner.LoadDb(), 302);
        DemoHospital_Build(sim);
        sim.RunMinutes(5 * 1440);
        var node = JsonNode.Parse(SaveManager.Serialize(sim.State))!.AsObject();
        // What a format 3 save from before phase 11 looks like.
        node["SaveVersion"] = 3;
        node.Remove("Contract");
        node.Remove("Hr");
        foreach (var st in node["Staff"]!.AsArray()) st!.AsObject().Remove("HiredDay");
        byte[] plain = Encoding.UTF8.GetBytes(node.ToJsonString());
        var state = SaveManager.Load(plain, TestRunner.LoadDb());
        int day = (int)(state.TimeSeconds / 86400) + 1;
        Check.Equal(day, state.Contract.MonthFirstDay, "first contract month starts on the day of loading");
        Check.True(state.Staff.All(x => x.HiredDay == day), "staff start dates filled in");
        var loaded = Simulation.FromState(TestRunner.LoadDb(), state);
        loaded.RunMinutes(1440);
        Check.Equal(0, loaded.State.Contract.Reports.Count, "no instant month-end after loading");
        Check.Equal(SaveManager.CurrentVersion, SaveManager.FromBytes(SaveManager.ToBytes(loaded.State)).SaveVersion, "saved again in the new format");
    }

    private static void DemoHospital_Build(Simulation sim)
    {
        foreach (var line in BlueprintHospital.Sim.Dev.DemoHospital.Build(sim)) Check.True(!line.Contains("FAILED"), line);
        BlueprintHospital.Sim.Dev.DemoHospital.Staff(sim);
    }

    [Test]
    public static void Format_DamagedNewerOrMismatchedSavesAreRefused()
    {
        var sim = Simulation.NewGame(TestRunner.LoadDb(), 303);
        DemoHospital_Build(sim);
        byte[] good = SaveManager.ToBytes(sim.State);

        string Why(Func<object> load)
        {
            try { load(); return ""; }
            catch (SaveException e) { return e.Message; }
        }
        Check.True(Why(() => SaveManager.Load(good[..(good.Length / 2)], TestRunner.LoadDb())).Contains("damaged"), "a cut-off file");
        Check.True(Why(() => SaveManager.Load(Encoding.UTF8.GetBytes("not a save"), TestRunner.LoadDb())).Contains("damaged"), "rubbish");

        var newer = JsonNode.Parse(SaveManager.Serialize(sim.State))!.AsObject();
        newer["SaveVersion"] = SaveManager.CurrentVersion + 1;
        Check.True(Why(() => SaveManager.Load(Encoding.UTF8.GetBytes(newer.ToJsonString()), TestRunner.LoadDb())).Contains("newer version"), "a save from a newer build");

        sim.State.Rooms[0].DefId = "helipad";
        sim.State.Staff[0].RoleId = "astronaut";
        string msg = Why(() => SaveManager.Load(SaveManager.ToBytes(sim.State), TestRunner.LoadDb()));
        Check.True(msg.Contains("rooms: helipad") && msg.Contains("staff roles: astronaut"), "missing game data is named: " + msg);
    }

    [Test]
    public static void Format_SummaryForTheLoadMenu()
    {
        var sim = Simulation.NewGame(TestRunner.LoadDb(), 304, "St Summary's");
        DemoHospital_Build(sim);
        sim.RunMinutes(300);
        var summary = SaveSummary.FromJson(SaveSummary.From(sim, new DateTime(2026, 12, 12, 9, 30, 0, DateTimeKind.Utc)).ToJson())!;
        Check.Equal("St Summary's", summary.HospitalName, "name");
        Check.Equal(sim.State.TimeSeconds, summary.TimeSeconds, "time");
        Check.Equal(sim.State.Staff.Count, summary.Staff, "staff");
        Check.True(summary.Departments >= 1 && summary.SavedAtUtc.StartsWith("2026-12-12T09:30"), "departments and real time");
        var fallback = SaveSummary.FromSave(SaveManager.Text(SaveManager.ToBytes(sim.State)))!;
        Check.Equal(sim.Finance.Balance, fallback.Balance, "summary read from the save itself");
    }
}
