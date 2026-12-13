using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Management;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// Every department with its status: locked ones show unlock milestones with progress, unlocked ones their
/// dependencies and operational checklist. The A&amp;E clinical policy sits on its own tab.
/// </summary>
public partial class DepartmentsWindow : GameWindow
{
    private readonly Simulation _sim;
    private readonly Tree _list;
    private readonly RichTextLabel _text = Ui.Rich(480);
    private readonly Label _thresholdLabel = Ui.Label("");
    private readonly VBoxContainer _overview = Ui.VBox(8), _policy = Ui.VBox(8);
    private readonly Button _overviewTab, _policyTab;
    private readonly List<string> _ids = new();
    private string _selected = "ae", _listSignature = "";

    public DepartmentsWindow(Simulation sim) : base("Departments", new Vector2(1180, 640))
    {
        _sim = sim;
        var tabs = Ui.HBox(6);
        _overviewTab = Ui.Button("Departments", () => ShowTab(false), "Unlocks, dependencies and what each department needs");
        _policyTab = Ui.Button("A&E clinical policy", () => ShowTab(true), "How careful doctors are and which tests they may order");
        _overviewTab.ToggleMode = _policyTab.ToggleMode = true;
        tabs.AddChild(_overviewTab);
        tabs.AddChild(_policyTab);
        Body.AddChild(tabs);

        // ---- overview: list on the left, details on the right
        _overview.SizeFlagsVertical = SizeFlags.ExpandFill;
        var split = Ui.HBox(12);
        split.SizeFlagsVertical = SizeFlags.ExpandFill;
        _overview.AddChild(split);
        _list = new Tree
        {
            Columns = 2, HideRoot = true, ColumnTitlesVisible = true, SelectMode = Tree.SelectModeEnum.Row,
            FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(430, 0), SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _list.SetColumnTitle(0, "Department");
        _list.SetColumnTitle(1, "Status");
        _list.SetColumnTitleAlignment(0, HorizontalAlignment.Left);
        _list.SetColumnTitleAlignment(1, HorizontalAlignment.Left);
        _list.SetColumnExpand(0, true);
        _list.SetColumnCustomMinimumWidth(1, 170);
        _list.SetColumnExpand(1, false);
        _list.ItemSelected += () =>
        {
            var item = _list.GetSelected();
            if (item == null) return;
            int i = (int)item.GetMetadata(0);
            if (i >= 0 && i < _ids.Count) { _selected = _ids[i]; RefreshDetail(); }
        };
        split.AddChild(_list);
        split.AddChild(_text);
        Body.AddChild(_overview);

        // ---- policy
        _policy.SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.AddChild(_policy);
        BuildPolicy(_policy);

        ShowTab(false);
        Refresh();
    }

    public void ShowTab(bool policy)
    {
        _overview.Visible = !policy;
        _policy.Visible = policy;
        _overviewTab.SetPressedNoSignal(!policy);
        _policyTab.SetPressedNoSignal(policy);
    }

    public void Select(string departmentId)
    {
        _selected = departmentId;
        _listSignature = "";
        ShowTab(false);
        Refresh();
    }

    private void BuildPolicy(VBoxContainer right)
    {
        right.AddChild(Ui.Label("A&E clinical policy", 17));
        right.AddChild(Ui.Label("Staff make the clinical decisions. You decide how careful they are.", 13, Ui.Muted, wrap: true));

        var policy = _sim.Clinical.Policy("ae");
        right.AddChild(_thresholdLabel);
        var slider = new HSlider { MinValue = 50, MaxValue = 95, Step = 5, Value = policy.CertaintyThreshold * 100, FocusMode = FocusModeEnum.None };
        slider.CustomMinimumSize = new Vector2(420, 0);
        slider.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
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
        foreach (var test in _sim.Db.Tests.Values.Where(t => _sim.Clinical.IsOrderable(t) && _sim.State.UnlockedDepartments.Contains(t.Unlock)))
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
    }

    private void UpdateThresholdLabel() =>
        _thresholdLabel.Text = $"Certainty needed before diagnosing: {_sim.Clinical.Policy("ae").CertaintyThreshold * 100:F0}%";

    private Color StatusColor(string id) => _sim.Departments.StatusText(id) switch
    {
        "Operational" => Ui.Good,
        "Locked" or "Coming in a later update" => Ui.Muted,
        _ => Ui.Warn
    };

    public override void Refresh()
    {
        var depts = _sim.Db.Departments.Values.OrderBy(d => d.Stage).ThenBy(d => d.Name).ToList();
        string sig = string.Join("|", depts.Select(d => d.Id + _sim.Departments.StatusText(d.Id))) + _selected;
        if (sig != _listSignature)
        {
            _listSignature = sig;
            _list.Clear();
            _ids.Clear();
            var root = _list.CreateItem();
            foreach (var d in depts)
            {
                var item = _list.CreateItem(root);
                item.SetText(0, $"{d.Stage}. {d.Name}");
                item.SetMetadata(0, _ids.Count);
                item.SetText(1, _sim.Departments.StatusText(d.Id));
                item.SetCustomColor(1, StatusColor(d.Id));
                if (d.Id == _selected) item.Select(0);
                _ids.Add(d.Id);
            }
        }
        RefreshDetail();
    }

    private void RefreshDetail()
    {
        if (!_sim.Db.Departments.TryGetValue(_selected, out var dept)) return;
        var report = _sim.Departments.Evaluate(dept.Id);
        var sb = new System.Text.StringBuilder();
        sb.Append($"[font_size=20][b]{dept.Name}[/b][/font_size]   [color={Ui.Hex(StatusColor(dept.Id))}]{_sim.Departments.StatusText(dept.Id)}[/color]\n");
        sb.Append($"[color={Ui.Hex(Ui.Muted)}]Stage {dept.Stage}. {dept.Description}[/color]\n\n");

        if (!report.Available)
            sb.Append($"[color={Ui.Hex(Ui.Warn)}]Its rooms and staff arrive in a later update of the game. You can already see what it will take to unlock.[/color]\n\n");

        if (report.Milestones.Count > 0)
        {
            sb.Append(report.Unlocked ? "[b]Unlocked[/b] after these milestones:\n" : "[b]To unlock[/b]\n");
            foreach (var m in report.Milestones)
            {
                string progress = m.Target > 1 ? $"  {Ui.Bar(m.Fraction, m.Met ? Ui.Good : Ui.Accent, 14)}  {Fmt(m.Current, m.Label)} / {Fmt(m.Target, m.Label)}" : "";
                sb.Append($"{Ui.Tick(m.Met)} {m.Label}{progress}\n");
            }
            sb.Append($"[color={Ui.Hex(Ui.Muted)}]Unlocking never builds anything: it makes the rooms available in the build bar.[/color]\n\n");
        }
        else if (dept.UnlockedAtStart) sb.Append("Available from the start.\n\n");

        if (report.Unlocked && report.Available)
        {
            sb.Append("[b]To be operational[/b]\n");
            foreach (var item in report.Items) sb.Append($"{Ui.Tick(item.Ok)} {item.Text}\n");
            var optional = dept.OptionalRooms.Where(r => _sim.Db.Rooms.ContainsKey(r) && !dept.RequiredRooms.Any(g => g.Contains(r))).ToList();
            if (optional.Count > 0)
            {
                sb.Append("\n[b]Optional rooms[/b]\n");
                foreach (var id in optional)
                {
                    int built = _sim.State.Rooms.Count(r => r.DefId == id);
                    sb.Append($"{(built > 0 ? Ui.Tick(true) : "·")} {_sim.Db.Rooms[id].Name}{(built > 1 ? $" ×{built}" : "")}\n");
                }
            }
            var accounts = _sim.FinanceAnalysis.Profitability(7).FirstOrDefault(a => a.DepartmentId == dept.Id);
            if (accounts != null)
                sb.Append($"\nLast week: income {Ui.Money(accounts.Income)}, running costs {Ui.Money(accounts.Costs)}, net [color={Ui.Hex(accounts.Net >= 0 ? Ui.Good : Ui.Bad)}]{Ui.Money(accounts.Net)}[/color]\n");
        }
        else if (dept.Dependencies.Count > 0)
        {
            sb.Append("[b]Depends on[/b]\n");
            foreach (var d in report.Dependencies) sb.Append($"{Ui.Tick(d.Ok)} {d.Text}\n");
        }

        if (dept.Id == "shared" && report.Unlocked)
        {
            sb.Append("\n[b]Facilities[/b]\n");
            foreach (var line in _sim.Amenities.Summary()) sb.Append(line + "\n");
            sb.Append($"HR office: {(_sim.Offices.HrActive ? "open" : "not open")}    Finance office: {(_sim.Offices.FinanceActive ? "open" : "not open")}\n");
        }
        if (dept.Id == "radiology" && report.Unlocked)
        {
            var st = _sim.State.Stats;
            sb.Append("\n[b]Imaging[/b]\n");
            foreach (var room in _sim.State.Rooms.Where(r => r.DefId.StartsWith("rad_")).OrderBy(r => r.DefId))
            {
                bool running = room.Status == BlueprintHospital.Sim.World.RoomStatus.Operational;
                sb.Append($"{Ui.Tick(running)} {_sim.Db.Rooms[room.DefId].Name}: {(running ? "running now" : "closed or not staffed")}\n");
            }
            sb.Append($"Scans done: {st.Scans}    Read without a radiologist: {st.ScansUnreported}\n");
            sb.Append($"[color={Ui.Hex(Ui.Muted)}]Scans read by A&E doctors when no radiologist is on are more often misread.[/color]\n");
        }
        if (dept.Id == "pharmacy" && report.Unlocked)
        {
            sb.Append("\n[b]Medicines[/b]\n");
            foreach (var line in _sim.Pharmacy.Summary()) sb.Append(line + "\n");
            var ward = _sim.Pharmacy.WardStock("ae");
            var store = _sim.State.Pharmacy.Store;
            sb.Append("\n[table=3][cell][b]Medicine[/b]   [/cell][cell][b]Dispensary[/b]   [/cell][cell][b]A&E ward[/b][/cell]");
            foreach (var m in _sim.Pharmacy.WardMedicines("ae"))
            {
                string name = _sim.Db.Medicines.TryGetValue(m, out var md) ? md.Name : m;
                int w = ward.GetValueOrDefault(m);
                string wc = w == 0 ? Ui.Hex(Ui.Bad) : w <= _sim.Pharmacy.Scaled(_sim.Db.Pharmacy.WardReorderLevel, m) ? Ui.Hex(Ui.Warn) : Ui.Hex(Ui.Good);
                sb.Append($"[cell]{name}   [/cell][cell]{store.GetValueOrDefault(m)}[/cell][cell][color={wc}]{w}[/color][/cell]");
            }
            sb.Append("[/table]\n");
        }
        if (dept.Id == "inpatient" && report.Unlocked)
        {
            sb.Append("\n[b]Beds[/b]\n");
            foreach (var line in _sim.Inpatient.Summary()) sb.Append(line + "\n");
            var beds = _sim.Inpatient.Beds();
            if (beds.Count > 0)
            {
                sb.Append("\n[table=4][cell][b]Bed[/b]   [/cell][cell][b]Patient[/b]   [/cell][cell][b]Diagnosis[/b]   [/cell][cell][b]Recovery[/b][/cell]");
                int n = 0;
                foreach (var b in beds.OrderBy(b => b.Room.Id).ThenBy(b => b.Bed.Id))
                {
                    n++;
                    string where = $"{_sim.Db.Rooms[b.Room.DefId].Name} {n}";
                    if (b.Patient == null) { sb.Append($"[cell]{where}   [/cell][cell][color={Ui.Hex(Ui.Good)}]free[/color][/cell][cell][/cell][cell][/cell]"); continue; }
                    var pt = b.Patient;
                    string dx = _sim.Db.Illnesses.TryGetValue(pt.DiagnosisIllnessId, out var ill) ? ill.Name : "";
                    string rec = b.Reserved ? "on the way up" : $"{Ui.Bar(pt.RecoveryProgress / 100.0, Ui.Good, 10)} {pt.RecoveryProgress:0}%";
                    sb.Append($"[cell]{where}   [/cell][cell]{pt.Name}   [/cell][cell]{dx}   [/cell][cell]{rec}[/cell]");
                }
                sb.Append("[/table]\n");
            }
        }
        if (dept.Id == "surgery" && report.Unlocked)
        {
            sb.Append("\n[b]Theatres[/b]\n");
            foreach (var line in _sim.Surgery.Summary()) sb.Append(line + "\n");
            foreach (var level in new[] { "icu", "hdu" })
            {
                var cc = _sim.Inpatient.Beds(level);
                if (cc.Count == 0) continue;
                sb.Append($"\n[b]{(level == "icu" ? "Intensive care (ICU)" : "High dependency (HDU)")}[/b]: {cc.Count(b => b.Patient == null)} of {cc.Count} beds free\n");
                foreach (var b in cc.Where(b => b.Patient != null))
                {
                    var pt = b.Patient!;
                    string dx = _sim.Db.Illnesses.TryGetValue(pt.DiagnosisIllnessId, out var ill) ? ill.Name : "";
                    var col = pt.Condition < 30 ? Ui.Bad : pt.Condition < 60 ? Ui.Warn : Ui.Good;
                    sb.Append($"   {pt.Name}, {dx}: {(b.Reserved ? "on the way" : $"{Ui.Bar(pt.Condition / 100.0, col, 10)} {pt.Condition:0}")}\n");
                }
            }
            AppendTheatreList(sb, emergencyOnly: true);
        }
        if (dept.Id == "outpatients" && report.Unlocked)
        {
            sb.Append("\n[b]Clinics[/b] (open the Outpatients screen from the left toolbar for calendars and referrals)\n");
            foreach (var line in _sim.Outpatients.Summary()) sb.Append(line + "\n");
            foreach (var c in _sim.Db.Clinics.Values.OrderBy(c => c.Name))
                sb.Append($"   {Ui.Tick(_sim.Outpatients.ClinicOpen(c.Id))} {c.Name}: {_sim.Outpatients.CapacitySlots(c)} new-patient slots a day\n");
        }
        if (dept.Id == "mortuary" && report.Unlocked)
        {
            sb.Append("\n[b]Mortuary[/b]\n");
            foreach (var line in _sim.Mortuary.Summary()) sb.Append(line + "\n");
            foreach (var b in _sim.Mortuary.Bodies.OrderBy(b => b.StoredAt))
                sb.Append($"   {b.Name}, {b.Age}: {(b.PaperworkDone ? "paperwork done, awaiting the funeral director" : "awaiting paperwork")}\n");
        }
        if (_sim.Specialist.IsSpecialist(dept.Id) && report.Unlocked)
        {
            sb.Append("\n[b]Activity[/b]\n");
            foreach (var line in _sim.Specialist.Summary(dept.Id)) sb.Append(line + "\n");
        }
        if (dept.Id == "day_surgery" && report.Unlocked)
        {
            sb.Append("\n[b]Waiting list[/b]\n");
            foreach (var line in _sim.Surgery.WaitingListSummary()) sb.Append(line + "\n");
            AppendTheatreList(sb, emergencyOnly: false);
        }
        if (dept.Id == "ae")
        {
            var st = _sim.State.Stats;
            sb.Append($"\n[b]Today[/b]: {st.ArrivalsToday} arrivals, {st.TreatedToday} completed care. Demand ×{_sim.Arrivals.DemandMultiplier:0.00} from reputation.\n");
            int waitingBed = _sim.Inpatient.WaitingForBed.Count();
            if (waitingBed > 0) sb.Append($"[color={Ui.Hex(Ui.Warn)}]{waitingBed} admitted patient{(waitingBed == 1 ? " is" : "s are")} waiting on A&E beds for a ward bed.[/color]\n");
        }
        string text = sb.ToString();
        if (_text.Text != text) _text.Text = text;
    }

    private void AppendTheatreList(System.Text.StringBuilder sb, bool emergencyOnly)
    {
        var list = _sim.Surgery.TodaysList().Where(e => e.Emergency == emergencyOnly).ToList();
        sb.Append($"\n[b]{(emergencyOnly ? "Emergency list" : "Today's planned list")}[/b]\n");
        if (list.Count == 0) { sb.Append($"[color={Ui.Hex(Ui.Muted)}]Nobody on the list right now.[/color]\n"); return; }
        sb.Append("[table=4][cell][b]Patient[/b]   [/cell][cell][b]Operation[/b]   [/cell][cell][b]Room[/b]   [/cell][cell][b]Status[/b][/cell]");
        foreach (var e in list.Take(14))
            sb.Append($"[cell]{e.Name}   [/cell][cell]{e.Procedure}   [/cell][cell]{e.Room}   [/cell][cell]{e.Status}[/cell]");
        sb.Append("[/table]\n");
    }

    private static string Fmt(double v, string label) => label.Contains('£') ? Ui.Money(v) : v.ToString("N0");
}

/// <summary>
/// Money in and out. The Accounts tab is always there; the detailed analysis tabs (department profitability,
/// revenue and costs, staffing costs, forecast and advice) open once a Finance Office is running.
/// </summary>
public partial class FinanceWindow : GameWindow
{
    private readonly Simulation _sim;
    private readonly RichTextLabel _text = Ui.Rich(500);
    private readonly Dictionary<string, Button> _tabs = new();
    private string _tab = "accounts";

    private static readonly (string Id, string Name, string Tip)[] Tabs =
    {
        ("accounts", "Accounts", "Balance, today's money and recent days and months"),
        ("contract", "NHS contract", "Block payment, tariffs, quality payments and fines"),
        ("cashflow", "Cashflow and loans", "Cash in and out this month, overdraft and NHS England loans"),
        ("budgets", "Budgets", "Monthly running-cost budget for each department"),
        ("departments", "Departments", "Profit and loss by department"),
        ("revenue", "Revenue and costs", "Where the money comes from and goes"),
        ("staff", "Staff costs", "Pay bill by job"),
        ("forecast", "Forecast", "Cash over the next week at the current rate"),
        ("advice", "Advice", "Ways to improve cashflow"),
    };

    public FinanceWindow(Simulation sim) : base("Finance", new Vector2(900, 620))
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
        _text.MetaClicked += meta => OnLink(meta.AsString());
        ShowTab("accounts");
    }

    public string CurrentTab => _tab;

    public void ShowTab(string id)
    {
        _tab = id;
        foreach (var (key, b) in _tabs) b.SetPressedNoSignal(key == id);
        Refresh();
    }

    public override void Refresh()
    {
        var sb = new System.Text.StringBuilder();
        if (_tab == "accounts") Accounts(sb);
        else if (_tab == "contract") Contract(sb);
        else if (_tab == "cashflow") Cashflow(sb);
        else if (!_sim.Offices.FinanceActive)
        {
            sb.Append("[font_size=18][b]Detailed accounts need a Finance Office[/b][/font_size]\n\n");
            sb.Append("Build a Finance Office (Shared Facilities and Management) and staff it with a finance manager and a finance officer. ");
            sb.Append("They will produce department profit and loss, revenue and staffing breakdowns, a cash forecast and advice on saving money.\n\n");
            sb.Append(_sim.Departments.IsUnlocked("shared")
                ? $"[color={Ui.Hex(Ui.Good)}]Shared Facilities is unlocked: the Finance Office is in the build bar.[/color]"
                : $"[color={Ui.Hex(Ui.Muted)}]Shared Facilities unlocks as A&E grows. See the Departments screen for progress.[/color]");
        }
        else
        {
            switch (_tab)
            {
                case "departments": Departments(sb); break;
                case "budgets": Budgets(sb); break;
                case "revenue": Revenue(sb); break;
                case "staff": StaffCosts(sb); break;
                case "forecast": Forecast(sb); break;
                case "advice": Advice(sb); break;
            }
        }
        string text = sb.ToString();
        if (_text.Text != text) _text.Text = text;
    }

    private static string Signed(double v) => $"[color={Ui.Hex(v >= 0 ? Ui.Good : Ui.Bad)}]{(v >= 0 ? "+" : "")}{Ui.Money(v)}[/color]";

    private int Days(int n) => Math.Min(n, _sim.State.Finance.History.Count);

    private void Accounts(System.Text.StringBuilder sb)
    {
        var f = _sim.State.Finance;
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
        sb.Append($"[cell]{FinanceCategory.BlockGrant} (income)[/cell][cell]   {Ui.Money(_sim.Contract.DailyBlock)}[/cell][/table]\n\n");
        var reports = _sim.State.Contract.Reports;
        if (reports.Count > 0)
        {
            sb.Append("[b]Previous months[/b]\n[table=5][cell][b]Month[/b][/cell][cell][b]   Income[/b][/cell][cell][b]   Running costs[/b][/cell][cell][b]   Building and equipment[/b][/cell][cell][b]   Running net[/b][/cell]");
            foreach (var r in Enumerable.Reverse(reports).Take(6))
                sb.Append($"[cell]{r.Month} (days {r.FirstDay}-{r.LastDay})[/cell][cell]   {Ui.Money(r.Income)}[/cell][cell]   {Ui.Money(r.RunningCosts)}[/cell][cell]   {Ui.Money(r.Capital)}[/cell][cell]   {Signed(r.Income - r.RunningCosts)}[/cell]");
            sb.Append("[/table]\n\n");
        }

        var month = _sim.FinanceAnalysis.LastDays(30);
        if (month.Count > 0)
            sb.Append($"[b]Last {month.Count} days[/b]: income {Ui.Money(month.Sum(d => d.TotalIncome))}, spending {Ui.Money(month.Sum(d => d.TotalExpenses))}, net {Signed(month.Sum(d => d.TotalIncome - d.TotalExpenses))}\n\n");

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
                sb.Append($"[cell]{day.Day}[/cell][cell]   {Ui.Money(day.TotalIncome)}[/cell][cell]   {Ui.Money(day.TotalExpenses)}[/cell][cell]   {Signed(dayNet)}[/cell]");
            }
            sb.Append("[/table]");
        }
        if (!_sim.Offices.FinanceActive)
            sb.Append($"\n\n[color={Ui.Hex(Ui.Muted)}]A Finance Office unlocks department profit and loss, forecasts and advice.[/color]");
    }

    private void OnLink(string link)
    {
        var parts = link.Split(':');
        if (parts[0] == "borrow" && double.TryParse(parts[1], out double amount))
        {
            var (_, message) = _sim.Contract.Borrow(amount);
            _note = message;
        }
        else if (parts[0] == "budget" && parts.Length == 3)
        {
            string dept = parts[1];
            double current = _sim.State.Contract.Budgets.GetValueOrDefault(dept);
            double next = parts[2] switch
            {
                "up" => current <= 0 ? _sim.Contract.SuggestedBudget(dept) : current * 1.1,
                "down" => current * 0.9,
                "suggest" => _sim.Contract.SuggestedBudget(dept),
                _ => current
            };
            _sim.Contract.SetBudget(dept, next);
        }
        Refresh();
    }

    private string _note = "";

    private static string Link(string id, string text) => $"[url={id}][color={Ui.Hex(Ui.Accent)}]{text}[/color][/url]";

    private void Contract(System.Text.StringBuilder sb)
    {
        var c = _sim.Contract;
        var cfg = _sim.Db.Contract;
        var st = _sim.State.Contract;
        sb.Append($"[font_size=18][b]NHS contract[/b][/font_size]   month {st.Month}, day {c.DayOfMonth} of {cfg.DaysPerMonth}\n\n");
        sb.Append("The commissioner pays a [b]block[/b] for each operational department, in daily instalments, plus a [b]tariff[/b] for every patient treated, operated on or seen in clinic. ");
        sb.Append("At the end of each month a [b]quality payment[/b] is added for every national standard met, worth a share of the month's NHS income.\n\n");
        sb.Append($"[b]Block payment[/b]: {Ui.Money(c.MonthlyBlock)} a month ({Ui.Money(c.DailyBlock)} a day)\n");
        sb.Append($"   A&E core contract {Ui.Money(_sim.Departments.IsOperational("ae") ? cfg.BlockBasePerMonth : 0)}");
        var funded = c.FundedDepartments().ToList();
        if (funded.Count > 0) sb.Append($", plus {Ui.Money(cfg.BlockPerDepartmentPerMonth)} each for {funded.Count} more departments");
        sb.Append($"\n   Paid so far this month: {Ui.Money(st.Current.BlockPaid)}\n\n");
        sb.Append("[b]National standards this month[/b]\n[table=5][cell][b]Standard[/b][/cell][cell][b]   So far[/b][/cell][cell][b]   Target[/b][/cell][cell][b]   Status[/b][/cell][cell][b]   Quality payment[/b][/cell]");
        foreach (var t in c.CurrentResults())
        {
            var def = cfg.Targets.First(x => x.Id == t.Id);
            string status = !t.Measured ? $"[color={Ui.Hex(Ui.Muted)}]too early to judge[/color]" : t.Met ? $"[color={Ui.Hex(Ui.Good)}]on track[/color]" : $"[color={Ui.Hex(Ui.Bad)}]missing[/color]";
            sb.Append($"[cell]{t.Name}[/cell][cell]   {(t.Measured ? NhsContractSystem.Format(t) : "-")}[/cell][cell]   {NhsContractSystem.FormatTarget(t)}[/cell][cell]   {status}[/cell][cell]   {Ui.Money(c.ProjectedContractValue * def.QualityPaymentPercent / 100)}[/cell]");
        }
        sb.Append("[/table]\n");
        foreach (var def in cfg.Targets) sb.Append($"[color={Ui.Hex(Ui.Muted)}]{def.Name}: {def.Description}[/color]\n");
        var m = st.Current;
        sb.Append($"\nA&E attendances this month: {m.AeAttendances}, of which {m.AeWithin4h} within 4 hours and {m.AeOver12h} over 12 hours.\n");
        sb.Append($"Fines for 12-hour waits: {Ui.Money(m.FinesSoFar)} ({Ui.Money(cfg.TwelveHourFine)} each).\n\n");
        sb.Append("[b]Activity tariffs[/b]\n");
        var tariffs = _sim.Db.Settings.TariffByCategory;
        sb.Append($"A&E attendance by priority: {string.Join(", ", tariffs.Select((v, i) => $"P{i + 1} {Ui.Money(v)}"))}. Wards are paid per admission and bed day, theatres per procedure, clinics per appointment, Maternity per birth.\n");
    }

    private void Cashflow(System.Text.StringBuilder sb)
    {
        var c = _sim.Contract;
        var cfg = _sim.Db.Contract;
        var st = _sim.State.Contract;
        var f = _sim.State.Finance;
        var days = f.History.Where(d => d.Day >= st.MonthFirstDay).Append(f.Today).ToList();
        double opening = st.MonthOpeningBalance ?? f.Balance;
        sb.Append($"[font_size=18][b]Cashflow this month[/b][/font_size]   month {st.Month}, day {c.DayOfMonth} of {cfg.DaysPerMonth}\n\n");
        sb.Append("[table=2]");
        sb.Append($"[cell]Opening balance[/cell][cell]   {Ui.Money(opening)}[/cell]");
        foreach (var g in days.SelectMany(d => d.Income).GroupBy(kv => kv.Key).OrderByDescending(g => g.Sum(x => x.Value)))
            sb.Append($"[cell]   {g.Key}[/cell][cell]   [color={Ui.Hex(Ui.Good)}]+{Ui.Money(g.Sum(x => x.Value))}[/color][/cell]");
        foreach (var g in days.SelectMany(d => d.Expenses).GroupBy(kv => kv.Key).OrderByDescending(g => g.Sum(x => x.Value)))
            sb.Append($"[cell]   {g.Key}[/cell][cell]   [color={Ui.Hex(Ui.Bad)}]-{Ui.Money(g.Sum(x => x.Value))}[/color][/cell]");
        sb.Append($"[cell][b]Balance now[/b][/cell][cell]   [b]{Ui.Money(f.Balance)}[/b][/cell][/table]\n\n");

        double rate = _sim.FinanceAnalysis.AverageDailyNet();
        int left = cfg.DaysPerMonth - c.DayOfMonth + 1;
        double endOfMonth = f.Balance + rate * left - c.NextRepayment;
        sb.Append($"Expected at month end: about {Ui.Money(endOfMonth)} (running net {Signed(rate)} a day, loan repayments {Ui.Money(c.NextRepayment)}, before any quality payment).\n\n");

        if (f.Balance < 0)
            sb.Append($"[color={Ui.Hex(Ui.Bad)}]Overdrawn for {st.DaysOverdrawn} days: interest at {cfg.OverdraftRateAnnual:P0} a year is charged daily. After {cfg.SpecialMeasuresDays} days NHS England puts the hospital into financial special measures.[/color]\n\n");
        if (st.SpecialMeasures)
            sb.Append($"[color={Ui.Hex(Ui.Bad)}][b]Financial special measures[/b]: reputation has suffered, the board is rated inadequate for leadership, and loans cost 2% more. Stay in credit for {cfg.SpecialMeasuresExitDays} days to leave.[/color]\n\n");

        sb.Append("[b]NHS England revenue support loans[/b]\n");
        sb.Append($"Repaid in {cfg.LoanMonths} monthly instalments at {cfg.LoanRateAnnual + (st.SpecialMeasures ? 0.02 : 0):P1} a year. Owed now: {Ui.Money(c.LoansOutstanding)} of a {Ui.Money(cfg.MaxLoansOutstanding)} limit.\n");
        foreach (var l in st.Loans)
            sb.Append($"   {Ui.Money(l.Principal)} borrowed on day {l.TakenOnDay}: {Ui.Money(l.Remaining)} left, {l.MonthsLeft} months to go\n");
        sb.Append("Borrow: ");
        sb.Append(string.Join("    ", cfg.LoanOptions.Where(c.CanBorrow).Select(a => Link($"borrow:{a}", Ui.Money(a)))));
        if (!cfg.LoanOptions.Any(c.CanBorrow)) sb.Append($"[color={Ui.Hex(Ui.Muted)}]at the limit[/color]");
        sb.Append("\n");
        if (_note != "") sb.Append($"\n{_note}\n");
    }

    private void Budgets(System.Text.StringBuilder sb)
    {
        var c = _sim.Contract;
        var cfg = _sim.Db.Contract;
        sb.Append($"[font_size=18][b]Department budgets[/b][/font_size]   month {_sim.State.Contract.Month}, day {c.DayOfMonth} of {cfg.DaysPerMonth}\n\n");
        sb.Append($"[color={Ui.Hex(Ui.Muted)}]Each department's running costs (salaries, upkeep, utilities, medicines) against a monthly budget. Departments with no budget are given one at the end of the month, based on what they spent. Overspending counts against the hospital's leadership rating.[/color]\n\n");
        var lines = c.BudgetLines();
        if (lines.Count == 0) { sb.Append("No costs recorded yet this month."); return; }
        sb.Append("[table=6][cell][b]Department[/b][/cell][cell][b]   Budget[/b][/cell][cell][b]   Spent so far[/b][/cell][cell][b]   Projected[/b][/cell][cell][b]   Used[/b][/cell][cell][b]   Change[/b][/cell]");
        foreach (var b in lines)
        {
            double proj = c.Projected(b);
            string used = b.Budget <= 0 ? $"[color={Ui.Hex(Ui.Muted)}]no budget[/color]"
                : $"{Ui.Bar(Math.Min(1, b.Actual / b.Budget), b.Actual > b.Budget ? Ui.Bad : proj > b.Budget ? Ui.Warn : Ui.Good, 10)} {b.Actual / b.Budget:P0}";
            string projText = b.Budget > 0 && proj > b.Budget ? $"[color={Ui.Hex(Ui.Bad)}]{Ui.Money(proj)}[/color]" : Ui.Money(proj);
            string id = b.DepartmentId == "" ? "hospital" : b.DepartmentId;
            sb.Append($"[cell]{b.Name}[/cell][cell]   {(b.Budget > 0 ? Ui.Money(b.Budget) : "-")}[/cell][cell]   {Ui.Money(b.Actual)}[/cell][cell]   {projText}[/cell][cell]   {used}[/cell]");
            sb.Append($"[cell]   {Link($"budget:{b.DepartmentId}:down", "-10%")}  {Link($"budget:{b.DepartmentId}:up", "+10%")}  {Link($"budget:{b.DepartmentId}:suggest", "suggested")}[/cell]");
        }
        sb.Append("[/table]\n\n");
        sb.Append($"Total budget {Ui.Money(lines.Sum(b => b.Budget))}, spent so far {Ui.Money(lines.Sum(b => b.Actual))}.\n");
    }

    private void NoHistory(System.Text.StringBuilder sb) =>
        sb.Append($"[color={Ui.Hex(Ui.Muted)}]The finance team needs at least one closed day of accounts. Check back after midnight.[/color]");

    private void Departments(System.Text.StringBuilder sb)
    {
        int days = Days(7);
        sb.Append($"[font_size=18][b]Department profit and loss[/b][/font_size]   [color={Ui.Hex(Ui.Muted)}]last {days} days, running costs only[/color]\n\n");
        if (days == 0) { NoHistory(sb); return; }
        var accounts = _sim.FinanceAnalysis.Profitability(7);
        double max = Math.Max(1, accounts.Max(a => Math.Max(a.Income, a.Costs)));
        sb.Append("[table=5][cell][b]Department[/b][/cell][cell][b]   Income[/b][/cell][cell][b]   Running costs[/b][/cell][cell][b]   Net[/b][/cell][cell][b]   Per day[/b][/cell]");
        foreach (var a in accounts)
            sb.Append($"[cell]{a.Name}[/cell][cell]   {Ui.Money(a.Income)}[/cell][cell]   {Ui.Money(a.Costs)}[/cell][cell]   {Signed(a.Net)}[/cell][cell]   {Signed(a.Net / days)}[/cell]");
        sb.Append("[/table]\n\n");
        foreach (var a in accounts)
        {
            sb.Append($"{a.Name}\n  in   {Ui.Bar(a.Income / max, Ui.Good, 30)}\n  out {Ui.Bar(a.Costs / max, Ui.Bad, 30)}\n");
        }
        sb.Append($"\n[color={Ui.Hex(Ui.Muted)}]Salaries are charged to the department each person works for. Porters, cleaners and unassigned staff count as hospital-wide. Building work and equipment purchases are one-off investments and are left out.[/color]");
    }

    private void Revenue(System.Text.StringBuilder sb)
    {
        int days = Days(7);
        sb.Append($"[font_size=18][b]Revenue and costs[/b][/font_size]   [color={Ui.Hex(Ui.Muted)}]last {days} days[/color]\n\n");
        if (days == 0) { NoHistory(sb); return; }
        var revenue = _sim.FinanceAnalysis.Revenue(7);
        double total = Math.Max(1, revenue.Sum(r => r.Amount));
        sb.Append("[b]Revenue[/b]\n[table=3]");
        foreach (var (cat, amount) in revenue)
            sb.Append($"[cell]{cat}[/cell][cell]   {Ui.Money(amount)}[/cell][cell]   {Ui.Bar(amount / total, Ui.Good, 20)} {amount / total:P0}[/cell]");
        sb.Append("[/table]\n\n");
        var costs = _sim.FinanceAnalysis.Costs(7);
        double totalCost = Math.Max(1, costs.Sum(r => r.Amount));
        sb.Append("[b]Costs[/b]\n[table=3]");
        foreach (var (cat, amount) in costs)
            sb.Append($"[cell]{cat}{(FinanceCategory.IsCapital(cat) ? " (investment)" : "")}[/cell][cell]   {Ui.Money(amount)}[/cell][cell]   {Ui.Bar(amount / totalCost, Ui.Bad, 20)} {amount / totalCost:P0}[/cell]");
        sb.Append("[/table]\n\n");
        var records = _sim.FinanceAnalysis.LastDays(7);
        sb.Append($"Cash flow: {Ui.Money(records.Sum(r => r.TotalIncome))} in, {Ui.Money(records.Sum(r => r.TotalExpenses))} out, net {Signed(records.Sum(r => r.TotalIncome - r.TotalExpenses))}\n");
        long since = (long)(records[0].Day - 1) * 86400;
        int seen = _sim.State.PatientRecords.Count(r => r.LeftAt >= since && r.LeftAt < (long)(records[^1].Day) * 86400);
        double tariff = records.Sum(r => r.Income.GetValueOrDefault(FinanceCategory.EmergencyActivity));
        if (seen > 0) sb.Append($"Average tariff per patient: {Ui.Money(tariff / seen)} ({seen} patients)\n");
    }

    private void StaffCosts(System.Text.StringBuilder sb)
    {
        var rows = _sim.FinanceAnalysis.StaffCosts();
        double total = rows.Sum(r => r.AnnualCost);
        sb.Append($"[font_size=18][b]Staffing costs[/b][/font_size]   {_sim.State.Staff.Count} staff, {Ui.Money(total)} a year ({Ui.Money(total / 365)} a day)\n\n");
        sb.Append("[table=5][cell][b]Job[/b][/cell][cell][b]   Staff[/b][/cell][cell][b]   Per year[/b][/cell][cell][b]   Average[/b][/cell][cell][b]   Share[/b][/cell]");
        foreach (var (role, count, cost) in rows)
            sb.Append($"[cell]{role}[/cell][cell]   {count}[/cell][cell]   {Ui.Money(cost)}[/cell][cell]   {Ui.Money(cost / count)}[/cell][cell]   {Ui.Bar(cost / Math.Max(1, total), Ui.Accent, 16)} {cost / Math.Max(1, total):P0}[/cell]");
        sb.Append("[/table]\n\n");
        sb.Append("[b]By department[/b]\n");
        foreach (var g in _sim.State.Staff.GroupBy(_sim.Finance.CostCentre).OrderByDescending(g => g.Sum(x => x.Salary)))
            sb.Append($"{_sim.FinanceAnalysis.DepartmentName(g.Key)}: {g.Count()} staff, {Ui.Money(g.Sum(x => x.Salary))} a year\n");
        int pending = _sim.State.Staff.Count(x => x.PayRiseRequested > 0);
        if (pending > 0) sb.Append($"\n{pending} pay rise requests waiting, worth {Ui.Money(_sim.State.Staff.Sum(x => x.PayRiseRequested))} a year in total.\n");
    }

    private void Forecast(System.Text.StringBuilder sb)
    {
        double rate = _sim.FinanceAnalysis.AverageDailyNet();
        var forecast = _sim.FinanceAnalysis.Forecast(7);
        sb.Append("[font_size=18][b]Seven-day cash forecast[/b][/font_size]\n\n");
        sb.Append($"Running net per day (average of the last {Math.Max(1, Days(7))} days): {Signed(rate)}\n");
        sb.Append($"[color={Ui.Hex(Ui.Muted)}]Running income and costs only: new building work is not forecast.[/color]\n\n");
        double max = Math.Max(1, forecast.Concat(new[] { _sim.Finance.Balance }).Max(Math.Abs));
        sb.Append("[table=3]");
        sb.Append($"[cell]Today[/cell][cell]   {Ui.Money(_sim.Finance.Balance)}[/cell][cell]   {Ui.Bar(_sim.Finance.Balance / max, Ui.Accent, 30)}[/cell]");
        for (int i = 0; i < forecast.Count; i++)
        {
            int day = _sim.Clock.Day + i + 1;
            sb.Append($"[cell]Day {day}[/cell][cell]   {Ui.Money(forecast[i])}[/cell][cell]   {Ui.Bar(forecast[i] / max, forecast[i] >= 0 ? Ui.Good : Ui.Bad, 30)}[/cell]");
        }
        sb.Append("[/table]\n\n");
        sb.Append($"In 30 days: {Ui.Money(_sim.Finance.Balance + rate * 30)}    In 90 days: {Ui.Money(_sim.Finance.Balance + rate * 90)}\n");
        if (rate < 0) sb.Append($"[color={Ui.Hex(Ui.Bad)}]At this rate the money runs out in about {(int)(_sim.Finance.Balance / -rate)} days.[/color]\n");
    }

    private void Advice(System.Text.StringBuilder sb)
    {
        sb.Append("[font_size=18][b]Advice from the finance team[/b][/font_size]\n\n");
        foreach (var tip in _sim.FinanceAnalysis.Advice()) sb.Append($"•  {tip}\n\n");
    }
}
