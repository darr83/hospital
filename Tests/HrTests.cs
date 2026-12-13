using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Dev;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Save;
using BlueprintHospital.Sim.Staff;

namespace BlueprintHospital.Tests;

/// <summary>Phase 11 part 2: agency cover, recruitment campaigns, retention tools, turnover.</summary>
public static class HrTests
{
    private static Simulation AE(ulong seed)
    {
        var sim = Simulation.NewGame(TestRunner.LoadDb(), seed);
        foreach (var line in DemoHospital.Build(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.Staff(sim);
        return sim;
    }

    private static Simulation WithHr(ulong seed)
    {
        var sim = AE(seed);
        foreach (var line in DemoHospital.BuildShared(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.StaffShared(sim);
        sim.RunMinutes(150);
        Check.True(sim.Offices.HrActive, "HR office open");
        return sim;
    }

    private static List<string> Alerts(Simulation sim)
    {
        var list = new List<string>();
        sim.Events.Subscribe<AlertEvent>(a => list.Add(a.Message));
        return list;
    }

    /// <summary>A day-shift receptionist goes off sick for a week.</summary>
    private static StaffMember SendSick(Simulation sim)
    {
        var s = sim.State.Staff.First(x => x.RoleId == "receptionist" && x.Shift == "day" && x.RoomId != 0);
        if (s.OnSite) sim.Shifts.SendHome(s);
        s.Duty = StaffDuty.Sick;
        s.SickUntil = sim.State.TimeSeconds + 7L * 86400;
        return s;
    }

    [Test]
    public static void Agency_FillsAGapForOneShift()
    {
        var sim = AE(201);
        sim.RunMinutes(60);
        var sick = SendSick(sim);
        sim.RunMinutes(61);
        Check.True(!sim.State.Staff.Any(s => s.Agency), "no agency staff while the policy is off");
        Check.True(sim.Hr.CurrentGaps().Any(g => g.RoomId == sick.RoomId), "the sick receptionist's desk is a gap");

        sim.Hr.SetPolicy("all");
        double before = sim.State.Finance.Today.Expenses.GetValueOrDefault(FinanceCategory.Agency);
        sim.RunMinutes(61);
        var agency = sim.State.Staff.Where(s => s.Agency).ToList();
        Check.True(agency.Any(a => a.RoomId == sick.RoomId && a.RoleId == "receptionist"), "an agency receptionist covers the desk");
        Check.True(agency.All(a => a.Shift == "day" && a.EmploymentStatus == "Agency"), "booked for the day shift");
        Check.True(!sim.Hr.CurrentGaps().Any(g => g.RoomId == sick.RoomId), "gap filled");
        Check.True(sim.State.Finance.Today.Expenses.GetValueOrDefault(FinanceCategory.Agency) > before, "agency cost charged");
        Check.True(sim.Assignment.Shortages().Count == 0, "agency cover does not hide or create rota vacancies");
        sim.RunMinutes(20);
        var temp = agency.First(a => a.RoomId == sick.RoomId);
        Check.True(temp.OnSite, "they come in");
        int id = temp.Id;
        // After the day shift ends they leave the books; the night shift is covered by its own team.
        for (int i = 0; i < 14 * 60 && sim.StaffById(id) != null; i++) sim.RunMinutes(1);
        Check.True(sim.StaffById(id) == null, "agency worker gone after the shift");
        // At midnight only permanent staff draw a salary.
        while (sim.State.Finance.History.Count == 0) sim.RunMinutes(60);
        double expected = sim.State.Staff.Where(s => !s.Agency).Sum(s => s.Salary / 365.0);
        Check.True(Math.Abs(sim.State.Finance.History.Last().Expenses[FinanceCategory.Salaries] - expected) < 1, "agency staff are not on the payroll");
        Check.True(sim.State.Hr.AgencyLog.Count >= 1 && sim.State.Stats.AgencyShifts >= 1, "booking logged");
    }

    [Test]
    public static void Agency_StopsAtTheMonthlyCap()
    {
        var sim = AE(202);
        var alerts = Alerts(sim);
        sim.RunMinutes(60);
        SendSick(sim);
        sim.Hr.SetPolicy("clinical");
        sim.RunMinutes(61);
        Check.True(!sim.State.Staff.Any(s => s.Agency), "receptionists are not covered by a doctors-and-nurses policy");
        sim.Hr.SetPolicy("all");
        sim.Hr.SetCap(0);
        sim.RunMinutes(60);
        Check.True(!sim.State.Staff.Any(s => s.Agency), "nothing booked over the cap");
        Check.True(alerts.Any(a => a.Contains("cap")), "the cap is announced");
    }

    [Test]
    public static void Retention_CounterOfferAndLeaversLog()
    {
        var sim = AE(203);
        sim.Db.Hr.CounterOfferChance = 1;
        var nurses = sim.State.Staff.Where(s => s.RoleId == "nurse" && s.Shift == "day" && s.RoomId == 0).Take(2).ToList();
        // Morale is held down for the test: in a working hospital it would otherwise recover within the day.
        double drift = sim.Db.Staffing.MoraleDailyChange;
        sim.Db.Staffing.MoraleDailyChange = 0;
        foreach (var n in nurses)
            for (int day = 0; day < 40 && !n.Leaving; day++) { n.Morale = 5; sim.Morale.EndOfDay(); }
        sim.Db.Staffing.MoraleDailyChange = drift;
        Check.True(nurses.Count == 2 && nurses.All(n => n.Leaving && n.LeavingReason != ""), "both resign, with a reason on file");

        var stay = nurses[0];
        double pay = stay.Salary;
        var (ok, msg) = sim.Hr.CounterOffer(stay.Id);
        Check.True(ok && !stay.Leaving && stay.Working && stay.Salary > pay, "counter-offer accepted: " + msg);
        Check.True(!sim.Hr.CounterOffer(stay.Id).Ok, "only one offer");

        var go = nurses[1];
        sim.Db.Hr.CounterOfferChance = 0;
        Check.True(!sim.Hr.CounterOffer(go.Id).Ok && go.Leaving, "the second turns it down");
        int id = go.Id;
        sim.RunMinutes(2 * 1440);
        Check.True(sim.StaffById(id) == null, "and leaves");
        var leaver = sim.State.Hr.Leavers.FirstOrDefault(l => l.Name == go.Name);
        Check.True(leaver != null && leaver.Reason == go.LeavingReason, "leavers log keeps the reason: " + leaver?.Reason);
        Check.True(sim.Hr.TurnoverRate > 0, "turnover counted");
        Check.Equal(1, sim.State.Hr.CounterOffersWon, "won");
        Check.Equal(1, sim.State.Hr.CounterOffersLost, "lost");

        var dismissed = sim.State.Staff.First(s => s.RoleId == "porter");
        sim.Hr.Dismiss(dismissed.Id);
        Check.True(sim.State.Hr.Leavers.Last().Reason == "Dismissed", "dismissals logged");
    }

    [Test]
    public static void Retention_StayInterviewsBonusesAndWellbeing()
    {
        var noHr = AE(204);
        var s0 = noHr.State.Staff.First(s => s.RoleId == "nurse");
        Check.True(!noHr.Hr.StayInterview(s0.Id).Ok, "stay interviews need an HR office");
        Check.True(!noHr.Hr.StartCampaign("nurse").Ok, "so do campaigns");

        var sim = WithHr(205);
        var s = sim.State.Staff.First(x => x.RoleId == "nurse" && !x.Agency);
        s.Morale = 30;
        Check.True(sim.Hr.StayInterview(s.Id).Ok && s.Morale > 30, "stay interview lifts morale");
        Check.True(!sim.Hr.StayInterview(s.Id).Ok, "not again straight away");
        double cash = sim.Finance.Balance, m = s.Morale;
        var (ok, _) = sim.Hr.RetentionBonus(s.Id);
        Check.True(ok && sim.Finance.Balance < cash && s.Morale > m, "retention bonus paid and morale up");
        sim.Hr.SetWellbeing(true);
        var labels = sim.Morale.Factors(s).Select(f => f.Label).ToList();
        Check.True(labels.Contains("Wellbeing programme") && labels.Contains("Retention bonus") && labels.Contains("Recent stay interview"), "HR factors in the morale breakdown: " + string.Join(", ", labels));
        sim.RunMinutes(1440);
        Check.True(sim.State.Finance.History.Last().Expenses.GetValueOrDefault(FinanceCategory.Wellbeing) > 0, "wellbeing programme charged daily");
    }

    [Test]
    public static void Recruitment_CampaignsAndReputation()
    {
        var sim = WithHr(206);
        int Count()
        {
            sim.State.Candidates.Clear();
            return sim.Recruitment.GetCandidates("nurse", sim.Db.Roles["nurse"].Grades[0].Id, "").Count;
        }
        sim.State.Reputation = 50;
        int normal = Count();
        sim.State.Reputation = 85;
        Check.Equal(normal + 1, Count(), "good reputation attracts an extra applicant");
        sim.State.Reputation = 15;
        Check.Equal(normal - 1, Count(), "poor reputation puts one off");
        sim.State.Reputation = 50;
        double cash = sim.Finance.Balance;
        Check.True(sim.Hr.StartCampaign("nurse").Ok && sim.Finance.Balance < cash, "campaign launched and paid for");
        Check.Equal(normal + sim.Db.Hr.CampaignExtraCandidates, Count(), "campaign brings more applicants");
        Check.True(!sim.Hr.StartCampaign("nurse").Ok, "one campaign at a time");
        sim.RunMinutes(sim.Db.Hr.CampaignDays * 1440);
        Check.Equal(normal, Count(), "campaign ends");
        var hired = sim.Recruitment.HireFirst("porter", "standard", "");
        Check.Equal(sim.Clock.Day, hired!.HiredDay, "start date recorded");
    }

    [Test]
    public static void SaveLoad_KeepsHrAndAgency()
    {
        var sim = AE(207);
        sim.RunMinutes(60);
        SendSick(sim);
        sim.Hr.SetPolicy("all");
        sim.Hr.SetWellbeing(true);
        sim.RunMinutes(70);
        Check.True(sim.State.Staff.Any(s => s.Agency), "agency booked");
        string json = SaveManager.Serialize(sim.State);
        var b = Simulation.FromState(TestRunner.LoadDb(), SaveManager.Deserialize(json));
        Check.Equal(sim.State.Staff.Count(s => s.Agency), b.State.Staff.Count(s => s.Agency), "agency staff");
        Check.Equal("all", b.State.Hr.AgencyPolicy, "policy");
        Check.True(b.State.Hr.Wellbeing, "wellbeing");
        Check.Equal(sim.State.Hr.AgencySpendThisMonth, b.State.Hr.AgencySpendThisMonth, "spend");
        sim.RunMinutes(300);
        b.RunMinutes(300);
        Check.Equal(SaveManager.Serialize(sim.State), SaveManager.Serialize(b.State), "plays out identically after loading");
    }
}
