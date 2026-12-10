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
    private readonly Button _rosterTab, _hireTab;
    private readonly VBoxContainer _page = Ui.VBox(8);

    // Roster page
    private ItemList? _list;
    private RichTextLabel? _detail;
    private OptionButton? _assignOptions;
    private readonly List<(string Label, int RoomId, string DepartmentId)> _assignChoices = new();
    private readonly List<int> _listIds = new();
    private string _listSignature = "", _assignSignature = "";
    private int _selectedId;
    private RichTextLabel? _shortages;
    private bool _hiring;

    public StaffWindow(Simulation sim) : base("Staff", new Vector2(1060, 620))
    {
        _sim = sim;
        var tabs = Ui.HBox(6);
        _rosterTab = Ui.Button("Roster", ShowRoster);
        _hireTab = Ui.Button("Hire staff", ShowHireRoles);
        _rosterTab.ToggleMode = true;
        _hireTab.ToggleMode = true;
        tabs.AddChild(_rosterTab);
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

    private void SetTab(bool hiring)
    {
        _hiring = hiring;
        _rosterTab.SetPressedNoSignal(!hiring);
        _hireTab.SetPressedNoSignal(hiring);
        Ui.Clear(_page);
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
        left.CustomMinimumSize = new Vector2(610, 0);
        left.SizeFlagsVertical = SizeFlags.ExpandFill;
        _list = new ItemList { SizeFlagsVertical = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _list.ItemSelected += index =>
        {
            _selectedId = _listIds[(int)index];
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
            var result = _sim.Assignment.Dismiss(id);
            GameRoot.I.Hud!.Alert(result.Message, AlertLevel.Info);
        });
    }

    private string StatusText(StaffMember s)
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
        if (_sim.Assignment.IsUnassigned(s)) return "No post";
        if (s.HasTarget) return "Walking";
        return _sim.Assignment.IsHospitalWide(s) ? "Available" : "At post";
    }

    public override void Refresh()
    {
        if (_hiring || _list == null || _detail == null || _assignOptions == null) return;
        var staff = _sim.State.Staff.OrderBy(s => _sim.Db.Roles[s.RoleId].Category).ThenByDescending(s => s.GradeRank).ThenBy(s => s.Name).ToList();
        var rows = staff.Select(s => $"{s.Name}   |   {StaffMatcher.Title(_sim.Db, s)}   |   {_sim.Assignment.AssignmentText(s)}").ToList();
        string signature = string.Join("\n", rows) + "#" + string.Join(",", staff.Select(s => s.Id));
        if (signature != _listSignature)
        {
            _listSignature = signature;
            _list.Clear();
            _listIds.Clear();
            for (int i = 0; i < staff.Count; i++)
            {
                _list.AddItem(rows[i]);
                _listIds.Add(staff[i].Id);
                if (_sim.Assignment.IsUnassigned(staff[i])) _list.SetItemCustomFgColor(i, Ui.Warn);
                if (staff[i].Id == _selectedId) _list.Select(i);
            }
        }

        var shortages = _sim.Assignment.Shortages();
        string shortageText = shortages.Count == 0
            ? $"[color={Ui.Hex(Ui.Good)}]All posts are filled.[/color]"
            : $"[b]Vacancies[/b]\n[color={Ui.Hex(Ui.Warn)}]" + string.Join("\n", shortages.Take(8)) + (shortages.Count > 8 ? $"\n…and {shortages.Count - 8} more" : "") + "[/color]";
        shortageText += $"\nSalary bill: {Ui.Money(_sim.Finance.DailySalaryBill)}/day for {staff.Count} staff";
        if (_shortages!.Text != shortageText) _shortages.Text = shortageText;

        var selected = _sim.StaffById(_selectedId);
        if (selected == null)
        {
            if (_detail.Text != "Select a member of staff.") _detail.Text = "Select a member of staff.";
            return;
        }
        var role = _sim.Db.Roles[selected.RoleId];
        string detail =
            $"[font_size=18][b]{selected.Name}[/b][/font_size]\n{StaffMatcher.Title(_sim.Db, selected)}\n\n" +
            $"Post: [b]{_sim.Assignment.AssignmentText(selected)}[/b]\n" +
            $"Doing now: {StatusText(selected)}\n\n" +
            $"Salary: {Ui.Money(selected.Salary)} a year\n" +
            $"Experience: {selected.ExperienceYears} years\n" +
            $"Skill: {Ui.Bar(selected.Skill, Ui.Good, 14)} {selected.Skill * 100:F0}%\n" +
            $"Work rate: ×{selected.Efficiency:0.00}\n" +
            $"Qualifications: {(selected.Qualifications.Count == 0 ? "None required" : string.Join(", ", selected.Qualifications))}\n" +
            $"Shift: {selected.Shift}    Morale: {selected.Morale:F0}    Status: {selected.EmploymentStatus}\n" +
            $"[color={Ui.Hex(Ui.Muted)}]{role.Category} staff[/color]";
        if (_detail.Text != detail) _detail.Text = detail;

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
        list.AddChild(Ui.Label("Other staff", 15, Ui.Accent.Lightened(0.45f)));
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
                    hud.Alert($"{staff.Name}'s post: {_sim.Assignment.AssignmentText(staff)}", AlertLevel.Info);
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
