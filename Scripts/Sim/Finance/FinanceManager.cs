using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Finance;

public static class FinanceCategory
{
    public const string Construction = "Construction";
    public const string Equipment = "Equipment purchases";
    public const string Salaries = "Staff salaries";
    public const string Maintenance = "Equipment maintenance";
    public const string Utilities = "Utilities";
    public const string Supplies = "Medication and supplies";
    public const string Refunds = "Refunds";
    public const string BlockGrant = "NHS funding";
    public const string EmergencyActivity = "Emergency activity funding";
}

public sealed class DayRecord
{
    public int Day { get; set; }
    public Dictionary<string, double> Income { get; set; } = new();
    public Dictionary<string, double> Expenses { get; set; } = new();
    public double TotalIncome => Income.Values.Sum();
    public double TotalExpenses => Expenses.Values.Sum();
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

    public void Spend(string category, double amount)
    {
        if (amount <= 0) return;
        State.Balance -= amount;
        State.Today.Expenses[category] = State.Today.Expenses.GetValueOrDefault(category) + amount;
        _sim.Events.Publish(new MoneyChangedEvent(State.Balance));
    }

    public void Earn(string category, double amount)
    {
        if (amount <= 0) return;
        State.Balance += amount;
        State.Today.Income[category] = State.Today.Income.GetValueOrDefault(category) + amount;
        _sim.Events.Publish(new MoneyChangedEvent(State.Balance));
    }

    /// <summary>Daily running costs, charged as the day ends.</summary>
    public double DailySalaryBill => _sim.State.Staff.Sum(s => s.Salary / 365.0);

    public double DailyMaintenanceBill => _sim.State.Furniture.Sum(f =>
        _sim.Db.Furniture[f.DefId].MaintenancePerDay * _sim.Db.QualityOrDefault(f.Quality).MaintenanceMultiplier);

    public double DailyUtilityBill => _sim.State.Rooms
        .Where(r => r.Status != RoomStatus.UnderConstruction)
        .Sum(r => r.W * r.H * _sim.Db.Settings.UtilityCostPerTilePerDay);

    public void EndOfDay(int dayJustEnded)
    {
        Spend(FinanceCategory.Salaries, DailySalaryBill);
        Spend(FinanceCategory.Maintenance, DailyMaintenanceBill);
        Spend(FinanceCategory.Utilities, DailyUtilityBill);
        if (_sim.Departments.IsOperational("ae"))
            Earn(FinanceCategory.BlockGrant, _sim.Db.Settings.DailyBlockGrant);

        State.Today.Day = dayJustEnded;
        State.History.Add(State.Today);
        if (State.History.Count > 120) State.History.RemoveAt(0);
        State.Today = new DayRecord { Day = dayJustEnded + 1 };
    }
}
