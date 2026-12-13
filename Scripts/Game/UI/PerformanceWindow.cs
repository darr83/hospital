using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Management;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// How the hospital is doing: the NHS standards and a CQC-style rating for the month so far, what drives its
/// reputation, and the monthly board reports.
/// </summary>
public partial class PerformanceWindow : GameWindow
{
    private readonly Simulation _sim;
    private readonly RichTextLabel _text = Ui.Rich(500);
    private readonly Dictionary<string, Button> _tabs = new();
    private string _tab = "month";
    private int _report = -1;

    private static readonly (string Id, string Name, string Tip)[] Tabs =
    {
        ("month", "This month", "NHS standards and the rating so far this month"),
        ("reputation", "Reputation", "What the public and GPs think, and why"),
        ("board", "Board reports", "The report for each closed month"),
    };

    public PerformanceWindow(Simulation sim) : base("Performance", new Vector2(920, 640))
    {
        _sim = sim;
        var bar = Ui.HBox(6);
        foreach (var (id, name, tip) in Tabs)
        {
            string tab = id;
            var b = Ui.Button(name, () => ShowTab(tab), tip);
            b.ToggleMode = true;
            _tabs[id] = b;
            bar.AddChild(b);
        }
        Body.AddChild(bar);
        Body.AddChild(_text);
        _text.MetaClicked += meta =>
        {
            if (int.TryParse(meta.AsString(), out int i)) _report = i;
            Refresh();
        };
        ShowTab("month");
    }

    public void ShowReport(int index) { _report = index; ShowTab("board"); }

    public void ShowTab(string id)
    {
        _tab = id;
        foreach (var (key, b) in _tabs) b.SetPressedNoSignal(key == id);
        Refresh();
    }

    public override void Refresh()
    {
        var sb = new System.Text.StringBuilder();
        switch (_tab)
        {
            case "month": Month(sb); break;
            case "reputation": Reputation(sb); break;
            case "board": Board(sb); break;
        }
        string text = sb.ToString();
        if (_text.Text != text) _text.Text = text;
    }

    public static Color RatingColor(string rating) => rating switch
    {
        "Outstanding" => new Color("#5e2d91"),
        "Good" => Ui.Good,
        "Requires improvement" => Ui.Warn,
        _ => Ui.Bad
    };

    private static string Rated(string rating) => $"[color={Ui.Hex(RatingColor(rating))}][b]{rating}[/b][/color]";

    private void Month(System.Text.StringBuilder sb)
    {
        var c = _sim.Contract;
        var st = _sim.State.Contract;
        var (scores, rating) = c.RatingSoFar();
        sb.Append($"[font_size=18][b]Month {st.Month}[/b][/font_size]   day {c.DayOfMonth} of {_sim.Db.Contract.DaysPerMonth}.   Rating so far: {Rated(rating)}");
        if (st.Rating != "") sb.Append($"   (last month: {Rated(st.Rating)})");
        sb.Append("\n\n[b]NHS standards[/b]\n[table=4]");
        foreach (var t in c.CurrentResults())
        {
            string status = !t.Measured ? $"[color={Ui.Hex(Ui.Muted)}]too early to judge[/color]"
                : t.Met ? $"[color={Ui.Hex(Ui.Good)}]met[/color]" : $"[color={Ui.Hex(Ui.Bad)}]missed[/color]";
            double frac = t.Id == "mortality" ? Math.Clamp(1 - t.Value / 10, 0, 1) : t.Value;
            sb.Append($"[cell]{t.Name}[/cell][cell]   {(t.Measured ? Ui.Bar(frac, t.Met ? Ui.Good : Ui.Bad, 16) + " " + NhsContractSystem.Format(t) : "-")}[/cell][cell]   target {NhsContractSystem.FormatTarget(t)}[/cell][cell]   {status}[/cell]");
        }
        sb.Append("[/table]\n\n[b]Care Quality Commission domains[/b]\n[table=3]");
        foreach (var d in NhsContractSystem.Domains)
        {
            double s = scores[d];
            string r = d == "Well-led" && st.SpecialMeasures ? "Inadequate" : NhsContractSystem.RatingFor(s);
            sb.Append($"[cell]{d}[/cell][cell]   {Ui.Bar(s / 100, RatingColor(r), 20)} {s:0}[/cell][cell]   {Rated(r)}[/cell]");
        }
        sb.Append("[/table]\n");
        sb.Append($"[color={Ui.Hex(Ui.Muted)}]Safe: deaths, staffing gaps, cleanliness and 12-hour waits. Effective: diagnoses right first time and return visits. Caring: the Friends and Family Test and complaints. Responsive: the 4-hour and referral standards and patients leaving unseen. Well-led: finances, budgets and staff morale.[/color]\n\n");
        var m = st.Current;
        sb.Append($"This month: {m.Finished} patients left, {m.Deaths} died, {m.AeAttendances} A&E attendances, {m.RttStops} referrals treated. Reputation {_sim.State.Reputation:0}.\n");
    }

    private void Reputation(System.Text.StringBuilder sb)
    {
        var factors = _sim.Contract.ReputationFactors();
        double target = _sim.Contract.ReputationTarget();
        double rep = _sim.State.Reputation;
        sb.Append($"[font_size=18][b]Reputation {rep:0}[/b][/font_size]   heading towards {target:0} ");
        sb.Append(Math.Abs(target - rep) < 1 ? "(steady)" : target > rep ? $"[color={Ui.Hex(Ui.Good)}](rising)[/color]" : $"[color={Ui.Hex(Ui.Bad)}](falling)[/color]");
        sb.Append("\n\n[color=" + Ui.Hex(Ui.Muted) + "]Reputation moves a little every hour towards the weighted score below. Deaths, complaints and transfers also knock it down straight away. Higher reputation brings more patients and GP referrals, and unlocks new departments.[/color]\n\n");
        double total = factors.Sum(f => f.Weight);
        sb.Append("[table=4][cell][b]Factor[/b][/cell][cell][b]   Score[/b][/cell][cell][b]   Weight[/b][/cell][cell][b]   Why[/b][/cell]");
        foreach (var f in factors.OrderByDescending(f => f.Weight))
        {
            var col = f.Score >= 75 ? Ui.Good : f.Score >= 50 ? Ui.Warn : Ui.Bad;
            sb.Append($"[cell]{f.Name}[/cell][cell]   {Ui.Bar(f.Score / 100, col, 14)} {f.Score:0}[/cell][cell]   {f.Weight / total:P0}[/cell][cell]   {f.Detail}[/cell]");
        }
        sb.Append("[/table]\n\n");
        var weakest = factors.OrderBy(f => f.Score).First();
        sb.Append($"Biggest drag: [b]{weakest.Name}[/b] ({weakest.Score:0}). {Hint(weakest.Id)}\n");
        sb.Append($"Patient demand is running at {_sim.Arrivals.DemandMultiplier:P0} of normal because of reputation.\n");
    }

    private static string Hint(string id) => id switch
    {
        "satisfaction" => "Shorter waits, a café, toilets and clean rooms all lift satisfaction.",
        "waits" => "More cubicles, doctors and nurses in A&E, and ward beds so admitted patients can leave A&E.",
        "outcomes" => "Diagnostics and a higher certainty threshold reduce wrong diagnoses; enough staff stops patients deteriorating.",
        "cleanliness" => "Hire more cleaners.",
        "morale" => "A staff room, fair pay, manageable workloads and an HR office.",
        "departments" => "Open the departments you have unlocked.",
        "finance" => "Get back into surplus: see the Finance screen's advice.",
        "capacity" => "Patients are leaving unseen or being transferred: add beds, cubicles and diagnostics.",
        "waiting_lists" => "More clinic rooms and clinicians to see referrals sooner.",
        _ => ""
    };

    private void Board(System.Text.StringBuilder sb)
    {
        var reports = _sim.State.Contract.Reports;
        if (reports.Count == 0)
        {
            sb.Append($"[font_size=18][b]Board reports[/b][/font_size]\n\nThe first board report is written at the end of month 1 (day {_sim.State.Contract.MonthFirstDay + _sim.Db.Contract.DaysPerMonth - 1}).");
            return;
        }
        if (_report < 0 || _report >= reports.Count) _report = reports.Count - 1;
        var r = reports[_report];
        sb.Append($"[font_size=18][b]Board report: month {r.Month}[/b][/font_size]   days {r.FirstDay} to {r.LastDay}.   Rating: {Rated(r.Rating)}\n");
        sb.Append("Other months: " + string.Join("  ", reports.Select((x, i) => i == _report ? $"[b]{x.Month}[/b]" : $"[url={i}][color={Ui.Hex(Ui.Accent)}]{x.Month}[/color][/url]")) + "\n\n");
        foreach (var h in r.Highlights) sb.Append($"•  {h}\n");
        sb.Append("\n[b]Finance[/b]\n[table=2]");
        sb.Append($"[cell]Opening balance[/cell][cell]   {Ui.Money(r.OpeningBalance)}[/cell]");
        sb.Append($"[cell]Running income (of which block {Ui.Money(r.BlockPaid)})[/cell][cell]   {Ui.Money(r.Income)}[/cell]");
        sb.Append($"[cell]Running costs[/cell][cell]   {Ui.Money(r.RunningCosts)}[/cell]");
        sb.Append($"[cell]Building and equipment[/cell][cell]   {Ui.Money(r.Capital)}[/cell]");
        sb.Append($"[cell]Quality payment earned[/cell][cell]   {Ui.Money(r.QualityPayment)}[/cell]");
        sb.Append($"[cell]Fines[/cell][cell]   {Ui.Money(r.Fines)}[/cell]");
        sb.Append($"[cell]Closing balance[/cell][cell]   {Ui.Money(r.ClosingBalance)}[/cell][/table]\n\n");
        sb.Append("[b]NHS standards[/b]\n[table=3]");
        foreach (var t in r.Targets)
            sb.Append($"[cell]{t.Name}[/cell][cell]   {(t.Measured ? NhsContractSystem.Format(t) : "-")} (target {NhsContractSystem.FormatTarget(t)})[/cell][cell]   {(!t.Measured ? "not measured" : t.Met ? $"[color={Ui.Hex(Ui.Good)}]met, {Ui.Money(t.Payment)}[/color]" : $"[color={Ui.Hex(Ui.Bad)}]missed[/color]")}[/cell]");
        sb.Append("[/table]\n\n[b]Rating by domain[/b]\n");
        sb.Append(string.Join("   ", NhsContractSystem.Domains.Select(d => $"{d}: {Rated(r.DomainRatings.GetValueOrDefault(d, "Good"))} ({r.Domains.GetValueOrDefault(d):0})")) + "\n\n");
        if (r.Budgets.Count > 0)
        {
            sb.Append("[b]Department budgets[/b]\n[table=4][cell][b]Department[/b][/cell][cell][b]   Budget[/b][/cell][cell][b]   Spent[/b][/cell][cell][b]   Income[/b][/cell]");
            foreach (var b in r.Budgets.Take(14))
                sb.Append($"[cell]{b.Name}[/cell][cell]   {(b.Budget > 0 ? Ui.Money(b.Budget) : "-")}[/cell][cell]   {(b.Budget > 0 && b.Actual > b.Budget ? $"[color={Ui.Hex(Ui.Bad)}]{Ui.Money(b.Actual)}[/color]" : Ui.Money(b.Actual))}[/cell][cell]   {Ui.Money(b.Income)}[/cell]");
            sb.Append("[/table]\n\n");
        }
        sb.Append($"[b]Activity and people[/b]: {r.Finished} patients left, {r.Deaths} died, {r.LeftWithoutBeingSeen} left unseen, {r.TransferredOut} transferred out, {r.Complaints} complaints. {r.Staff} staff, average morale {r.AverageMorale:0}. Reputation at month end {r.Reputation:0}.\n");
    }
}
