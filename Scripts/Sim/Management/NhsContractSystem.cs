using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Management;

/// <summary>One quality standard in the NHS contract (Settings/contract.json).</summary>
public sealed class ContractTarget
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>The standard, as a fraction (0.82 for 82%) or a rate per 100 patients for mortality.</summary>
    public double Target { get; set; }
    public bool HigherIsBetter { get; set; } = true;
    /// <summary>Share of the monthly block payment earned as a quality payment when the standard is met.</summary>
    public double QualityPaymentPercent { get; set; } = 0.5;
}

/// <summary>NHS contract, budgets, cashflow and reputation tuning (Settings/contract.json).</summary>
public sealed class ContractSettings
{
    /// <summary>Length of a contract month in game days (shorter than a real month to keep play moving).</summary>
    public int DaysPerMonth { get; set; } = 28;
    /// <summary>Block payment for running A&amp;E (the core contract), per month.</summary>
    public double BlockBasePerMonth { get; set; } = 56000;
    /// <summary>Added to the block for every other operational department, per month.</summary>
    public double BlockPerDepartmentPerMonth { get; set; } = 14000;
    public List<ContractTarget> Targets { get; set; } = new();
    /// <summary>Fine for each A&amp;E patient who spends over 12 hours in the department.</summary>
    public double TwelveHourFine { get; set; } = 1000;
    /// <summary>Annual interest on an overdrawn balance, charged daily.</summary>
    public double OverdraftRateAnnual { get; set; } = 0.08;
    public double LoanRateAnnual { get; set; } = 0.035;
    public int LoanMonths { get; set; } = 12;
    public List<double> LoanOptions { get; set; } = new() { 250000, 500000, 1000000 };
    public double MaxLoansOutstanding { get; set; } = 2000000;
    /// <summary>Days overdrawn before NHS England puts the hospital into financial special measures.</summary>
    public int SpecialMeasuresDays { get; set; } = 14;
    public int SpecialMeasuresExitDays { get; set; } = 7;
    public double SpecialMeasuresReputationHit { get; set; } = 10;
    /// <summary>Budget warnings at these shares of a department's monthly budget.</summary>
    public double BudgetWarnAt { get; set; } = 0.9;
    /// <summary>Weight of each reputation factor (any scale; they are normalised).</summary>
    public Dictionary<string, double> ReputationWeights { get; set; } = new();
    /// <summary>Share of the gap between reputation and its target closed each hour.</summary>
    public double ReputationPullPerHour { get; set; } = 0.02;
}

/// <summary>Counts for the contract month in progress.</summary>
public sealed class MonthMetrics
{
    public int AeAttendances { get; set; }
    public int AeWithin4h { get; set; }
    public int AeOver12h { get; set; }
    public int RttStops { get; set; }
    public int RttWithin { get; set; }
    public int FftResponses { get; set; }
    public int FftPositive { get; set; }
    public double CleanlinessSum { get; set; }
    public int CleanlinessSamples { get; set; }
    public int Finished { get; set; }
    public int Deaths { get; set; }
    public int DiagnosesMade { get; set; }
    public int DiagnosesCorrect { get; set; }
    public int BounceBacks { get; set; }
    public int LeftWithoutBeingSeen { get; set; }
    public int TransferredOut { get; set; }
    public int Complaints { get; set; }
    public double BlockPaid { get; set; }
    public double FinesSoFar { get; set; }
    public double MoraleSum { get; set; }
    public int MoraleSamples { get; set; }
    public int ShortageSamples { get; set; }
    public int ShortageSum { get; set; }
    public List<string> BudgetWarned { get; set; } = new();
}

public sealed class TargetResult
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public double Value { get; set; }
    public double Target { get; set; }
    public bool HigherIsBetter { get; set; } = true;
    /// <summary>False when there was nothing to measure (no clinics yet): neither met nor missed.</summary>
    public bool Measured { get; set; }
    public bool Met { get; set; }
    public double Payment { get; set; }
}

public sealed class BudgetLine
{
    public string DepartmentId { get; set; } = "";
    public string Name { get; set; } = "";
    public double Budget { get; set; }
    public double Actual { get; set; }
    public double Income { get; set; }
}

/// <summary>The board report for one closed contract month.</summary>
public sealed class MonthReport
{
    public int Month { get; set; }
    public int FirstDay { get; set; }
    public int LastDay { get; set; }
    public double Income { get; set; }
    public double RunningCosts { get; set; }
    public double Capital { get; set; }
    public double OpeningBalance { get; set; }
    public double ClosingBalance { get; set; }
    public double BlockPaid { get; set; }
    public double QualityPayment { get; set; }
    public double Fines { get; set; }
    public List<TargetResult> Targets { get; set; } = new();
    public List<BudgetLine> Budgets { get; set; } = new();
    public Dictionary<string, double> Domains { get; set; } = new();
    public Dictionary<string, string> DomainRatings { get; set; } = new();
    public string Rating { get; set; } = "";
    public int Finished { get; set; }
    public int Deaths { get; set; }
    public int Complaints { get; set; }
    public int LeftWithoutBeingSeen { get; set; }
    public int TransferredOut { get; set; }
    public int Staff { get; set; }
    public int Leavers { get; set; }
    public double AgencySpend { get; set; }
    public double AverageMorale { get; set; }
    public double Reputation { get; set; }
    public List<string> Highlights { get; set; } = new();
}

public sealed class Loan
{
    public int Id { get; set; }
    public double Principal { get; set; }
    public double Remaining { get; set; }
    public double Rate { get; set; }
    public int MonthsLeft { get; set; }
    public int TakenOnDay { get; set; }
}

public sealed class ContractState
{
    public int Month { get; set; } = 1;
    public int MonthFirstDay { get; set; } = 1;
    public double? MonthOpeningBalance { get; set; }
    public MonthMetrics Current { get; set; } = new();
    public List<MonthReport> Reports { get; set; } = new();
    /// <summary>Monthly running-cost budget by department id.</summary>
    public Dictionary<string, double> Budgets { get; set; } = new();
    public List<Loan> Loans { get; set; } = new();
    public int DaysOverdrawn { get; set; }
    public int DaysInCredit { get; set; }
    public bool SpecialMeasures { get; set; }
    public string Rating { get; set; } = "";
    /// <summary>Satisfaction of the last patients to leave, for the reputation factor.</summary>
    public List<double> RecentSatisfaction { get; set; } = new();
    /// <summary>1 for a death, 0 for anyone who left alive: the last few hundred patients.</summary>
    public List<int> RecentOutcomes { get; set; } = new();
    /// <summary>Running totals (left unseen, transfers, complaints...) when the month began.</summary>
    public Dictionary<string, int> StatMarks { get; set; } = new();
}

/// <summary>A reputation factor's live score, for the breakdown.</summary>
public sealed record ReputationFactor(string Id, string Name, double Score, double Weight, string Detail);

/// <summary>
/// The NHS contract and the hospital's management accounts. The commissioner pays a monthly block for each
/// operational department (in daily instalments) on top of the activity tariffs, and a quality payment at the end of
/// each contract month for every national standard met: the A&amp;E 4-hour standard, referral to treatment within the
/// target wait, the Friends and Family Test, cleanliness and mortality. Twelve-hour A&amp;E stays are fined. Each
/// month closes with a board report: finances against department budgets, the standards, and a CQC-style rating
/// across the five domains (safe, effective, caring, responsive, well-led). An overdrawn hospital pays interest,
/// can borrow from NHS England, and after two weeks overdrawn is put into financial special measures.
/// </summary>
public sealed class NhsContractSystem
{
    private readonly Simulation _sim;
    public NhsContractSystem(Simulation sim) => _sim = sim;

    private ContractSettings Cfg => _sim.Db.Contract;
    private ContractState St => _sim.State.Contract;
    private MonthMetrics M => St.Current;
    private long Now => _sim.State.TimeSeconds;

    public static readonly string[] Domains = { "Safe", "Effective", "Caring", "Responsive", "Well-led" };

    // ---------------------------------------------------------------- the contract

    /// <summary>Departments the commissioner pays a block for: every operational one apart from A&amp;E (in the base).</summary>
    public IEnumerable<string> FundedDepartments() => _sim.Db.Departments.Keys.Where(d => d != "ae" && _sim.Departments.IsOperational(d)).OrderBy(d => d);

    public double MonthlyBlock => _sim.Departments.IsOperational("ae")
        ? Cfg.BlockBasePerMonth + Cfg.BlockPerDepartmentPerMonth * FundedDepartments().Count()
        : 0;

    public double DailyBlock => MonthlyBlock / Cfg.DaysPerMonth;

    public int DayOfMonth => _sim.Clock.Day - St.MonthFirstDay + 1;

    // ---------------------------------------------------------------- measurement hooks

    /// <summary>A&amp;E states: arrival through to waiting on an A&amp;E bed (for a ward bed or theatre).</summary>
    public static bool IsAeState(PatientState s) => s <= PatientState.AwaitingBed || s == PatientState.AwaitingTheatre;

    /// <summary>Called when a patient's state changes: the 4-hour clock stops when they leave A&amp;E.</summary>
    public void OnStateChange(Patient p, PatientState from, PatientState to)
    {
        if (p.AeLeftAt != 0 || !IsAeState(from) || IsAeState(to)) return;
        p.AeLeftAt = Now;
        double hours = (Now - p.ArrivedAt) / 3600.0;
        M.AeAttendances++;
        if (hours <= 4) M.AeWithin4h++;
        if (hours > 12)
        {
            M.AeOver12h++;
            M.FinesSoFar += Cfg.TwelveHourFine;
            _sim.Finance.Spend(FinanceCategory.ContractFines, Cfg.TwelveHourFine, "ae");
        }
    }

    /// <summary>A referral's treatment clock stops: first outpatient appointment, or a planned operation.</summary>
    public void OnRttClockStop(double waitedDays, double targetDays)
    {
        M.RttStops++;
        if (waitedDays <= targetDays) M.RttWithin++;
    }

    /// <summary>Every patient who leaves alive answers the Friends and Family Test.</summary>
    public void OnPatientFinished(Patient p)
    {
        M.Finished++;
        M.FftResponses++;
        if (p.Satisfaction >= 60) M.FftPositive++;
        Push(St.RecentSatisfaction, p.Satisfaction, 120);
        Push(St.RecentOutcomes, p.Outcome == PatientOutcome.Died ? 1 : 0, 300);
    }

    public void OnPatientDied(Patient p)
    {
        M.Deaths++;
        Push(St.RecentOutcomes, 1, 300);
    }

    private static void Push<T>(List<T> list, T value, int max)
    {
        list.Add(value);
        if (list.Count > max) list.RemoveAt(0);
    }

    // ---------------------------------------------------------------- the day

    /// <summary>Before the day's accounts close: block instalment, interest, budgets and cash position.</summary>
    public void EndOfDay(int dayJustEnded)
    {
        St.MonthOpeningBalance ??= _sim.Finance.Balance;
        PayBlock();
        SampleQuality();
        // Interest on an overdrawn balance.
        if (_sim.Finance.Balance < 0)
            _sim.Finance.Spend(FinanceCategory.Interest, -_sim.Finance.Balance * Cfg.OverdraftRateAnnual / 365.0);
        CheckBudgets();
        CashPosition();
    }

    private void PayBlock()
    {
        if (!_sim.Departments.IsOperational("ae")) return;
        double baseDaily = Cfg.BlockBasePerMonth / Cfg.DaysPerMonth;
        _sim.Finance.Earn(FinanceCategory.BlockGrant, baseDaily, "ae");
        M.BlockPaid += baseDaily;
        foreach (var d in FundedDepartments())
        {
            double share = Cfg.BlockPerDepartmentPerMonth / Cfg.DaysPerMonth;
            _sim.Finance.Earn(FinanceCategory.BlockGrant, share, d);
            M.BlockPaid += share;
        }
    }

    private void SampleQuality()
    {
        var rooms = _sim.State.Rooms.Where(r => _sim.Db.Rooms[r.DefId].TracksCleanliness && r.Status == RoomStatus.Operational).ToList();
        if (rooms.Count > 0)
        {
            M.CleanlinessSum += rooms.Average(r => r.Cleanliness);
            M.CleanlinessSamples++;
        }
        var team = _sim.State.Staff.Where(s => !s.Agency).ToList();
        if (team.Count > 0)
        {
            M.MoraleSum += team.Average(s => s.Morale);
            M.MoraleSamples++;
        }
        M.ShortageSum += _sim.Assignment.Shortages().Count;
        M.ShortageSamples++;
    }

    private void CashPosition()
    {
        if (_sim.Finance.Balance < 0)
        {
            St.DaysOverdrawn++;
            St.DaysInCredit = 0;
            if (St.DaysOverdrawn == 1)
                _sim.Events.Publish(new AlertEvent("The hospital is overdrawn and paying interest. Borrow from NHS England or cut costs (Finance, Cashflow and loans).", AlertLevel.Warning));
            if (!St.SpecialMeasures && St.DaysOverdrawn >= Cfg.SpecialMeasuresDays)
            {
                St.SpecialMeasures = true;
                _sim.State.Reputation = Math.Max(0, _sim.State.Reputation - Cfg.SpecialMeasuresReputationHit);
                _sim.Events.Publish(new AlertEvent($"Overdrawn for {Cfg.SpecialMeasuresDays} days: NHS England has put the hospital into financial special measures.", AlertLevel.Problem));
            }
        }
        else
        {
            St.DaysOverdrawn = 0;
            St.DaysInCredit++;
            if (St.SpecialMeasures && St.DaysInCredit >= Cfg.SpecialMeasuresExitDays)
            {
                St.SpecialMeasures = false;
                _sim.Events.Publish(new AlertEvent("Back in credit for a week: the hospital is out of financial special measures.", AlertLevel.Info));
            }
        }
    }

    // ---------------------------------------------------------------- budgets

    /// <summary>The departments that run up costs this month, with their budget (0 if none set yet) and spend so far.</summary>
    public List<BudgetLine> BudgetLines()
    {
        var days = MonthDays();
        var today = _sim.State.Finance.Today;
        var ids = days.SelectMany(d => d.ExpensesByDept.Keys).Concat(today.ExpensesByDept.Keys).Concat(St.Budgets.Keys).Distinct().ToList();
        return ids.Select(id => new BudgetLine
        {
            DepartmentId = id,
            Name = _sim.FinanceAnalysis.DepartmentName(id),
            Budget = St.Budgets.GetValueOrDefault(id),
            Actual = days.Sum(d => d.ExpensesByDept.GetValueOrDefault(id)) + today.ExpensesByDept.GetValueOrDefault(id),
            Income = days.Sum(d => d.IncomeByDept.GetValueOrDefault(id)) + today.IncomeByDept.GetValueOrDefault(id)
        }).OrderByDescending(b => b.Budget > 0 ? b.Actual / b.Budget : 0).ThenByDescending(b => b.Actual).ToList();
    }

    /// <summary>Closed days of the month in progress.</summary>
    private List<DayRecord> MonthDays() => _sim.State.Finance.History.Where(d => d.Day >= St.MonthFirstDay).ToList();

    /// <summary>Spend projected to the end of the month at this month's daily rate.</summary>
    public double Projected(BudgetLine b)
    {
        double elapsed = MonthDays().Count + (_sim.State.TimeSeconds % SimulationClock.SecondsPerDay) / (double)SimulationClock.SecondsPerDay;
        if (elapsed < 1)
        {
            var last = St.Reports.LastOrDefault()?.Budgets.FirstOrDefault(x => x.DepartmentId == b.DepartmentId);
            if (last != null) return Math.Max(last.Actual, b.Actual);
        }
        return b.Actual / Math.Max(0.25, elapsed) * Cfg.DaysPerMonth;
    }

    public void SetBudget(string departmentId, double amount) => St.Budgets[departmentId] = Math.Max(0, Math.Round(amount / 100) * 100);

    /// <summary>A month's spend at the daily rate over the days the department ran up costs (it may have opened mid-month).</summary>
    private double FullMonthRate(string departmentId, List<DayRecord> days)
    {
        var active = days.Where(d => d.ExpensesByDept.GetValueOrDefault(departmentId) > 0).ToList();
        return active.Count == 0 ? 0 : active.Sum(d => d.ExpensesByDept[departmentId]) / active.Count * Cfg.DaysPerMonth;
    }

    /// <summary>The finance team's suggestion: last month's rate plus 5%, or this month's rate.</summary>
    public double SuggestedBudget(string departmentId)
    {
        var last = St.Reports.LastOrDefault();
        if (last != null && last.Budgets.Any(b => b.DepartmentId == departmentId && b.Actual > 0))
        {
            var lastDays = _sim.State.Finance.History.Where(d => d.Day >= last.FirstDay && d.Day <= last.LastDay).ToList();
            double rate = FullMonthRate(departmentId, lastDays);
            if (rate > 0) return Math.Round(rate * 1.05 / 100) * 100;
        }
        var line = BudgetLines().FirstOrDefault(b => b.DepartmentId == departmentId);
        return line == null ? 0 : Math.Round(Projected(line) * 1.05 / 100) * 100;
    }

    private void CheckBudgets()
    {
        foreach (var b in BudgetLines().Where(b => b.Budget > 0))
        {
            string key100 = b.DepartmentId + ":100", key90 = b.DepartmentId + ":90";
            if (b.Actual >= b.Budget && !M.BudgetWarned.Contains(key100))
            {
                M.BudgetWarned.Add(key100);
                _sim.Events.Publish(new AlertEvent($"{b.Name} has overspent its monthly budget ({Money(b.Actual)} of {Money(b.Budget)}).", AlertLevel.Warning));
            }
            else if (b.Actual >= b.Budget * Cfg.BudgetWarnAt && !M.BudgetWarned.Contains(key90) && !M.BudgetWarned.Contains(key100))
            {
                M.BudgetWarned.Add(key90);
                _sim.Events.Publish(new AlertEvent($"{b.Name} has used {b.Actual / b.Budget:P0} of its monthly budget with {Cfg.DaysPerMonth - DayOfMonth} days to go.", AlertLevel.Info));
            }
        }
    }

    // ---------------------------------------------------------------- loans

    public double LoansOutstanding => St.Loans.Sum(l => l.Remaining);

    public bool CanBorrow(double amount) => LoansOutstanding + amount <= Cfg.MaxLoansOutstanding;

    /// <summary>Revenue support from NHS England: paid now, repaid with interest in monthly instalments.</summary>
    public (bool Ok, string Message) Borrow(double amount)
    {
        if (amount <= 0) return (false, "Nothing to borrow.");
        if (!CanBorrow(amount))
            return (false, $"NHS England will not lend more than {Money(Cfg.MaxLoansOutstanding)} in total ({Money(LoansOutstanding)} already owed).");
        double rate = Cfg.LoanRateAnnual + (St.SpecialMeasures ? 0.02 : 0);
        St.Loans.Add(new Loan { Id = _sim.State.AllocateId(), Principal = amount, Remaining = amount, Rate = rate, MonthsLeft = Cfg.LoanMonths, TakenOnDay = _sim.Clock.Day });
        _sim.Finance.Earn(FinanceCategory.LoanReceived, amount);
        _sim.Events.Publish(new AlertEvent($"Borrowed {Money(amount)} from NHS England at {rate:P1}, repaid over {Cfg.LoanMonths} months.", AlertLevel.Info));
        return (true, $"Borrowed {Money(amount)}.");
    }

    /// <summary>What the loans cost next month: capital and interest.</summary>
    public double NextRepayment => St.Loans.Sum(l => l.Remaining / Math.Max(1, l.MonthsLeft) + l.Remaining * l.Rate / 12);

    private void RepayLoans()
    {
        foreach (var l in St.Loans.ToList())
        {
            double capital = l.Remaining / Math.Max(1, l.MonthsLeft);
            double interest = l.Remaining * l.Rate / 12;
            _sim.Finance.Spend(FinanceCategory.LoanRepayment, capital);
            _sim.Finance.Spend(FinanceCategory.Interest, interest);
            l.Remaining -= capital;
            l.MonthsLeft--;
            if (l.MonthsLeft <= 0 || l.Remaining < 1) St.Loans.Remove(l);
        }
    }

    // ---------------------------------------------------------------- targets

    /// <summary>Each standard's value for the month so far (or for a closed month's counts).</summary>
    /// <param name="contractValue">The month's NHS income (block plus tariffs): quality payments are a share of it.</param>
    public List<TargetResult> Results(MonthMetrics m, double contractValue)
    {
        const int MinSample = 10;
        var list = new List<TargetResult>();
        foreach (var t in Cfg.Targets)
        {
            var (value, measured) = t.Id switch
            {
                "ae_4h" => (m.AeAttendances == 0 ? 0 : m.AeWithin4h / (double)m.AeAttendances, m.AeAttendances >= MinSample),
                "rtt" => (m.RttStops == 0 ? 0 : m.RttWithin / (double)m.RttStops, m.RttStops >= MinSample),
                "fft" => (m.FftResponses == 0 ? 0 : m.FftPositive / (double)m.FftResponses, m.FftResponses >= MinSample),
                "cleanliness" => (m.CleanlinessSamples == 0 ? 0 : m.CleanlinessSum / m.CleanlinessSamples / 100.0, m.CleanlinessSamples > 0),
                "mortality" => (m.Finished + m.Deaths == 0 ? 0 : 100.0 * m.Deaths / (m.Finished + m.Deaths), m.Finished + m.Deaths >= MinSample),
                _ => (0.0, false)
            };
            bool met = measured && (t.HigherIsBetter ? value >= t.Target : value <= t.Target);
            list.Add(new TargetResult
            {
                Id = t.Id, Name = t.Name, Value = value, Target = t.Target, HigherIsBetter = t.HigherIsBetter, Measured = measured, Met = met,
                Payment = met ? Math.Round(Math.Max(0, contractValue) * t.QualityPaymentPercent / 100.0) : 0
            });
        }
        return list;
    }

    /// <summary>The month so far, with quality payments estimated on this month's income projected to a full month.</summary>
    public List<TargetResult> CurrentResults() => Results(M, ProjectedContractValue);

    /// <summary>This month's income so far, projected to a full month (last month's income, or the block, before the first day closes).</summary>
    public double ProjectedContractValue
    {
        get
        {
            var days = MonthDays();
            if (days.Count > 0) return days.Sum(d => d.RunningIncome) / days.Count * Cfg.DaysPerMonth;
            return St.Reports.Count > 0 ? St.Reports[^1].Income : MonthlyBlock;
        }
    }

    // ---------------------------------------------------------------- after the day closes

    /// <summary>After the day's accounts close: at the end of a contract month, settle up and write the board report.</summary>
    public void AfterDayClosed(int dayJustEnded)
    {
        if (dayJustEnded - St.MonthFirstDay + 1 < Cfg.DaysPerMonth) return;
        CloseMonth(dayJustEnded);
    }

    public MonthReport CloseMonth(int lastDay)
    {
        var days = _sim.State.Finance.History.Where(d => d.Day >= St.MonthFirstDay && d.Day <= lastDay).ToList();
        var stats = _sim.State.Stats;
        var m = M;
        m.LeftWithoutBeingSeen = Delta("lwbs", stats.LeftWithoutBeingSeen);
        m.TransferredOut = Delta("transfers", stats.TransferredOut);
        m.Complaints = Delta("complaints", stats.Complaints);
        m.DiagnosesMade = Delta("dx", stats.DiagnosesMade);
        m.DiagnosesCorrect = Delta("dxok", stats.DiagnosesCorrect);
        m.BounceBacks = Delta("bounce", stats.BounceBacks);

        var report = new MonthReport
        {
            Month = St.Month, FirstDay = St.MonthFirstDay, LastDay = lastDay,
            Income = days.Sum(d => d.RunningIncome), RunningCosts = days.Sum(d => d.RunningExpenses),
            Capital = days.Sum(d => d.Expenses.Where(kv => FinanceCategory.IsCapital(kv.Key)).Sum(kv => kv.Value)),
            OpeningBalance = St.MonthOpeningBalance ?? _sim.Finance.Balance,
            BlockPaid = m.BlockPaid, Fines = m.FinesSoFar,
            Finished = m.Finished, Deaths = m.Deaths, Complaints = m.Complaints, LeftWithoutBeingSeen = m.LeftWithoutBeingSeen,
            TransferredOut = m.TransferredOut, Staff = _sim.Hr.PermanentHeadcount,
            Leavers = _sim.State.Hr.Leavers.Count(l => l.Day >= St.MonthFirstDay && l.Day <= lastDay),
            AgencySpend = _sim.State.Hr.AgencySpendThisMonth,
            AverageMorale = m.MoraleSamples == 0 ? 0 : m.MoraleSum / m.MoraleSamples,
            Budgets = BudgetLinesFor(days)
        };
        report.Targets = Results(m, report.Income);
        // The quality payment lands now, for the month just gone.
        report.QualityPayment = report.Targets.Sum(t => t.Payment);
        if (report.QualityPayment > 0) _sim.Finance.Earn(FinanceCategory.QualityPayment, report.QualityPayment, "");
        RepayLoans();
        report.ClosingBalance = _sim.Finance.Balance;
        RateMonth(report, m);
        report.Reputation = _sim.State.Reputation;
        report.Highlights = Highlights(report);
        St.Reports.Add(report);
        if (St.Reports.Count > 24) St.Reports.RemoveAt(0);
        St.Rating = report.Rating;

        // Departments without a budget get one from the finance team: a full month at the rate they spent while open.
        foreach (var b in report.Budgets.Where(b => b.Budget <= 0 && b.Actual > 0 && b.DepartmentId != ""))
            St.Budgets[b.DepartmentId] = Math.Round(FullMonthRate(b.DepartmentId, days) * 1.05 / 100) * 100;

        int met = report.Targets.Count(t => t.Met), measured = report.Targets.Count(t => t.Measured);
        _sim.Events.Publish(new AlertEvent($"Month {report.Month} board report: rated {report.Rating}. {met} of {measured} NHS standards met, quality payment {Money(report.QualityPayment)}.",
            report.Rating is "Inadequate" ? AlertLevel.Problem : AlertLevel.Info));

        St.Month++;
        St.MonthFirstDay = lastDay + 1;
        St.MonthOpeningBalance = _sim.Finance.Balance;
        St.Current = new MonthMetrics();
        Mark(stats);
        return report;
    }

    private List<BudgetLine> BudgetLinesFor(List<DayRecord> days)
    {
        var ids = days.SelectMany(d => d.ExpensesByDept.Keys).Concat(St.Budgets.Keys).Distinct();
        return ids.Select(id => new BudgetLine
        {
            DepartmentId = id, Name = _sim.FinanceAnalysis.DepartmentName(id), Budget = St.Budgets.GetValueOrDefault(id),
            Actual = days.Sum(d => d.ExpensesByDept.GetValueOrDefault(id)), Income = days.Sum(d => d.IncomeByDept.GetValueOrDefault(id))
        }).OrderByDescending(b => b.Actual).ToList();
    }

    /// <summary>Running totals at the start of the month, kept in the state so a reload measures the same month.</summary>
    private int Delta(string key, int now) => now - _sim.State.Contract.StatMarks.GetValueOrDefault(key);

    private void Mark(HospitalStats s)
    {
        var marks = _sim.State.Contract.StatMarks;
        marks["lwbs"] = s.LeftWithoutBeingSeen;
        marks["transfers"] = s.TransferredOut;
        marks["complaints"] = s.Complaints;
        marks["dx"] = s.DiagnosesMade;
        marks["dxok"] = s.DiagnosesCorrect;
        marks["bounce"] = s.BounceBacks;
    }

    // ---------------------------------------------------------------- rating

    public static string RatingFor(double score) => score >= 85 ? "Outstanding" : score >= 65 ? "Good" : score >= 45 ? "Requires improvement" : "Inadequate";

    /// <summary>Scores 0 to 100 in each CQC domain for a month's counts, and the overall rating.</summary>
    public Dictionary<string, double> DomainScores(MonthMetrics m, List<TargetResult> targets, double income, double costs, List<BudgetLine> budgets)
    {
        double Pct(string id, double fallback) => targets.FirstOrDefault(t => t.Id == id) is { Measured: true } t ? t.Value * 100 : fallback;
        int people = m.Finished + m.Deaths;
        double deathRate = people == 0 ? 0 : 100.0 * m.Deaths / people;
        double shortages = m.ShortageSamples == 0 ? 0 : m.ShortageSum / (double)m.ShortageSamples;
        double cleanliness = m.CleanlinessSamples == 0 ? 80 : m.CleanlinessSum / m.CleanlinessSamples;
        double safe = 100 - deathRate * 12 - shortages * 3 - Math.Max(0, 80 - cleanliness) * 1.5 - (m.AeAttendances == 0 ? 0 : 100.0 * m.AeOver12h / m.AeAttendances) * 4;
        double accuracy = m.DiagnosesMade == 0 ? 90 : 100.0 * m.DiagnosesCorrect / m.DiagnosesMade;
        double bounceRate = people == 0 ? 0 : 100.0 * m.BounceBacks / people;
        double effective = accuracy - bounceRate * 3;
        double caring = Pct("fft", 75) - m.Complaints * 2;
        double lwbsRate = m.AeAttendances == 0 ? 0 : 100.0 * m.LeftWithoutBeingSeen / m.AeAttendances;
        // The 4-hour standard is the one the public notices: it carries most of the weight.
        double responsive = Pct("ae_4h", 80) * 0.65 + Pct("rtt", 80) * 0.35 - lwbsRate * 2;
        double morale = m.MoraleSamples == 0 ? 65 : m.MoraleSum / m.MoraleSamples;
        double net = income - costs;
        int overspent = budgets.Count(b => b.Budget > 0 && b.Actual > b.Budget * 1.05);
        double finance = St.SpecialMeasures ? 15 : net >= 0 ? 85 : _sim.Finance.Balance >= 0 ? 60 : 35;
        // Turnover over 3% a month and leaning on agency staff both count against leadership.
        double turnover = _sim.Hr.TurnoverRate * 100;
        double agencyShare = costs <= 0 ? 0 : 100 * _sim.State.Hr.AgencySpendThisMonth / costs;
        double wellLed = (finance + morale) / 2 - overspent * 4 - Math.Max(0, turnover - 3) * 2 - Math.Max(0, agencyShare - 5);
        return new Dictionary<string, double>
        {
            ["Safe"] = Math.Clamp(safe, 0, 100), ["Effective"] = Math.Clamp(effective, 0, 100), ["Caring"] = Math.Clamp(caring, 0, 100),
            ["Responsive"] = Math.Clamp(responsive, 0, 100), ["Well-led"] = Math.Clamp(wellLed, 0, 100)
        };
    }

    /// <summary>CQC-style aggregation: two inadequate domains make the whole inadequate; outstanding needs two outstanding and nothing below good.</summary>
    public static string Overall(IEnumerable<string> domainRatings)
    {
        var r = domainRatings.ToList();
        int inadequate = r.Count(x => x == "Inadequate"), ri = r.Count(x => x == "Requires improvement"), outstanding = r.Count(x => x == "Outstanding");
        if (inadequate >= 2) return "Inadequate";
        if (inadequate == 1 || ri >= 2) return "Requires improvement";
        if (outstanding >= 2 && ri == 0) return "Outstanding";
        return "Good";
    }

    private void RateMonth(MonthReport report, MonthMetrics m)
    {
        report.Domains = DomainScores(m, report.Targets, report.Income, report.RunningCosts, report.Budgets);
        foreach (var (d, score) in report.Domains) report.DomainRatings[d] = RatingFor(score);
        if (St.SpecialMeasures) report.DomainRatings["Well-led"] = "Inadequate";
        report.Rating = Overall(report.DomainRatings.Values);
    }

    /// <summary>The month so far, rated the same way (for the Performance screen).</summary>
    public (Dictionary<string, double> Scores, string Rating) RatingSoFar()
    {
        var days = MonthDays();
        var scores = DomainScores(M, CurrentResults(), days.Sum(d => d.RunningIncome), days.Sum(d => d.RunningExpenses), BudgetLines());
        var ratings = scores.ToDictionary(kv => kv.Key, kv => RatingFor(kv.Value));
        if (St.SpecialMeasures) ratings["Well-led"] = "Inadequate";
        return (scores, Overall(ratings.Values));
    }

    private List<string> Highlights(MonthReport r)
    {
        var list = new List<string>();
        double net = r.Income - r.RunningCosts;
        list.Add($"Running {(net >= 0 ? "surplus" : "deficit")} of {Money(Math.Abs(net))} on income of {Money(r.Income)}; {Money(r.Capital)} spent on building and equipment.");
        foreach (var t in r.Targets.Where(t => t.Measured))
            list.Add($"{t.Name}: {Format(t)} against {FormatTarget(t)} ({(t.Met ? "met" : "missed")}).");
        var over = r.Budgets.Where(b => b.Budget > 0 && b.Actual > b.Budget).ToList();
        if (over.Count > 0) list.Add($"Over budget: {string.Join(", ", over.Select(b => $"{b.Name} by {Money(b.Actual - b.Budget)}"))}.");
        if (r.Leavers > 0 || r.AgencySpend > 0) list.Add($"Workforce: {r.Staff} staff, {r.Leavers} left this month, {Money(r.AgencySpend)} spent on agency cover.");
        if (r.Fines > 0) list.Add($"Fined {Money(r.Fines)} for 12-hour waits in A&E.");
        if (St.SpecialMeasures) list.Add("The hospital is in financial special measures.");
        return list;
    }

    public static string Format(TargetResult t) => t.Id == "mortality" ? $"{t.Value:0.0} per 100" : $"{t.Value:P0}";
    public static string FormatTarget(TargetResult t) => t.Id == "mortality" ? $"at most {t.Target:0.0} per 100" : $"{t.Target:P0}";

    private static string Money(double v) => "£" + Math.Round(v).ToString("N0");

    // ---------------------------------------------------------------- reputation

    /// <summary>
    /// The factors the public and GPs judge the hospital on, each scored 0 to 100. Reputation drifts towards their
    /// weighted average every hour; deaths, complaints and transfers still knock it down at once.
    /// </summary>
    public List<ReputationFactor> ReputationFactors()
    {
        var w = Cfg.ReputationWeights;
        var list = new List<ReputationFactor>();
        void Add(string id, string name, double score, string detail) =>
            list.Add(new ReputationFactor(id, name, Math.Clamp(score, 0, 100), w.GetValueOrDefault(id, 1), detail));

        var sat = St.RecentSatisfaction;
        Add("satisfaction", "Patient satisfaction", sat.Count == 0 ? 70 : sat.Average(), sat.Count == 0 ? "No patients yet" : $"Average of the last {sat.Count} patients");

        var last = St.Reports.LastOrDefault();
        int aeN = M.AeAttendances, aeOk = M.AeWithin4h;
        if (aeN < 20 && last != null)
        {
            var t = last.Targets.FirstOrDefault(x => x.Id == "ae_4h");
            if (t is { Measured: true }) { aeN += 20; aeOk += (int)Math.Round(t.Value * 20); }
        }
        Add("waits", "Waiting times", aeN == 0 ? 80 : 100.0 * aeOk / aeN, aeN == 0 ? "No A&E patients yet" : $"{(double)aeOk / aeN:P0} seen within 4 hours");

        var outcomes = St.RecentOutcomes;
        double deathRate = outcomes.Count == 0 ? 0 : 100.0 * outcomes.Sum() / outcomes.Count;
        var stats = _sim.State.Stats;
        double accuracy = stats.DiagnosesMade == 0 ? 0.9 : stats.DiagnosesCorrect / (double)stats.DiagnosesMade;
        Add("outcomes", "Treatment outcomes", 100 - deathRate * 6 - (1 - accuracy) * 80,
            $"{deathRate:0.0} deaths per 100 patients, {accuracy:P0} of diagnoses right");

        var rooms = _sim.State.Rooms.Where(r => _sim.Db.Rooms[r.DefId].TracksCleanliness && r.Status == RoomStatus.Operational).ToList();
        Add("cleanliness", "Cleanliness", rooms.Count == 0 ? 75 : rooms.Average(r => r.Cleanliness), rooms.Count == 0 ? "No shared rooms to clean yet" : $"Average over {rooms.Count} rooms");

        var team = _sim.State.Staff.Where(s => !s.Agency).ToList();
        Add("morale", "Staff morale", team.Count == 0 ? 60 : team.Average(s => s.Morale), $"{team.Count} staff");

        int unlocked = _sim.State.UnlockedDepartments.Count, open = _sim.Db.Departments.Keys.Count(_sim.Departments.IsOperational);
        Add("departments", "Departments available", (unlocked == 0 ? 0 : 60.0 * open / unlocked) + Math.Min(40, open * 3),
            $"{open} of {unlocked} unlocked departments open");

        double net = _sim.FinanceAnalysis.AverageDailyNet();
        double money = St.SpecialMeasures ? 10 : _sim.Finance.Balance < 0 ? 40 : net >= 0 ? 100 : 70;
        Add("finance", "Financial stability", money, St.SpecialMeasures ? "In financial special measures" : _sim.Finance.Balance < 0 ? "Overdrawn" : net >= 0 ? "Running at a surplus" : "Running at a deficit");

        int problems = Delta("lwbs", stats.LeftWithoutBeingSeen) + Delta("transfers", stats.TransferredOut);
        int seen = Math.Max(1, M.Finished + problems);
        Add("capacity", "Capacity", 100 - 300.0 * problems / seen, problems == 0 ? "Nobody turned away this month" : $"{problems} left unseen or transferred out this month");

        int rttN = M.RttStops, rttOk = M.RttWithin;
        if (rttN < 10 && last != null && last.Targets.FirstOrDefault(x => x.Id == "rtt") is { Measured: true } r)
        {
            rttN += 10;
            rttOk += (int)Math.Round(r.Value * 10);
        }
        Add("waiting_lists", "Outpatient waiting lists", rttN == 0 ? 75 : 100.0 * rttOk / rttN, rttN == 0 ? "No clinic patients yet" : $"{(double)rttOk / rttN:P0} seen within the target wait");
        return list;
    }

    public double ReputationTarget()
    {
        var f = ReputationFactors();
        double total = f.Sum(x => x.Weight);
        return total <= 0 ? 50 : f.Sum(x => x.Score * x.Weight) / total;
    }

    /// <summary>Every hour, reputation moves part of the way towards what the factors say it should be.</summary>
    public void UpdateHour()
    {
        double target = ReputationTarget();
        _sim.State.Reputation = Math.Clamp(_sim.State.Reputation + (target - _sim.State.Reputation) * Cfg.ReputationPullPerHour, 0, 100);
    }
}
