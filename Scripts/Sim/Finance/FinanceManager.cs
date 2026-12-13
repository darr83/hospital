using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Finance;

public static class FinanceCategory
{
    public const string Construction = "Construction";
    public const string Equipment = "Equipment purchases";
    public const string Salaries = "Staff salaries";
    public const string Agency = "Agency and locum staff";
    public const string Recruitment = "Recruitment and retention";
    public const string Wellbeing = "Staff wellbeing programme";
    public const string Maintenance = "Equipment maintenance";
    public const string Utilities = "Utilities";
    public const string Supplies = "Medication and supplies";
    public const string Refunds = "Refunds";
    public const string BlockGrant = "NHS block contract";
    public const string EmergencyActivity = "Emergency activity funding";
    public const string Retail = "Café and vending sales";
    public const string Medicines = "Medicines (wholesale)";
    public const string PrescriptionCharges = "Prescription charges";
    public const string InpatientActivity = "Inpatient activity funding";
    public const string SurgicalActivity = "Surgical activity funding";
    public const string CriticalCare = "Critical care funding";
    public const string OutpatientActivity = "Outpatient activity funding";
    public const string MortuaryFees = "Mortuary and bereavement fees";
    public const string QualityPayment = "NHS quality payments";
    public const string ContractFines = "NHS contract fines";
    public const string Interest = "Interest";
    public const string LoanReceived = "NHS England loans received";
    public const string LoanRepayment = "Loan repayments";
    public const string MaternityActivity = "Maternity and neonatal funding";

    /// <summary>One-off spending on buildings and equipment, kept apart from running costs in profitability.</summary>
    public static bool IsCapital(string category) => category is Construction or Equipment or Refunds or LoanReceived or LoanRepayment;
}

public sealed class DayRecord
{
    public int Day { get; set; }
    public Dictionary<string, double> Income { get; set; } = new();
    public Dictionary<string, double> Expenses { get; set; } = new();
    /// <summary>Running income and costs by department id ("" for hospital-wide). Capital spending is not included.</summary>
    public Dictionary<string, double> IncomeByDept { get; set; } = new();
    public Dictionary<string, double> ExpensesByDept { get; set; } = new();
    /// <summary>Salaries by staff role id, for the staffing cost breakdown.</summary>
    public Dictionary<string, double> SalariesByRole { get; set; } = new();
    public double TotalIncome => Income.Values.Sum();
    public double TotalExpenses => Expenses.Values.Sum();
    public double RunningIncome => Income.Where(kv => !FinanceCategory.IsCapital(kv.Key)).Sum(kv => kv.Value);
    public double RunningExpenses => Expenses.Where(kv => !FinanceCategory.IsCapital(kv.Key)).Sum(kv => kv.Value);
}

public sealed class FinanceState
{
    public double Balance { get; set; }
    public DayRecord Today { get; set; } = new() { Day = 1 };
    public List<DayRecord> History { get; set; } = new();
    /// <summary>Income lost on repeat attendances after a misdiagnosis, which are not paid for.</summary>
    public double UnpaidRepeatAttendances { get; set; }
    /// <summary>Income lost on patients transferred out for want of a test.</summary>
    public double LostToTransfers { get; set; }
}

/// <summary>The only place money changes hands, so every pound is categorised for the finance screens.</summary>
public sealed class FinanceManager
{
    private readonly Simulation _sim;
    private FinanceState State => _sim.State.Finance;

    public FinanceManager(Simulation sim) => _sim = sim;

    public double Balance => State.Balance;
    public bool CanAfford(double amount) => State.Balance >= amount;

    public void Spend(string category, double amount, string departmentId = "")
    {
        if (amount <= 0) return;
        State.Balance -= amount;
        var t = State.Today;
        t.Expenses[category] = t.Expenses.GetValueOrDefault(category) + amount;
        if (!FinanceCategory.IsCapital(category)) t.ExpensesByDept[departmentId] = t.ExpensesByDept.GetValueOrDefault(departmentId) + amount;
        _sim.Events.Publish(new MoneyChangedEvent(State.Balance));
    }

    public void Earn(string category, double amount, string departmentId = "")
    {
        if (amount <= 0) return;
        State.Balance += amount;
        var t = State.Today;
        t.Income[category] = t.Income.GetValueOrDefault(category) + amount;
        if (!FinanceCategory.IsCapital(category)) t.IncomeByDept[departmentId] = t.IncomeByDept.GetValueOrDefault(departmentId) + amount;
        _sim.Events.Publish(new MoneyChangedEvent(State.Balance));
    }

    /// <summary>
    /// Moves a running cost from one department's accounts to another's without any cash changing hands, such as
    /// the Pharmacy recharging A&amp;E for the medicines it uses.
    /// </summary>
    public void Recharge(double amount, string fromDepartmentId, string toDepartmentId)
    {
        if (amount <= 0 || fromDepartmentId == toDepartmentId) return;
        var t = State.Today;
        t.ExpensesByDept[fromDepartmentId] = t.ExpensesByDept.GetValueOrDefault(fromDepartmentId) - amount;
        t.ExpensesByDept[toDepartmentId] = t.ExpensesByDept.GetValueOrDefault(toDepartmentId) + amount;
    }

    /// <summary>The department a member of staff's pay is charged to: their own, or hospital-wide.</summary>
    public string CostCentre(StaffMember s)
    {
        if (s.DepartmentId != "") return s.DepartmentId;
        var role = _sim.Db.Roles[s.RoleId];
        return role.Departments.Count == 1 && role.Departments[0] != "*" ? role.Departments[0] : "";
    }

    private string RoomDept(int roomId) => _sim.RoomById(roomId) is { } r ? _sim.Db.Rooms[r.DefId].DepartmentId : "";

    /// <summary>Daily running costs, charged as the day ends.</summary>
    public double DailySalaryBill => _sim.State.Staff.Sum(s => s.Salary / 365.0);

    public double DailyMaintenanceBill => _sim.State.Furniture.Sum(f =>
        _sim.Db.Furniture[f.DefId].MaintenancePerDay * _sim.Db.QualityOrDefault(f.Quality).MaintenanceMultiplier);

    public double DailyUtilityBill => _sim.State.Rooms
        .Where(r => r.Status != RoomStatus.UnderConstruction)
        .Sum(r => r.W * r.H * _sim.Db.Settings.UtilityCostPerTilePerDay);

    public void EndOfDay(int dayJustEnded)
    {
        foreach (var s in _sim.State.Staff.Where(s => !s.Agency))
        {
            double pay = s.Salary / 365.0;
            Spend(FinanceCategory.Salaries, pay, CostCentre(s));
            State.Today.SalariesByRole[s.RoleId] = State.Today.SalariesByRole.GetValueOrDefault(s.RoleId) + pay;
        }
        foreach (var f in _sim.State.Furniture)
            Spend(FinanceCategory.Maintenance, _sim.Db.Furniture[f.DefId].MaintenancePerDay * _sim.Db.QualityOrDefault(f.Quality).MaintenanceMultiplier, RoomDept(f.RoomId));
        foreach (var r in _sim.State.Rooms.Where(r => r.Status != RoomStatus.UnderConstruction))
            Spend(FinanceCategory.Utilities, r.W * r.H * _sim.Db.Settings.UtilityCostPerTilePerDay, _sim.Db.Rooms[r.DefId].DepartmentId);

        State.Today.Day = dayJustEnded;
        State.History.Add(State.Today);
        if (State.History.Count > 120) State.History.RemoveAt(0);
        State.Today = new DayRecord { Day = dayJustEnded + 1 };
    }
}

/// <summary>Running profit and loss for one department over a period.</summary>
public sealed record DepartmentAccount(string DepartmentId, string Name, double Income, double Costs)
{
    public double Net => Income - Costs;
}

/// <summary>
/// The Finance Office's analysis: department profitability, revenue and staffing breakdowns, a forecast and
/// plain-English advice. Pure reads of the accounts, so it can be shown or tested anywhere.
/// </summary>
public sealed class FinanceAnalyst
{
    private readonly Simulation _sim;
    public FinanceAnalyst(Simulation sim) => _sim = sim;

    private FinanceState F => _sim.State.Finance;

    /// <summary>The last N completed days, most recent last.</summary>
    public List<DayRecord> LastDays(int n) => F.History.Skip(Math.Max(0, F.History.Count - n)).ToList();

    public string DepartmentName(string id) => id == "" ? "Hospital-wide" : _sim.Db.Departments.TryGetValue(id, out var d) ? d.Name : id;

    public List<DepartmentAccount> Profitability(int days)
    {
        var records = LastDays(days);
        var ids = records.SelectMany(r => r.IncomeByDept.Keys.Concat(r.ExpensesByDept.Keys)).Distinct().ToList();
        return ids.Select(id => new DepartmentAccount(id, DepartmentName(id),
                records.Sum(r => r.IncomeByDept.GetValueOrDefault(id)), records.Sum(r => r.ExpensesByDept.GetValueOrDefault(id))))
            .OrderByDescending(a => a.Net).ToList();
    }

    public List<(string Category, double Amount)> Revenue(int days) => LastDays(days).SelectMany(r => r.Income)
        .Where(kv => !FinanceCategory.IsCapital(kv.Key)).GroupBy(kv => kv.Key)
        .Select(g => (g.Key, g.Sum(kv => kv.Value))).OrderByDescending(x => x.Item2).ToList();

    public List<(string Category, double Amount)> Costs(int days) => LastDays(days).SelectMany(r => r.Expenses)
        .GroupBy(kv => kv.Key).Select(g => (g.Key, g.Sum(kv => kv.Value))).OrderByDescending(x => x.Item2).ToList();

    /// <summary>Annual pay bill by role, from the current workforce.</summary>
    public List<(string Role, int Count, double AnnualCost)> StaffCosts() => _sim.State.Staff.GroupBy(s => s.RoleId)
        .Select(g => (_sim.Db.Roles[g.Key].Name, g.Count(), g.Sum(s => s.Salary))).OrderByDescending(x => x.Item3).ToList();

    /// <summary>Average running net per day (income less running costs), from recent days or today's bills if none yet.</summary>
    public double AverageDailyNet(int days = 7)
    {
        var records = LastDays(days);
        if (records.Count > 0) return records.Average(r => r.RunningIncome - r.RunningExpenses);
        double bills = _sim.Finance.DailySalaryBill + _sim.Finance.DailyMaintenanceBill + _sim.Finance.DailyUtilityBill;
        return F.Today.RunningIncome + _sim.Contract.DailyBlock - bills;
    }

    /// <summary>Projected balance at the end of each of the next N days, at the recent rate.</summary>
    public List<double> Forecast(int days)
    {
        double rate = AverageDailyNet();
        return Enumerable.Range(1, days).Select(d => F.Balance + rate * d).ToList();
    }

    public List<string> Advice()
    {
        var tips = new List<string>();
        var week = LastDays(7);
        if (week.Count == 0)
        {
            tips.Add("Advice improves once a full day of accounts has closed at midnight.");
        }
        double rate = AverageDailyNet();
        if (rate < 0)
        {
            int runway = rate < 0 ? (int)(F.Balance / -rate) : int.MaxValue;
            tips.Add($"The hospital is losing about {Money(-rate)} a day on running costs. At this rate the money lasts about {runway} days.");
        }
        foreach (var a in Profitability(7).Where(a => a.Net < 0 && a.DepartmentId is not ("" or "shared")))
            tips.Add($"{a.Name} ran at a loss of {Money(-a.Net)} over the last {week.Count} days. Check for idle staff or rooms that cost more than they earn.");

        var shared = Profitability(7).FirstOrDefault(a => a.DepartmentId == "shared");
        if (shared != null && week.Count > 0 && -shared.Net / week.Count > 1500)
            tips.Add($"Shared Facilities cost {Money(-shared.Net / week.Count)} a day. They are meant to cost money, as they keep patients and staff happy, but check for empty offices or spare catering staff.");

        double income = week.Sum(r => r.RunningIncome);
        double salaries = week.Sum(r => r.Expenses.GetValueOrDefault(FinanceCategory.Salaries));
        if (income > 0 && salaries / income > 0.75)
            tips.Add($"Salaries take {salaries / income:P0} of income. More patients through the door, or a leaner rota, would help.");

        int unassigned = _sim.State.Staff.Count(_sim.Assignment.IsUnassigned);
        if (unassigned > 0)
            tips.Add($"{unassigned} staff are unassigned: they are paid {Money(_sim.State.Staff.Where(_sim.Assignment.IsUnassigned).Sum(s => s.Salary) / 365)} a day but do no work.");

        var idleRooms = _sim.State.Rooms.Where(r => !_sim.Db.Rooms[r.DefId].IsCorridor && r.Status is RoomStatus.AwaitingEquipment or RoomStatus.AwaitingStaff).ToList();
        if (idleRooms.Count > 0)
            tips.Add($"{idleRooms.Count} rooms are built but not working ({string.Join(", ", idleRooms.Take(3).Select(r => _sim.Db.Rooms[r.DefId].Name))}). They still pay utilities.");

        if (F.LostToTransfers > 0)
            tips.Add($"Transfers to other hospitals have cost {Money(F.LostToTransfers)} in lost tariff. Diagnostics such as Radiology will keep those patients.");
        if (F.UnpaidRepeatAttendances > 0)
            tips.Add($"Return visits after a misdiagnosis are not paid twice: {Money(F.UnpaidRepeatAttendances)} so far. A higher certainty threshold reduces them.");
        int lwbs = _sim.State.Stats.LeftWithoutBeingSeen;
        if (lwbs > 0)
            tips.Add($"{lwbs} patients left without being seen, taking their tariff with them. Faster triage and more cubicles help.");

        if (_sim.Departments.IsUnlocked("shared") && !_sim.RoomsWithFunction("cafe", false).Any()
            && !_sim.State.Furniture.Any(f => _sim.Db.Furniture[f.DefId].Tags.Contains("vending")))
            tips.Add("A café or vending machines would earn a little from waiting patients and cheer them up.");

        double maint = week.Sum(r => r.Expenses.GetValueOrDefault(FinanceCategory.Maintenance));
        if (income > 0 && maint / income > 0.1)
            tips.Add($"Equipment upkeep is {maint / income:P0} of income. Advanced-quality items cost more to maintain.");

        if (tips.Count == 0) tips.Add("The books look healthy. Keep waits short: every patient treated brings in tariff income.");
        return tips;
    }

    private static string Money(double v) => "£" + Math.Round(v).ToString("N0");
}
