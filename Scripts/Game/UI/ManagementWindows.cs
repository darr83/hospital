using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Finance;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>Department checklists (what each needs to operate) and the clinical policy the player sets.</summary>
public partial class DepartmentsWindow : GameWindow
{
    private readonly Simulation _sim;
    private readonly RichTextLabel _text = Ui.Rich(480);
    private readonly Label _thresholdLabel = Ui.Label("");

    public DepartmentsWindow(Simulation sim) : base("Departments", new Vector2(1000, 620))
    {
        _sim = sim;
        var split = Ui.HBox(12);
        split.SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.AddChild(split);
        split.AddChild(_text);

        var right = Ui.VBox(8);
        right.CustomMinimumSize = new Vector2(380, 0);
        split.AddChild(right);
        right.AddChild(Ui.Label("A&E clinical policy", 17));
        right.AddChild(Ui.Label("Staff make the clinical decisions. You decide how careful they are.", 13, Ui.Muted, wrap: true));

        var policy = sim.Clinical.Policy("ae");
        right.AddChild(_thresholdLabel);
        var slider = new HSlider { MinValue = 50, MaxValue = 95, Step = 5, Value = policy.CertaintyThreshold * 100, FocusMode = FocusModeEnum.None };
        slider.ValueChanged += value =>
        {
            policy.CertaintyThreshold = value / 100.0;
            UpdateThresholdLabel();
        };
        right.AddChild(slider);
        right.AddChild(Ui.Label("Higher: more tests, longer waits, fewer wrong diagnoses. Lower: faster and cheaper, but more patients come back. Very unwell patients are always treated on 20 points less.", 13, Ui.Muted, wrap: true));

        var transfers = new CheckBox { Text = "Allow transfers to another hospital", ButtonPressed = policy.AllowTransfers, FocusMode = FocusModeEnum.None };
        transfers.Toggled += on => policy.AllowTransfers = on;
        right.AddChild(transfers);
        right.AddChild(Ui.Label("When a needed test is not available here, the doctor may send a stable patient elsewhere (lost income, small reputation cost) instead of treating on a best guess.", 13, Ui.Muted, wrap: true));

        right.AddChild(Ui.Label("Tests doctors may order", 15));
        foreach (var test in sim.Db.Tests.Values.Where(t => sim.Clinical.IsOrderable(t) && sim.State.UnlockedDepartments.Contains(t.Unlock)))
        {
            string id = test.Id;
            var box = new CheckBox { Text = $"{test.Name} ({Ui.Money(test.Cost)})", ButtonPressed = !policy.DisallowedTests.Contains(id), FocusMode = FocusModeEnum.None };
            box.Toggled += on =>
            {
                if (on) policy.DisallowedTests.Remove(id);
                else if (!policy.DisallowedTests.Contains(id)) policy.DisallowedTests.Add(id);
            };
            right.AddChild(box);
        }
        UpdateThresholdLabel();
        Refresh();
    }

    private void UpdateThresholdLabel() =>
        _thresholdLabel.Text = $"Certainty needed before diagnosing: {_sim.Clinical.Policy("ae").CertaintyThreshold * 100:F0}%";

    public override void Refresh()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var dept in _sim.Db.Departments.Values.OrderBy(d => d.Stage).ThenBy(d => d.Name))
        {
            var report = _sim.Departments.Evaluate(dept.Id);
            string state = !report.Unlocked ? $"[color={Ui.Hex(Ui.Muted)}]Locked[/color]"
                : report.Operational ? $"[color={Ui.Hex(Ui.Good)}]Operational[/color]" : $"[color={Ui.Hex(Ui.Warn)}]Not operational yet[/color]";
            sb.Append($"[font_size=18][b]{dept.Name}[/b][/font_size]   {state}\n");
            sb.Append($"[color={Ui.Hex(Ui.Muted)}]{dept.Description}[/color]\n");
            if (!report.Unlocked)
            {
                if (dept.UnlockRequirements.Count > 0) sb.Append("Unlocks after: " + string.Join(", ", dept.UnlockRequirements) + "\n");
                sb.Append('\n');
                continue;
            }
            foreach (var item in report.Items) sb.Append($"{Ui.Tick(item.Ok)} {item.Text}\n");
            sb.Append($"Running cost: {Ui.Money(dept.OperatingCostPerDay)}/day\n\n");
        }
        var st = _sim.State.Stats;
        sb.Append($"[b]Today[/b]: {st.ArrivalsToday} arrivals, {st.TreatedToday} completed care. Demand ×{_sim.Arrivals.DemandMultiplier:0.00} from reputation.\n");
        string text = sb.ToString();
        if (_text.Text != text) _text.Text = text;
    }
}

/// <summary>Money in and out: today so far, the running daily bills and the last week of accounts.</summary>
public partial class FinanceWindow : GameWindow
{
    private readonly Simulation _sim;
    private readonly RichTextLabel _text = Ui.Rich(500);

    public FinanceWindow(Simulation sim) : base("Finance", new Vector2(820, 600))
    {
        _sim = sim;
        Body.AddChild(_text);
        Refresh();
    }

    public override void Refresh()
    {
        var f = _sim.State.Finance;
        var sb = new System.Text.StringBuilder();
        sb.Append($"[font_size=20]Balance: [b][color={Ui.Hex(f.Balance < 0 ? Ui.Bad : Ui.Good)}]{Ui.Money(f.Balance)}[/color][/b][/font_size]\n\n");

        sb.Append($"[b]Today so far (day {_sim.Clock.Day})[/b]\n[table=2]");
        foreach (var (category, amount) in f.Today.Income.OrderByDescending(p => p.Value))
            sb.Append($"[cell]{category}[/cell][cell]   [color={Ui.Hex(Ui.Good)}]+{Ui.Money(amount)}[/color][/cell]");
        foreach (var (category, amount) in f.Today.Expenses.OrderByDescending(p => p.Value))
            sb.Append($"[cell]{category}[/cell][cell]   [color={Ui.Hex(Ui.Bad)}]-{Ui.Money(amount)}[/color][/cell]");
        double net = f.Today.TotalIncome - f.Today.TotalExpenses;
        sb.Append($"[cell][b]Net[/b][/cell][cell]   [b]{(net >= 0 ? "+" : "")}{Ui.Money(net)}[/b][/cell][/table]\n\n");

        sb.Append("[b]Bills charged at midnight[/b]\n[table=2]");
        sb.Append($"[cell]{FinanceCategory.Salaries}[/cell][cell]   {Ui.Money(_sim.Finance.DailySalaryBill)}[/cell]");
        sb.Append($"[cell]{FinanceCategory.Maintenance}[/cell][cell]   {Ui.Money(_sim.Finance.DailyMaintenanceBill)}[/cell]");
        sb.Append($"[cell]{FinanceCategory.Utilities}[/cell][cell]   {Ui.Money(_sim.Finance.DailyUtilityBill)}[/cell]");
        sb.Append($"[cell]{FinanceCategory.BlockGrant} (income)[/cell][cell]   {Ui.Money(_sim.Db.Settings.DailyBlockGrant)}[/cell][/table]\n\n");

        sb.Append($"Income lost to return visits (not paid twice): {Ui.Money(f.UnpaidRepeatAttendances)}\n");
        sb.Append($"Income lost to transfers out: {Ui.Money(f.LostToTransfers)}\n\n");

        sb.Append("[b]Previous days[/b]\n");
        if (f.History.Count == 0) sb.Append($"[color={Ui.Hex(Ui.Muted)}]The first day's accounts appear at midnight.[/color]\n");
        else
        {
            sb.Append("[table=4][cell][b]Day[/b][/cell][cell][b]   Income[/b][/cell][cell][b]   Costs[/b][/cell][cell][b]   Net[/b][/cell]");
            foreach (var day in Enumerable.Reverse(f.History).Take(10))
            {
                double dayNet = day.TotalIncome - day.TotalExpenses;
                sb.Append($"[cell]{day.Day}[/cell][cell]   {Ui.Money(day.TotalIncome)}[/cell][cell]   {Ui.Money(day.TotalExpenses)}[/cell]" +
                          $"[cell]   [color={Ui.Hex(dayNet >= 0 ? Ui.Good : Ui.Bad)}]{(dayNet >= 0 ? "+" : "")}{Ui.Money(dayNet)}[/color][/cell]");
            }
            sb.Append("[/table]");
        }
        string text = sb.ToString();
        if (_text.Text != text) _text.Text = text;
    }
}
