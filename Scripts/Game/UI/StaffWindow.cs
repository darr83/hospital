using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Staff;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// Staff roster and recruitment. Hiring a doctor or nurse goes grade, then a speciality pop-up, then a
/// list of candidates; other roles go straight to candidates.
/// </summary>
public partial class StaffWindow : GameWindow
{
    private readonly Simulation _sim;
    private readonly Button _rosterTab, _coverTab, _hrTab, _hireTab;
    private readonly VBoxContainer _page = Ui.VBox(8);

    // Roster page
    private Tree? _list;
    private RichTextLabel? _detail;
    private OptionButton? _assignOptions;
    private readonly List<(string Label, int RoomId, string DepartmentId)> _assignChoices = new();
    private readonly List<int> _listIds = new();
    private string _listSignature = "", _assignSignature = "";
    private int _selectedId;
    private RichTextLabel? _shortages;
    private HBoxContainer? _shiftRow, _payRow;
    private readonly List<Button> _shiftButtons = new();
    private RichTextLabel? _cover, _hr;
    private bool _hiring;

    public StaffWindow(Simulation sim) : base("Staff", new Vector2(1240, 660))
    {
        _sim = sim;
        var tabs = Ui.HBox(6);
        _rosterTab = Ui.Button("Roster", ShowRoster);
        _coverTab = Ui.Button("Shift cover", ShowCover, "How well each post is covered on days and nights");
        _hrTab = Ui.Button("HR report", ShowHr, "Morale, retention risks, sickness and pay: in full once an HR office is open");
        _hireTab = Ui.Button("Hire staff", ShowHireRoles);
        _hrTab.ToggleMode = true;
        _rosterTab.ToggleMode = true;
        _coverTab.ToggleMode = true;
        _hireTab.ToggleMode = true;
        tabs.AddChild(_rosterTab);
        tabs.AddChild(_coverTab);
        tabs.AddChild(_hrTab);
        tabs.AddChild(_hireTab);
        tabs.AddChild(Ui.Spacer());
        tabs.AddChild(Ui.Button("Auto-assign everyone", () =>
        {
            int n = _sim.Assignment.AutoAssignAll();
            GameRoot.I.Hud!.Alert(n == 0 ? "Nobody needed assigning." : $"{n} staff assigned to rooms and floor teams.", AlertLevel.Info);
        }, "Fill room vacancies first, then put spare doctors and nurses on the floor team"));
        Body.AddChild(tabs);
        _page.SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.AddChild(_page);
        if (_sim.State.Staff.Count == 0) ShowHireRoles();
        else ShowRoster();
    }

    private void SetTab(bool hiring, bool cover = false, bool hr = false)
    {
        _hiring = hiring;
        _rosterTab.SetPressedNoSignal(!hiring && !cover && !hr);
        _coverTab.SetPressedNoSignal(cover);
        _hrTab.SetPressedNoSignal(hr);
        _hr = null;
        _hireTab.SetPressedNoSignal(hiring);
        Ui.Clear(_page);
        _cover = null;
        _shiftRow = null;
        _payRow = null;
        _shiftButtons.Clear();
        _list = null;
        _detail = null;
        _assignOptions = null;
        _shortages = null;
        _listSignature = "";
        _assignSignature = "";
    }

    public void Select(int staffId)
    {
        _selectedId = staffId;
        ShowRoster();
    }

    // ---------------------------------------------------------------- roster

    private void ShowRoster()
    {
        SetTab(false);
        var split = Ui.HBox(10);
        split.SizeFlagsVertical = SizeFlags.ExpandFill;
        _page.AddChild(split);

        var left = Ui.VBox(6);
        left.CustomMinimumSize = new Vector2(740, 0);
        left.SizeFlagsVertical = SizeFlags.ExpandFill;
        _list = new Tree
        {
            SizeFlagsVertical = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, Columns = 6,
            ColumnTitlesVisible = true, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row
        };
        string[] titles = { "Name", "Job", "Post", "Shift", "Fatigue", "Morale" };
        int[] widths = { 140, 180, 125, 125, 62, 62 };
        for (int c = 0; c < titles.Length; c++)
        {
            _list.SetColumnTitle(c, titles[c]);
            _list.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            _list.SetColumnCustomMinimumWidth(c, widths[c]);
            _list.SetColumnExpand(c, c == 1);
            _list.SetColumnClipContent(c, true);
        }
        _list.ItemSelected += () =>
        {
            if (_list.GetSelected() is not { } item) return;
            _selectedId = item.GetMetadata(0).AsInt32();
            if (GameRoot.I.Agents is { } agents) agents.SelectedStaffId = _selectedId;
            _assignSignature = "";
            Refresh();
        };
        left.AddChild(_list);
        _shortages = Ui.Rich();
        left.AddChild(_shortages);
        split.AddChild(left);

        var right = Ui.VBox(8);
        right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _detail = Ui.Rich(300);
        right.AddChild(_detail);
        _shiftRow = Ui.HBox(6);
        _shiftRow.AddChild(Ui.Label("Shift:"));
        foreach (var sh in _sim.Shifts.Shifts)
        {
            string id = sh.Id;
            var b = Ui.Button($"{sh.Name} {sh.StartHour:00}:00", () =>
            {
                var r = _sim.Shifts.SetShift(_selectedId, id);
                GameRoot.I.Hud!.Alert(r.Message, r.Ok ? AlertLevel.Info : AlertLevel.Warning);
                Refresh();
            }, sh.Description);
            b.ToggleMode = true;
            _shiftButtons.Add(b);
            _shiftRow.AddChild(b);
        }
        right.AddChild(_shiftRow);
        _payRow = Ui.HBox(6);
        _payRow.AddChild(Ui.Label("Pay rise request:"));
        _payRow.AddChild(Ui.Button("Accept", () => Answer(true), "Raise their salary by the amount they asked for"));
        _payRow.AddChild(Ui.Button("Decline", () => Answer(false), "Keep their pay as it is. Their morale will drop"));
        right.AddChild(_payRow);
        var assignRow = Ui.HBox(6);
        assignRow.AddChild(Ui.Label("Post:"));
        _assignOptions = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        assignRow.AddChild(_assignOptions);
        assignRow.AddChild(Ui.Button("Assign", Assign));
        right.AddChild(assignRow);
        var actions = Ui.HBox(6);
        actions.AddChild(Ui.Button("Find on map", () =>
        {
            if (_sim.StaffById(_selectedId) is { } s) GameRoot.I.Camera.CentreOn(s.X, s.Y);
        }));
        actions.AddChild(Ui.Button("Dismiss", Dismiss, "End this person's employment"));
        right.AddChild(actions);
        split.AddChild(right);
        Refresh();
    }

    private void Answer(bool accept)
    {
        var r = accept ? _sim.Morale.AcceptPayRise(_selectedId) : _sim.Morale.DeclinePayRise(_selectedId);
        GameRoot.I.Hud!.Alert(r.Message, r.Ok ? AlertLevel.Info : AlertLevel.Warning);
        Refresh();
    }

    // ---------------------------------------------------------------- HR report

    public void ShowHr()
    {
        SetTab(false, hr: true);
        _hr = Ui.Rich();
        _hr.SizeFlagsVertical = SizeFlags.ExpandFill;
        _hr.ScrollActive = true;
        _page.AddChild(_hr);
        Refresh();
    }

    private void RefreshHr()
    {
        if (_hr == null) return;
        var sb = new System.Text.StringBuilder();
        var staff = _sim.State.Staff;
        var cfg = _sim.Db.SharedFacilities;
        if (!_sim.Offices.HrActive)
        {
            sb.Append("[font_size=18][b]No HR office yet[/b][/font_size]\n\n");
            sb.Append("An HR office (Shared Facilities and Management), staffed by an HR manager and an HR officer, would:\n");
            sb.Append($"•  lift everyone's morale by {cfg.HrMoraleBonus:F0} and soften the hit from missed breaks\n");
            sb.Append($"•  cut tiredness on shift by {1 - cfg.HrFatigueMultiplier:P0} and sick calls by {1 - cfg.HrSicknessMultiplier:P0}\n");
            sb.Append($"•  negotiate pay rise requests down by {1 - cfg.HrPayRiseFraction:P0} and halve resignations\n");
            sb.Append($"•  bring {cfg.HrExtraCandidates} more, better-screened candidates to every search\n");
            sb.Append("•  warn you each morning about anyone at risk of leaving, with this full report\n\n");
        }
        else sb.Append($"[font_size=18][b]HR report[/b][/font_size]   [color={Ui.Hex(Ui.Good)}]HR office open: morale +{cfg.HrMoraleBonus:F0}, smaller pay asks, fewer resignations[/color]\n\n");

        if (staff.Count == 0) { sb.Append("No staff yet."); Set(sb); return; }
        sb.Append($"[b]Workforce[/b]: {staff.Count} staff, average morale {staff.Average(x => x.Morale):F0} ({StaffPerformance.MoraleLabel(staff.Average(x => x.Morale))}), average fatigue {staff.Average(x => x.Fatigue):F0}\n");
        sb.Append($"Off sick now: {staff.Count(x => x.Duty == StaffDuty.Sick)}    Sick days so far: {_sim.State.Stats.SickDays}    Working notice: {staff.Count(x => x.Leaving)}    Pay rise requests: {staff.Count(x => x.PayRiseRequested > 0)}\n\n");

        if (!_sim.Offices.HrActive) { sb.Append($"[color={Ui.Hex(Ui.Muted)}]Retention risks and the team breakdown need an HR office.[/color]"); Set(sb); return; }

        var atRisk = _sim.Morale.AtRisk();
        sb.Append($"[b]At risk of leaving[/b] (morale under {cfg.HrAtRiskMorale:F0})\n");
        if (atRisk.Count == 0) sb.Append($"[color={Ui.Hex(Ui.Good)}]Nobody at the moment.[/color]\n");
        foreach (var x in atRisk)
        {
            var worst = _sim.Morale.Factors(x).OrderBy(f => f.Value).First();
            sb.Append($"[color={Ui.Hex(Ui.Bad)}]{x.Name}[/color], {StaffMatcher.Title(_sim.Db, x)}: morale {x.Morale:F0}, biggest worry: {worst.Label.ToLowerInvariant()}\n");
        }
        sb.Append("\n[b]By team[/b]\n[table=6][cell][b]Job[/b][/cell][cell][b]  Staff[/b][/cell][cell][b]  Morale[/b][/cell][cell][b]  Fatigue[/b][/cell][cell][b]  Skill[/b][/cell][cell][b]  Missed breaks[/b][/cell]");
        foreach (var g in staff.GroupBy(x => _sim.Db.Roles[x.RoleId].Name).OrderBy(g => g.Average(x => x.Morale)))
        {
            double m = g.Average(x => x.Morale);
            var c = m < cfg.HrAtRiskMorale ? Ui.Bad : m < 50 ? Ui.Warn : Ui.Good;
            sb.Append($"[cell]{g.Key}[/cell][cell]  {g.Count()}[/cell][cell]  [color={Ui.Hex(c)}]{m:F0}[/color][/cell][cell]  {g.Average(x => x.Fatigue):F0}[/cell]" +
                      $"[cell]  {g.Average(x => x.Skill) * 100:F0}%[/cell][cell]  {g.Sum(x => x.MissedBreaksYesterday)}[/cell]");
        }
        sb.Append("[/table]\n\n[b]Most common worries[/b]\n");
        foreach (var f in staff.SelectMany(x => _sim.Morale.Factors(x)).Where(f => f.Value < 0)
                     .GroupBy(f => f.Label.Split(" (")[0]).OrderBy(g => g.Sum(f => f.Value)).Take(4))
            sb.Append($"{f.Key}: affects {f.Count()} staff\n");
        Set(sb);
    }

    private void Set(System.Text.StringBuilder sb)
    {
        string text = sb.ToString();
        if (_hr != null && _hr.Text != text) _hr.Text = text;
    }

    // ---------------------------------------------------------------- shift cover

    public void ShowCover()
    {
        SetTab(false, cover: true);
        _page.AddChild(Ui.Label("Every post needs someone on each shift. Gaps show in red; people off sick are counted but not there.", 13, Ui.Muted, wrap: true));
        _cover = Ui.Rich();
        _cover.SizeFlagsVertical = SizeFlags.ExpandFill;
        _cover.ScrollActive = true;
        _page.AddChild(_cover);
        Refresh();
    }

    private void RefreshCover()
    {
        if (_cover == null) return;
        var shifts = _sim.Shifts.Shifts;
        var sb = new System.Text.StringBuilder();
        sb.Append($"[table={2 + shifts.Count}][cell][b]Post[/b][/cell][cell][b]  Needs[/b][/cell]");
        foreach (var sh in shifts) sb.Append($"[cell][b]  {sh.Name} ({sh.StartHour:00}:00)[/b][/cell]");
        foreach (var line in _sim.Assignment.Cover())
        {
            sb.Append($"[cell]{line.Post}[/cell][cell]  {line.Need} × {line.Label}[/cell]");
            for (int i = 0; i < shifts.Count; i++)
            {
                int have = line.Have[i], sick = line.Sick[i];
                if (!line.NeededOn(i)) { sb.Append($"[cell]  [color={Ui.Hex(Ui.Muted)}]closed[/color][/cell]"); continue; }
                var c = have < line.Need ? Ui.Bad : have - sick < line.Need ? Ui.Warn : Ui.Good;
                string extra = sick > 0 ? $" ({sick} sick)" : "";
                sb.Append($"[cell]  [color={Ui.Hex(c)}]{have}/{line.Need}{extra}[/color][/cell]");
            }
        }
        sb.Append("[/table]\n\n[b]On site now[/b]  ");
        var onSite = _sim.State.Staff.Where(x => x.OnSite).ToList();
        sb.Append(string.Join("    ", onSite.GroupBy(x => _sim.Db.Roles[x.RoleId].Name).OrderBy(g => g.Key)
            .Select(g => $"{g.Key}: {g.Count(x => x.Duty == StaffDuty.OnDuty)} working, {g.Count(x => x.Duty == StaffDuty.OnBreak)} on a break")));
        int sickNow = _sim.State.Staff.Count(x => x.Duty == StaffDuty.Sick);
        if (sickNow > 0) sb.Append($"\n[color={Ui.Hex(Ui.Warn)}]{sickNow} off sick[/color]");
        foreach (var sh in shifts)
        {
            var team = _sim.State.Staff.Where(x => x.Shift == sh.Id).ToList();
            sb.Append($"\n{sh.Name} team: {team.Count} staff, average fatigue {(team.Count == 0 ? 0 : team.Average(x => x.Fatigue)):F0}, morale {(team.Count == 0 ? 0 : team.Average(x => x.Morale)):F0}");
        }
        string text = sb.ToString();
        if (_cover.Text != text) _cover.Text = text;
    }

    private void Assign()
    {
        if (_assignOptions == null || _assignOptions.Selected < 0 || _assignOptions.Selected >= _assignChoices.Count) return;
        var choice = _assignChoices[_assignOptions.Selected];
        (bool Ok, string Message) result;
        if (choice.RoomId != 0) result = _sim.Assignment.AssignToRoom(_selectedId, choice.RoomId);
        else if (choice.DepartmentId != "") result = _sim.Assignment.AssignToDepartment(_selectedId, choice.DepartmentId);
        else
        {
            _sim.Assignment.Unassign(_selectedId);
            result = (true, "Removed from their post");
        }
        GameRoot.I.Hud!.Alert(result.Message, result.Ok ? AlertLevel.Info : AlertLevel.Warning);
        _assignSignature = "";
        Refresh();
    }

    private void Dismiss()
    {
        var staff = _sim.StaffById(_selectedId);
        if (staff == null) return;
        int id = staff.Id;
        GameRoot.I.Hud!.Confirm($"Dismiss {staff.Name}?", "They will leave the hospital straight away and their post will be vacant.", "Dismiss", () =>
        {
            var result = _sim.Hr.Dismiss(id);
            GameRoot.I.Hud!.Alert(result.Message, AlertLevel.Info);
        });
    }

    private string StatusText(StaffMember s) => StatusText(_sim, s);

    /// <summary>What a member of staff is doing now, in a few words.</summary>
    public static string StatusText(Simulation _sim, StaffMember s)
    {
        var task = _sim.Tasks.ById(s.TaskId);
        if (task != null)
        {
            string what = task.Type switch
            {
                TaskType.CheckIn => "Checking in a patient",
                TaskType.Triage => "Triaging",
                TaskType.Handover => "Taking an ambulance handover",
                TaskType.Assess => "Examining a patient",
                TaskType.Stabilise => "Stabilising a patient",
                TaskType.BloodDrawBedside or TaskType.BloodDrawRoom => "Taking blood",
                TaskType.BedsideTest => "Doing a bedside test",
                TaskType.ProcessSample => "Processing a sample",
                TaskType.Diagnose => "Making a diagnosis",
                TaskType.Treat => "Treating a patient",
                TaskType.CollectDeceased or TaskType.TransportDeceased => "Moving a deceased patient",
                _ => "Working"
            };
            return task.State == TaskState.StaffTravelling ? what + " (on the way)" : what;
        }
        if (s.Duty != StaffDuty.OnDuty) return _sim.Shifts.DutyText(s);
        if (_sim.Assignment.IsUnassigned(s)) return "No post";
        if (s.HasTarget) return "Walking";
        return _sim.Assignment.IsHospitalWide(s) ? "Available" : "At post";
    }

    public override void Refresh()
    {
        if (_cover != null) { RefreshCover(); return; }
        if (_hr != null) { RefreshHr(); return; }
        if (_hiring || _list == null || _detail == null || _assignOptions == null) return;
        var staff = _sim.State.Staff.OrderBy(s => _sim.Db.Roles[s.RoleId].Category).ThenByDescending(s => s.GradeRank).ThenBy(s => s.Name).ToList();
        string Duty(StaffMember s) => s.Leaving ? "leaving" : s.PayRiseRequested > 0 ? "wants pay rise" : ShortDuty(s);
        var rows = staff.Select(s => new[]
        {
            s.Agency ? s.Name + " (agency)" : s.Name, StaffMatcher.Title(_sim.Db, s), _sim.Assignment.AssignmentText(s),
            $"{_sim.Shifts.ShiftName(s.Shift)}, {Duty(s)}", $"{s.Fatigue:F0}", $"{s.Morale:F0}"
        }).ToList();
        string signature = string.Join("\n", rows.Select(r => string.Join("|", r))) + "#" + _selectedId;
        if (signature != _listSignature)
        {
            _listSignature = signature;
            _list.Clear();
            _listIds.Clear();
            var root = _list.CreateItem();
            for (int i = 0; i < staff.Count; i++)
            {
                var st = staff[i];
                var item = _list.CreateItem(root);
                for (int c = 0; c < rows[i].Length; c++) item.SetText(c, rows[i][c]);
                item.SetMetadata(0, st.Id);
                _listIds.Add(st.Id);
                // The selected row keeps the plain white-on-blue highlight so it stays readable.
                if (st.Id == _selectedId) { item.Select(0); continue; }
                Color? rowColour = st.Leaving || st.Duty == StaffDuty.Sick ? Ui.Bad
                    : _sim.Assignment.IsUnassigned(st) || st.PayRiseRequested > 0 ? Ui.Warn
                    : !st.OnSite ? Ui.Muted : null;
                if (rowColour is { } rc) for (int c = 0; c < 4; c++) item.SetCustomColor(c, rc);
                item.SetCustomColor(4, st.Fatigue >= 75 ? Ui.Bad : st.Fatigue >= 50 ? Ui.Warn : rowColour ?? Ui.Good);
                item.SetCustomColor(5, st.Morale < 30 ? Ui.Bad : st.Morale < 50 ? Ui.Warn : rowColour ?? Ui.Good);
            }
        }

        var shortages = _sim.Assignment.Shortages();
        string shortageText = shortages.Count == 0
            ? $"[color={Ui.Hex(Ui.Good)}]All posts are filled.[/color]"
            : $"[b]Vacancies[/b]\n[color={Ui.Hex(Ui.Warn)}]" + string.Join("\n", shortages.Take(8)) + (shortages.Count > 8 ? $"\n…and {shortages.Count - 8} more" : "") + "[/color]";
        shortageText += $"\nSalary bill: {Ui.Money(_sim.Finance.DailySalaryBill)}/day for {staff.Count} staff";
        if (_shortages!.Text != shortageText) _shortages.Text = shortageText;

        var selected = _sim.StaffById(_selectedId);
        if (_shiftRow != null) _shiftRow.Visible = selected != null;
        if (_payRow != null && selected == null) _payRow.Visible = false;
        if (selected == null)
        {
            if (_detail.Text != "Select a member of staff.") _detail.Text = "Select a member of staff.";
            return;
        }
        var role = _sim.Db.Roles[selected.RoleId];
        var shift = _sim.Shifts.ShiftOf(selected);
        var factors = _sim.Morale.Factors(selected);
        string Signed(double v) => v >= 0 ? $"[color={Ui.Hex(Ui.Good)}]+{v:F0}[/color]" : $"[color={Ui.Hex(Ui.Bad)}]{v:F0}[/color]";
        string moraleWhy = string.Join("\n", factors.Where(f => Math.Abs(f.Value) >= 0.5).Select(f => $"    {Signed(f.Value)}  {f.Label}"));
        var fatigueColour = selected.Fatigue >= 75 ? Ui.Bad : selected.Fatigue >= 50 ? Ui.Warn : Ui.Good;
        var moraleColour = selected.Morale < 30 ? Ui.Bad : selected.Morale < 50 ? Ui.Warn : Ui.Good;
        string payRise = selected.PayRiseRequested > 0
            ? $"\n[color={Ui.Hex(Ui.Warn)}][b]Asking for a pay rise of {Ui.Money(selected.PayRiseRequested)} a year[/b][/color]"
            : "";
        string leaving = selected.Leaving ? $"\n[color={Ui.Hex(Ui.Bad)}][b]Has resigned and leaves after their next shift[/b][/color]" : "";
        string detail =
            $"[font_size=18][b]{selected.Name}[/b][/font_size]\n{StaffMatcher.Title(_sim.Db, selected)}\n\n" +
            $"Post: [b]{_sim.Assignment.AssignmentText(selected)}[/b]\n" +
            $"Doing now: {StatusText(selected)}\n\n" +
            $"Salary: {Ui.Money(selected.Salary)} a year\n" +
            $"Experience: {selected.ExperienceYears} years\n" +
            $"Skill: {Ui.Bar(selected.Skill, Ui.Good, 14)} {selected.Skill * 100:F0}%\n" +
            $"Work rate: ×{selected.Efficiency:0.00}\n" +
            $"Qualifications: {(selected.Qualifications.Count == 0 ? "None required" : string.Join(", ", selected.Qualifications))}\n" +
            $"Shift: [b]{shift.Name}[/b], {shift.Description}. Breaks today {selected.BreaksTaken}/{_sim.Db.Staffing.BreaksPerShift}\n" +
            $"Fatigue: {Ui.Bar(selected.Fatigue / 100, fatigueColour, 14)} {selected.Fatigue:F0} {StaffPerformance.FatigueLabel(selected.Fatigue)}\n" +
            $"Morale: {Ui.Bar(selected.Morale / 100, moraleColour, 14)} {selected.Morale:F0} {StaffPerformance.MoraleLabel(selected.Morale)}, heading for {_sim.Morale.Target(selected):F0}\n" +
            $"{moraleWhy}\n" +
            $"Working at {StaffPerformance.Speed(selected) * 100:F0}% speed, judgement {StaffPerformance.SkillFactor(selected) * 100:F0}%" +
            payRise + leaving;
        if (_detail.Text != detail) _detail.Text = detail;
        for (int i = 0; i < _shiftButtons.Count; i++) _shiftButtons[i].SetPressedNoSignal(_sim.Shifts.Shifts[i].Id == selected.Shift);
        if (_payRow != null) _payRow.Visible = selected.PayRiseRequested > 0;

        _assignChoices.Clear();
        foreach (var dept in _sim.State.UnlockedDepartments)
            if (_sim.Assignment.CanJoinFloorTeam(selected, dept))
                _assignChoices.Add(($"{_sim.Db.Departments[dept].Name} floor team", 0, dept));
        foreach (var room in _sim.State.Rooms)
            if (room.Id == selected.RoomId || _sim.Assignment.OpenRequirementFor(selected, room) != null)
                _assignChoices.Add(($"{_sim.Db.Rooms[room.DefId].Name} (room at {room.X},{room.Y})", room.Id, ""));
        _assignChoices.Add(("No post", 0, ""));
        string assignSignature = selected.Id + ":" + string.Join("|", _assignChoices.Select(c => c.Label));
        if (assignSignature != _assignSignature)
        {
            _assignSignature = assignSignature;
            _assignOptions.Clear();
            foreach (var choice in _assignChoices) _assignOptions.AddItem(choice.Label);
            int current = _assignChoices.FindIndex(c => selected.RoomId != 0 ? c.RoomId == selected.RoomId : c.RoomId == 0 && c.DepartmentId == selected.DepartmentId);
            if (current >= 0) _assignOptions.Select(current);
        }
    }

    private static string ShortDuty(StaffMember s) => s.Duty switch
    {
        StaffDuty.OnDuty => "on duty",
        StaffDuty.OnBreak => "on a break",
        StaffDuty.GoingHome => "going home",
        StaffDuty.Sick => "off sick",
        _ => "off duty"
    };

    // ---------------------------------------------------------------- hiring

    private void ShowHireRoles()
    {
        SetTab(true);
        _page.AddChild(Ui.Label("Who do you want to hire?", 16));
        var list = Ui.VBox(6);
        _page.AddChild(Ui.Scroll(list));

        foreach (string kind in new[] { "doctor", "nurse" })
        {
            foreach (var role in _sim.Recruitment.HireableRoles(kind))
            {
                var r = role;
                list.AddChild(RoleButton($"Hire {role.Name}", $"{role.Grades.Count} grades, then choose a speciality", () => ShowGrades(r)));
            }
        }
        list.AddChild(Ui.Label("Other staff", 15, Ui.Heading));
        foreach (var role in _sim.Recruitment.HireableRoles("other").OrderBy(r => r.Category).ThenBy(r => r.Name))
        {
            var r = role;
            var grade = role.Grades[0];
            string detail = $"{role.Category}. {Ui.Money(grade.SalaryMin)} to {Ui.Money(role.Grades[^1].SalaryMax)} a year";
            list.AddChild(RoleButton(role.Name, detail, () =>
            {
                if (r.Grades.Count > 1) ShowGrades(r);
                else ShowCandidates(r, r.Grades[0], "");
            }));
        }
        int locked = _sim.Db.Roles.Values.Count(r => !_sim.Recruitment.IsRoleAvailable(r));
        if (locked > 0)
            list.AddChild(Ui.Label($"{locked} more roles become available as later departments unlock.", 13, Ui.Muted));
    }

    private static Button RoleButton(string title, string detail, Action action)
    {
        var b = Ui.Button($"{title}\n{detail}", action);
        b.Alignment = HorizontalAlignment.Left;
        b.CustomMinimumSize = new Vector2(0, 52);
        return b;
    }

    private void ShowGrades(StaffRoleDefinition role)
    {
        SetTab(true);
        var top = Ui.HBox(8);
        top.AddChild(Ui.Button("← Back", ShowHireRoles));
        top.AddChild(Ui.Label($"Hire {role.Name}: choose a grade", 16));
        _page.AddChild(top);
        var row = Ui.HBox(10);
        row.SizeFlagsVertical = SizeFlags.ExpandFill;
        _page.AddChild(row);
        foreach (var grade in role.Grades.OrderBy(g => g.Rank))
        {
            var g = grade;
            var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            card.AddThemeStyleboxOverride("panel", Ui.Box(Ui.BgLight, 8, 14, Ui.Border));
            var box = Ui.VBox(8);
            card.AddChild(box);
            box.AddChild(Ui.Label(grade.Name, 20));
            box.AddChild(Ui.Label($"{Ui.Money(grade.SalaryMin)} to {Ui.Money(grade.SalaryMax)} a year", 15, Ui.Good));
            box.AddChild(Ui.Label($"Experience: {grade.ExperienceMin} to {grade.ExperienceMax} years", 14));
            box.AddChild(Ui.Label($"Skill: {grade.SkillMin * 100:F0}% to {grade.SkillMax * 100:F0}%", 14));
            box.AddChild(Ui.Label("Qualifications: " + (grade.Qualifications.Count == 0 ? "none required" : string.Join(", ", grade.Qualifications)), 13, Ui.Muted, wrap: true));
            box.AddChild(Ui.Label(grade.Description, 13, Ui.Muted, wrap: true));
            var spacer = new Control { SizeFlagsVertical = SizeFlags.ExpandFill };
            box.AddChild(spacer);
            box.AddChild(Ui.Button($"Choose {grade.Name}", () =>
            {
                if (role.Kind == "other") ShowCandidates(role, g, "");
                else ShowSpecialityPopup(role, g);
            }));
            row.AddChild(card);
        }
    }

    private void ShowSpecialityPopup(StaffRoleDefinition role, GradeDefinition grade)
    {
        var hud = GameRoot.I.Hud!;
        var box = hud.OpenDialog($"{grade.Name}: choose a speciality", "Only specialities for departments you have unlocked can be recruited.");
        var available = _sim.Recruitment.AvailableSpecialities(role.Kind).ToList();
        foreach (var spec in available)
        {
            var s = spec;
            var b = Ui.Button(spec.Name, () =>
            {
                hud.CloseDialog();
                ShowCandidates(role, grade, s.Id);
            });
            b.CustomMinimumSize = new Vector2(0, 40);
            box.AddChild(b);
        }
        var lockedNames = _sim.Db.Specialities.Values.Where(s => s.Kind == role.Kind && !available.Contains(s)).Select(s => s.Name).ToList();
        if (lockedNames.Count > 0)
            box.AddChild(Ui.Label("Locked for now: " + string.Join(", ", lockedNames), 12, Ui.Muted, wrap: true));
        box.AddChild(Ui.Button("Cancel", hud.CloseDialog));
    }

    private void ShowCandidates(StaffRoleDefinition role, GradeDefinition grade, string specialityId)
    {
        SetTab(true);
        var top = Ui.HBox(8);
        top.AddChild(Ui.Button("← Back", () =>
        {
            if (role.Grades.Count > 1) ShowGrades(role);
            else ShowHireRoles();
        }));
        top.AddChild(Ui.Label("Candidates: " + StaffMatcher.Title(_sim.Db, role.Id, grade.Id, specialityId), 16));
        _page.AddChild(top);
        _page.AddChild(Ui.Label("New candidates apply each day. A better reputation attracts stronger applicants.", 13, Ui.Muted));
        var list = Ui.VBox(8);
        _page.AddChild(Ui.Scroll(list));

        var candidates = _sim.Recruitment.GetCandidates(role.Id, grade.Id, specialityId);
        if (candidates.Count == 0) list.AddChild(Ui.Label("Nobody else has applied today. Try again tomorrow."));
        foreach (var candidate in candidates.OrderByDescending(c => c.Skill))
        {
            var c = candidate;
            var card = new PanelContainer();
            card.AddThemeStyleboxOverride("panel", Ui.Box(Ui.BgLight, 6, 10, Ui.Border));
            var row = Ui.HBox(14);
            card.AddChild(row);
            var info = Ui.Rich();
            info.Text = $"[font_size=17][b]{c.Name}[/b][/font_size]    {Ui.Money(c.Salary)} a year\n" +
                        $"Skill {Ui.Bar(c.Skill, Ui.Good, 14)} {c.Skill * 100:F0}%    Experience {c.ExperienceYears} years    Work rate ×{c.Efficiency:0.00}\n" +
                        $"[color={Ui.Hex(Ui.Muted)}]{(c.Qualifications.Count == 0 ? "No formal qualifications needed" : string.Join(", ", c.Qualifications))}[/color]";
            row.AddChild(info);
            var hire = Ui.Button("Hire", () =>
            {
                var (staff, message) = _sim.Recruitment.Hire(c.Id);
                var hud = GameRoot.I.Hud!;
                hud.Alert(message, staff != null ? AlertLevel.Info : AlertLevel.Warning);
                if (staff != null)
                {
                    // New starters are given a post straight away where one fits; it can be changed on the roster.
                    _sim.Assignment.AutoAssignAll();
                    var sh = _sim.Shifts.ShiftOf(staff);
                    hud.Alert($"{staff.Name}'s post: {_sim.Assignment.AssignmentText(staff)}, on {sh.Name.ToLowerInvariant()} shifts ({sh.Description}). Change it on the roster.", AlertLevel.Info);
                }
                ShowCandidates(role, grade, specialityId);
            });
            hire.CustomMinimumSize = new Vector2(90, 40);
            hire.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(hire);
            list.AddChild(card);
        }
    }
}
