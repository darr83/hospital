using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Management;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Staff;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// The Patients and Staff lists, opened from the left rail: one row per person with a colour stripe (the patient's
/// red, amber or green, or the member of staff's group), who they are and where they are. Click a row to open them.
/// </summary>
public partial class PeoplePanel : GameWindow
{
    private readonly Simulation _sim;
    private readonly Button _patientsTab, _staffTab;
    private readonly VBoxContainer _list = Ui.VBox(4);
    private readonly Label _empty;
    private string _signature = "\0";
    private bool _staff;

    public bool ShowingStaff => _staff;

    public PeoplePanel(Simulation sim, bool staff) : base(new Vector2(380, 0), 14)
    {
        _sim = sim;
        _staff = staff;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.AddThemeConstantOverride("separation", 10);
        var row = Ui.HBox(4);
        _patientsTab = Ui.Tab("Patients", () => ShowTab(false));
        _staffTab = Ui.Tab("Staff", () => ShowTab(true));
        row.AddChild(_patientsTab);
        row.AddChild(_staffTab);
        var top = Ui.HBox(8);
        var track = Ui.TabTrack(row);
        track.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(track);
        top.AddChild(Ui.CloseButton(Close));
        Body.AddChild(top);
        _empty = Ui.Label("", 14, Ui.Muted, wrap: true);
        Body.AddChild(_empty);
        Body.AddChild(Ui.Scroll(_list));
        ShowTab(staff);
    }

    public void ShowTab(bool staff)
    {
        _staff = staff;
        _patientsTab.SetPressedNoSignal(!staff);
        _staffTab.SetPressedNoSignal(staff);
        _signature = "\0";
        Refresh();
    }

    public override void Refresh()
    {
        var rows = _staff ? StaffRows() : PatientRows();
        string signature = (_staff ? "S" : "P") + string.Join("|", rows.Select(r => $"{r.Id}{r.Line1}{r.Line2}{r.Stripe.ToHtml()}"));
        if (signature == _signature) return;
        _signature = signature;
        Ui.Clear(_list);
        _empty.Text = rows.Count > 0 ? "" : _staff ? "Nobody works here yet. Hire staff from Hire on the left." : "No patients on site.";
        _empty.Visible = rows.Count == 0;
        foreach (var r in rows) _list.AddChild(Row(r));
    }

    private sealed record PersonRow(int Id, Color Stripe, string Line1, string Line2, Action Open);

    private List<PersonRow> PatientRows()
    {
        long now = _sim.State.TimeSeconds;
        return _sim.State.Patients
            .Where(p => p.State is not (PatientState.BeingRemoved))
            .OrderBy(p => Boards.Rag(p.TriageCategory) is var r && r < 0 ? 3 : r).ThenBy(p => p.ArrivedAt)
            .Select(p =>
            {
                bool admitted = p.AdmittedAt > 0;
                double minutes = (now - (admitted ? p.AdmittedAt : p.ArrivedAt)) / 60.0;
                string age = p.IsBaby ? "newborn" : p.Age.ToString();
                string line1 = $"{p.Name}, {age}  ·  {(admitted ? "Inpatient " : "")}{Ui.Duration(minutes)}";
                string line2 = $"{_sim.LocationName(p)}: {AEFlowSystem.StateText(p.State).ToLowerInvariant()}";
                var stripe = p.State == PatientState.Deceased ? new Color("#3e4c59") : Ui.RagColor(Boards.Rag(p.TriageCategory));
                int id = p.Id;
                return new PersonRow(id, stripe, line1, line2, () => GameRoot.I.Hud!.ShowPatient(id));
            }).ToList();
    }

    private static readonly Dictionary<string, string> CategoryColors = new()
    {
        ["Medical"] = "#1f8a8a", ["Nursing"] = "#1f5fbf", ["Surgery"] = "#00897b", ["Diagnostics"] = "#8e2448",
        ["Pharmacy"] = "#43a047", ["Allied Health"] = "#1a5e8a", ["Reception"] = "#7e6bc4", ["Support"] = "#3c6e47",
        ["Hospital Operations"] = "#5d6b78", ["Management"] = "#6e5a8c"
    };

    public static Color StaffColor(Simulation sim, StaffMember s) =>
        new(CategoryColors.GetValueOrDefault(sim.Db.Roles[s.RoleId].Category, "#6b7782"));

    private List<PersonRow> StaffRows() => _sim.State.Staff
        .Where(s => !s.Leaving || s.OnSite)
        .OrderBy(s => _sim.Db.Roles[s.RoleId].Category).ThenByDescending(s => s.GradeRank).ThenBy(s => s.Name)
        .Select(s =>
        {
            string tired = s.Fatigue >= 75 ? "exhausted" : s.Fatigue >= 50 ? "tired" : "fresh";
            string line1 = $"{s.Name}  ·  {_sim.Db.Roles[s.RoleId].Name}";
            string line2 = $"{StaffWindow.StatusText(_sim, s)}  ·  {(s.Shift == "night" ? "nights" : "days")}  ·  {tired}";
            int id = s.Id;
            return new PersonRow(id, StaffColor(_sim, s), line1, line2, () => GameRoot.I.Hud!.ShowStaffMember(id));
        }).ToList();

    private static Control Row(PersonRow r)
    {
        var row = Ui.HBox(6);
        row.AddChild(new ColorRect { CustomMinimumSize = new Vector2(5, 0), Color = r.Stripe, MouseFilter = MouseFilterEnum.Ignore });
        var button = new Button
        {
            Text = r.Line1 + "\n" + r.Line2, Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseDefaultCursorShape = CursorShape.PointingHand,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        button.AddThemeStyleboxOverride("normal", Ui.Inset(Ui.Subtle, null, 8, 10, 5));
        button.AddThemeStyleboxOverride("hover", Ui.Inset(Ui.BlueTint, null, 8, 10, 5));
        button.AddThemeStyleboxOverride("pressed", Ui.Inset(new Color("#d6e2f3"), null, 8, 10, 5));
        foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" })
            button.AddThemeColorOverride(c, Ui.Text);
        button.AddThemeFontOverride("font", Ui.Medium);
        button.AddThemeFontSizeOverride("font_size", 14);
        button.Pressed += r.Open;
        row.AddChild(button);
        return row;
    }
}
