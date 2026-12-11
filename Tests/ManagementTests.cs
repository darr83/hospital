using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Dev;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Management;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Save;

namespace BlueprintHospital.Tests;

/// <summary>Phase 11 part 1: NHS contract, quality standards, budgets, cashflow and loans, board reports, reputation.</summary>
public static class ManagementTests
{
    private static Simulation New(ulong seed) => Simulation.NewGame(TestRunner.LoadDb(), seed);

    private static Simulation AE(ulong seed, int daysPerMonth)
    {
        var sim = New(seed);
        sim.Db.Contract.DaysPerMonth = daysPerMonth;
        foreach (var line in DemoHospital.Build(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.Staff(sim);
        return sim;
    }

    private static List<string> Alerts(Simulation sim)
    {
        var list = new List<string>();
        sim.Events.Subscribe<AlertEvent>(a => list.Add(a.Message));
        return list;
    }

    [Test]
    public static void Contract_BlockPaidDailyAndMonthClosesWithBoardReport()
    {
        var sim = AE(111, 3);
        var alerts = Alerts(sim);
        sim.RunMinutes(3 * 1440 + 5);
        var days = sim.State.Finance.History;
        Check.True(days.Count >= 3, "three days of accounts");
        double daily = sim.Db.Contract.BlockBasePerMonth / 3;
        foreach (var d in days.Take(3))
            Check.True(d.Income.GetValueOrDefault(FinanceCategory.BlockGrant) >= daily - 0.01, $"day {d.Day} block instalment {d.Income.GetValueOrDefault(FinanceCategory.BlockGrant):N0}");

        var st = sim.State.Contract;
        Check.Equal(1, st.Reports.Count, "one board report");
        Check.Equal(2, st.Month, "month 2 has begun");
        Check.Equal(4, st.MonthFirstDay, "month 2 starts on day 4");
        var r = st.Reports[0];
        foreach (var line in r.Highlights) Console.WriteLine("        " + line);
        Console.WriteLine($"        rating {r.Rating}: " + string.Join(", ", r.DomainRatings.Select(kv => $"{kv.Key} {kv.Value} ({r.Domains[kv.Key]:0})")));
        Check.True(r.BlockPaid >= sim.Db.Contract.BlockBasePerMonth - 1, "a month of block paid");
        var ae = r.Targets.First(t => t.Id == "ae_4h");
        Check.True(ae.Measured && ae.Value > 0, "the 4-hour standard was measured");
        Check.True(r.Targets.First(t => t.Id == "fft").Measured, "Friends and Family Test measured");
        Check.True(r.Targets.First(t => t.Id == "mortality").Measured, "mortality measured");
        Check.True(Math.Abs(r.QualityPayment - r.Targets.Sum(t => t.Payment)) < 0.01, "quality payment is the sum of the standards met");
        if (r.QualityPayment > 0)
            Check.True(sim.State.Finance.Today.Income.GetValueOrDefault(FinanceCategory.QualityPayment) > 0 ||
                       days.Any(d => d.Income.ContainsKey(FinanceCategory.QualityPayment)), "quality payment received");
        Check.True(NhsContractSystem.Domains.All(d => r.DomainRatings.ContainsKey(d)), "rated in all five CQC domains");
        Check.True(new[] { "Outstanding", "Good", "Requires improvement", "Inadequate" }.Contains(r.Rating), "overall rating " + r.Rating);
        Check.Equal(r.Rating, st.Rating, "hospital's rating is the last report's");
        Check.True(st.Budgets.GetValueOrDefault("ae") > 0, "A&E given a budget from its spend");
        Check.True(alerts.Any(a => a.Contains("Month 1 board report")), "board report announced");
    }

    [Test]
    public static void Contract_FourHourClockAndTwelveHourFine()
    {
        var sim = New(112);
        var c = sim.Contract;
        var m = sim.State.Contract.Current;
        long now = sim.State.TimeSeconds = 20 * 3600;
        var quick = new Patient { ArrivedAt = now - 3 * 3600 };
        var slow = new Patient { ArrivedAt = now - 13 * 3600 };
        double balance = sim.Finance.Balance;
        c.OnStateChange(quick, PatientState.WaitingTreatment, PatientState.Leaving);
        c.OnStateChange(slow, PatientState.AwaitingBed, PatientState.ToWard);
        c.OnStateChange(slow, PatientState.ToWard, PatientState.Leaving);
        Check.Equal(2, m.AeAttendances, "each patient counted once");
        Check.Equal(1, m.AeWithin4h, "one within four hours");
        Check.Equal(1, m.AeOver12h, "one over twelve hours");
        Check.True(Math.Abs(sim.Finance.Balance - (balance - sim.Db.Contract.TwelveHourFine)) < 0.01, "12-hour stay fined");
        Check.Equal(now, slow.AeLeftAt, "clock stopped when they left A&E");
        // Moving between A&E states does not stop the clock.
        var waiting = new Patient { ArrivedAt = now };
        c.OnStateChange(waiting, PatientState.WaitingTriage, PatientState.WaitingTreatment);
        Check.Equal(0L, waiting.AeLeftAt, "still in A&E");
        Check.True(!c.CurrentResults().First(t => t.Id == "ae_4h").Measured, "too few patients to judge yet");
        for (int i = 0; i < 8; i++) c.OnStateChange(new Patient { ArrivedAt = now - 2 * 3600 }, PatientState.WaitingTreatment, PatientState.Leaving);
        var res = c.CurrentResults().First(t => t.Id == "ae_4h");
        Check.True(res.Measured && Math.Abs(res.Value - 0.9) < 1e-9 && res.Met, "90% against the 4-hour standard");
    }

    [Test]
    public static void Cashflow_BorrowingAndMonthlyRepayment()
    {
        var sim = New(113);
        var c = sim.Contract;
        double before = sim.Finance.Balance;
        var (ok, _) = c.Borrow(500000);
        Check.True(ok, "loan granted");
        Check.True(Math.Abs(sim.Finance.Balance - before - 500000) < 0.01, "cash received");
        Check.Equal(500000.0, c.LoansOutstanding, "owed");
        Check.True(!c.Borrow(sim.Db.Contract.MaxLoansOutstanding).Ok, "cannot borrow past the limit");
        Check.True(sim.State.Finance.Today.RunningIncome < 1, "a loan is not counted as income");
        double next = c.NextRepayment;
        Check.True(next > 500000 / 12.0, "repayment includes interest");
        double cash = sim.Finance.Balance;
        c.CloseMonth(sim.Clock.Day);
        Check.True(Math.Abs(cash - sim.Finance.Balance - next) < 1, $"first instalment {next:N0} paid");
        Check.True(Math.Abs(c.LoansOutstanding - 500000 * 11 / 12.0) < 1, "capital reduced by a twelfth");
        for (int i = 0; i < 11; i++) c.CloseMonth(sim.Clock.Day);
        Check.Equal(0, sim.State.Contract.Loans.Count, "repaid in twelve months");
    }

    [Test]
    public static void Cashflow_OverdrawnLeadsToSpecialMeasures()
    {
        var sim = New(114);
        sim.Db.Contract.DaysPerMonth = 100;
        var alerts = Alerts(sim);
        sim.State.Finance.Balance = -200000;
        sim.State.Reputation = 50;
        sim.RunMinutes(sim.Db.Contract.SpecialMeasuresDays * 1440 + 5);
        var st = sim.State.Contract;
        Check.True(st.SpecialMeasures, $"special measures after {st.DaysOverdrawn} days overdrawn");
        Check.True(sim.State.Finance.History.Any(d => d.Expenses.GetValueOrDefault(FinanceCategory.Interest) > 0), "overdraft interest charged");
        Check.True(alerts.Any(a => a.Contains("special measures")), "special measures announced");
        Check.True(sim.Contract.ReputationFactors().First(f => f.Id == "finance").Score <= 10, "finance factor collapses");
        sim.Finance.Earn(FinanceCategory.LoanReceived, 1000000);
        sim.RunMinutes(sim.Db.Contract.SpecialMeasuresExitDays * 1440 + 5);
        Check.True(!st.SpecialMeasures, "out after a week in credit");
    }

    [Test]
    public static void Budgets_AutoSetWarnAndSuggest()
    {
        var sim = AE(115, 2);
        sim.RunMinutes(2 * 1440 + 5);
        var st = sim.State.Contract;
        double budget = st.Budgets.GetValueOrDefault("ae");
        Check.True(budget > 0, "A&E budget set at the end of month 1");
        Check.True(sim.Contract.SuggestedBudget("ae") > 0, "a suggestion is offered");
        sim.Contract.SetBudget("ae", 100);
        Check.Equal(100.0, st.Budgets["ae"], "budget changed");
        sim.RunMinutes(1440);
        Check.True(st.Current.BudgetWarned.Contains("ae:100"), "overspend warned");
        var line = sim.Contract.BudgetLines().First(b => b.DepartmentId == "ae");
        Check.True(line.Actual > line.Budget && sim.Contract.Projected(line) > line.Actual, "spend and projection shown");
    }

    [Test]
    public static void Reputation_DriftsTowardsItsFactors()
    {
        var sim = New(116);
        double target = sim.Contract.ReputationTarget();
        Check.True(target > 20 && target < 95, $"target {target:0.0}");
        sim.State.Reputation = 0;
        sim.RunMinutes(24 * 60);
        double after = sim.State.Reputation;
        Check.True(after > 20 && after < target + 0.01, $"moved up to {after:0.0} towards {target:0.0}");
        sim.State.Reputation = 100;
        sim.RunMinutes(24 * 60);
        double down = sim.State.Reputation, t2 = sim.Contract.ReputationTarget();
        Check.True(down < 100 - 0.3 * (100 - t2) && down > t2, $"and down from 100 to {down:0.0} towards {t2:0.0}");
        var f = sim.Contract.ReputationFactors();
        Check.Equal(9, f.Count, "nine factors");
        Check.True(f.All(x => x.Score >= 0 && x.Score <= 100 && x.Weight > 0), "scores in range");
    }

    [Test]
    public static void SaveLoad_KeepsContractState()
    {
        var sim = AE(117, 2);
        sim.Contract.Borrow(250000);
        sim.RunMinutes(2 * 1440 + 300);
        sim.Contract.SetBudget("ae", 12345);
        string json = SaveManager.Serialize(sim.State);
        var b = Simulation.FromState(TestRunner.LoadDb(), SaveManager.Deserialize(json));
        var s1 = sim.State.Contract; var s2 = b.State.Contract;
        Check.Equal(s1.Reports.Count, s2.Reports.Count, "reports");
        Check.Equal(s1.Reports[0].Rating, s2.Reports[0].Rating, "rating");
        Check.Equal(s1.Loans.Count, s2.Loans.Count, "loans");
        Check.Equal(s1.Budgets["ae"], s2.Budgets["ae"], "budget");
        Check.Equal(s1.MonthOpeningBalance, s2.MonthOpeningBalance, "opening balance");
        Check.Equal(s1.Current.AeAttendances, s2.Current.AeAttendances, "month counts");
        Check.Equal(json, SaveManager.Serialize(b.State), "identical after reload");
    }
}
