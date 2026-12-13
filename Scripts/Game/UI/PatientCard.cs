using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Management;
using BlueprintHospital.Sim.Medical;
using BlueprintHospital.Sim.Patients;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// The selected patient's record, laid out as in Blueprint Hospital 3D. The top always shows who they are, their
/// journey through the hospital, their latest vital signs (each coloured by its NEWS2 score) and the NEWS2 total;
/// below, five tabs: Overview, Obs, Tests, Treatment and History. It shows only what the staff know: the true
/// illness appears in the records once the patient has left.
/// </summary>
public partial class PatientCard : GameWindow
{
    public enum Page { Overview, Obs, Tests, Treatment, History }

    private static readonly Color BlueCard = new("#f2f6fc"), BlueLine = new("#d6e2f3"), BlueText = new("#1f5fbf");
    private static readonly Color PurpleText = new("#6b4fbb"), PurpleCard = new("#efebfa"), PurpleLine = new("#d9cff3");
    private static readonly Color RedCard = new("#fdecec"), RedLine = new("#f5c2c2");
    private static readonly Color AmberCard = new("#fff6e6"), AmberLine = new("#f0c878");
    private static readonly Color GreenCard = new("#e9f6ec"), GreenLine = new("#bfe3c6");
    private static readonly Color TealText = new("#0e7c7c"), TealCard = new("#e8f5f5"), TealLine = new("#bfe0e0");
    private static readonly Color PinkText = new("#b0457a"), PinkCard = new("#f9eaf1"), PinkLine = new("#efc9da");
    private static readonly Color PlainLine = new("#e3e9ee");
    /// <summary>Background for a vital sign by its NEWS2 part score (0-3).</summary>
    private static readonly Color[] ScoreFill = { new("#f2f5f8"), new("#fff3cc"), new("#ffe0bd"), new("#fbd0d0") };

    private readonly Simulation _sim;
    private int _patientId;
    private Page _page = Page.Overview;
    private string _signature = "";

    private readonly (PanelContainer Badge, Label Initials) _avatar = Ui.Avatar(48);
    private readonly Label _name = Ui.Strong("", 20), _subtitle = Ui.Label("", 13, Ui.Muted);
    private readonly (PanelContainer Chip, Label Text) _ragChip = Ui.Chip(), _placeChip = Ui.Chip(), _arrivalChip = Ui.Chip(), _timeChip = Ui.Chip();
    private readonly JourneyBar _journey = new();
    private readonly List<(PanelContainer Tile, Label Value)> _vitals = new();
    private readonly PanelContainer _newsBar = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly RichTextLabel _newsText = Ui.Rt("", 13, expand: true);
    private readonly Label _newsTime = Ui.Label("", 12);
    private readonly List<(Button Button, PanelContainer Badge, Label BadgeText, TextureRect Icon, Label Text, string IconName)> _tabs = new();
    private readonly VBoxContainer _cards = Ui.VBox(8);
    private readonly ScrollContainer _scroll;
    private readonly HBoxContainer _actions = Ui.HBox(6);
    private Button _accept = null!, _order = null!;
    private OptionButton _tests = null!;
    private readonly List<string> _testIds = new();
    private string _testSignature = "";

    public int PatientId => _patientId;
    public Page Showing => _page;

    public PatientCard(Simulation sim, int patientId) : base(new Vector2(420, 0), 16)
    {
        _sim = sim;
        _patientId = patientId;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.AddThemeConstantOverride("separation", 9);

        // Who they are.
        var header = Ui.HBox(12);
        header.AddChild(_avatar.Badge);
        _avatar.Badge.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var who = Ui.VBox(0);
        who.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        who.Alignment = BoxContainer.AlignmentMode.Center;
        _name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _name.ClipText = true;
        _subtitle.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _subtitle.ClipText = true;
        who.AddChild(_name);
        who.AddChild(_subtitle);
        header.AddChild(who);
        header.AddChild(Ui.CloseButton(Close));
        Body.AddChild(header);

        var chips = new HFlowContainer();
        chips.AddThemeConstantOverride("h_separation", 6);
        chips.AddThemeConstantOverride("v_separation", 5);
        foreach (var c in new[] { _ragChip, _placeChip, _arrivalChip, _timeChip }) chips.AddChild(c.Chip);
        Body.AddChild(chips);

        var journeyBox = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        journeyBox.AddThemeStyleboxOverride("panel", Ui.Inset(new Color("#f4faf5"), new Color("#d7eedb"), 12, 8, 7));
        journeyBox.AddChild(_journey);
        Body.AddChild(journeyBox);

        Body.AddChild(BuildVitals());

        var newsRow = Ui.HBox(8);
        _newsText.AddThemeFontSizeOverride("bold_font_size", 15);
        _newsTime.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        newsRow.AddChild(_newsText);
        newsRow.AddChild(_newsTime);
        _newsBar.AddChild(newsRow);
        Body.AddChild(_newsBar);

        Body.AddChild(BuildTabs());

        _scroll = Ui.Scroll(_cards);
        _scroll.CustomMinimumSize = new Vector2(0, 120);
        Body.AddChild(_scroll);

        BuildActions();
        Body.AddChild(_actions);

        var find = Ui.Primary(Ui.Button("Find on map", () =>
        {
            if (_sim.PatientById(_patientId) is { } p) GameRoot.I.Camera.CentreOn(p.X, p.Y);
        }, "Centre the view on this patient"), 42);
        Body.AddChild(find);
        Refresh();
    }

    public void Select(int patientId)
    {
        _patientId = patientId;
        _signature = "";
        _testSignature = "";
        Refresh();
    }

    public void ShowPage(Page page)
    {
        _page = page;
        _signature = "";
        _scroll.ScrollVertical = 0;
        Refresh();
    }

    // ---------------------------------------------------------------- building

    private Control BuildVitals()
    {
        var row = Ui.HBox(5);
        foreach (string caption in new[] { "HR", "BP", "RR", "SpO₂", "TEMP", "PAIN" })
        {
            var stack = Ui.VBox(-3);
            stack.MouseFilter = MouseFilterEnum.Ignore;
            var value = Ui.Strong("–", 15);
            value.HorizontalAlignment = HorizontalAlignment.Center;
            var label = Ui.Label(caption, 10, Ui.Muted);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            stack.AddChild(value);
            stack.AddChild(label);
            var tile = new PanelContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = caption == "BP" ? 1.45f : 1f, MouseFilter = MouseFilterEnum.Pass
            };
            tile.AddChild(stack);
            row.AddChild(tile);
            _vitals.Add((tile, value));
        }
        return row;
    }

    private Control BuildTabs()
    {
        var row = Ui.HBox(4);
        var tabs = new[]
        {
            (Page.Overview, "user", "Where they are, the working diagnosis and what they are waiting for"),
            (Page.Obs, "heart", "Observations, NEWS2 and symptoms"),
            (Page.Tests, "flask-conical", "Tests and results"),
            (Page.Treatment, "pill", "What the doctor suspects, and the treatment"),
            (Page.History, "clock", "Everything that has happened")
        };
        foreach (var (page, icon, tip) in tabs)
        {
            var b = new Button { ToggleMode = true, FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 50), TooltipText = tip };
            Ui.StyleTab(b);
            var inside = Ui.VBox(1);
            inside.Alignment = BoxContainer.AlignmentMode.Center;
            inside.MouseFilter = MouseFilterEnum.Ignore;
            var iconRect = Icons.Smooth(new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(18, 18), SizeFlagsHorizontal = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore
            });
            var text = Ui.Label(page.ToString(), 12);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.MouseFilter = MouseFilterEnum.Ignore;
            inside.AddChild(iconRect);
            inside.AddChild(text);
            b.AddChild(inside);
            inside.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

            var badge = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
            var badgeText = Ui.Strong("", 10, Colors.White);
            badgeText.HorizontalAlignment = HorizontalAlignment.Center;
            badge.AddChild(badgeText);
            b.AddChild(badge);
            badge.Position = new Vector2(48, -6);

            var which = page;
            b.Pressed += () => ShowPage(which);
            row.AddChild(b);
            _tabs.Add((b, badge, badgeText, iconRect, text, icon));
        }
        return Ui.TabTrack(row);
    }

    private void StyleTabs()
    {
        for (int i = 0; i < _tabs.Count; i++)
        {
            var (button, _, _, icon, text, name) = _tabs[i];
            bool on = i == (int)_page;
            button.SetPressedNoSignal(on);
            var colour = on ? Colors.White : new Color("#3e4c59");
            icon.Texture = Icons.Get(name, 18, colour);
            text.AddThemeColorOverride("font_color", colour);
        }
    }

    private void SetBadge(Page page, int count)
    {
        var (_, badge, label, _, _, _) = _tabs[(int)page];
        badge.Visible = count > 0;
        label.Text = count.ToString();
        badge.AddThemeStyleboxOverride("panel", Ui.Inset(new Color("#ef6c00"), null, 8, 5, 0));
    }

    private void BuildActions()
    {
        _accept = Ui.Button("Accept diagnosis now", () =>
        {
            bool ok = _sim.AEFlow.RequestDiagnoseNow(_patientId);
            GameRoot.I.Hud!.Alert(ok ? "The doctor will commit to the leading diagnosis." : "The patient has not been examined yet, or is already diagnosed.", ok ? AlertLevel.Info : AlertLevel.Warning);
        }, "Tell the doctor to stop testing and treat the most likely illness");
        _tests = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, CustomMinimumSize = new Vector2(120, 0) };
        _order = Ui.Button("Order test", () =>
        {
            if (_tests.Selected < 0 || _tests.Selected >= _testIds.Count) return;
            string id = _testIds[_tests.Selected];
            bool ok = _sim.AEFlow.RequestTest(_patientId, id);
            GameRoot.I.Hud!.Alert(ok ? $"{_sim.Db.Tests[id].Name} will be done next." : "That test cannot be done for this patient right now.", ok ? AlertLevel.Info : AlertLevel.Warning);
        }, "Have this test done next, whatever the doctor would have chosen");
        _actions.AddChild(_accept);
        _actions.AddChild(_tests);
        _actions.AddChild(_order);
    }

    // ---------------------------------------------------------------- refreshing

    private static string H(Color c) => Ui.Hex(c);

    public override void Refresh()
    {
        var p = _sim.PatientById(_patientId);
        if (p == null)
        {
            _name.Text = "Patient has left";
            _subtitle.Text = "Their record is in the Journal, under Patient records.";
            Ui.Clear(_cards);
            _actions.Visible = false;
            return;
        }
        long now = _sim.State.TimeSeconds;
        int rag = Boards.Rag(p.TriageCategory);
        var ragColour = p.State == PatientState.Deceased ? new Color("#3e4c59") : Ui.RagColor(rag);

        // Header and chips.
        Ui.SetAvatar(_avatar, p.Name, ragColour);
        Ui.Set(_name, $"{p.Name}, {(p.IsBaby ? "newborn" : p.Age.ToString())}");
        string complaint = p.KnownSymptoms.Select(s => _sim.Db.Symptoms.TryGetValue(s, out var d) && d.Kind == "reported" ? d.Name : null).FirstOrDefault(n => n != null) ?? "";
        Ui.Set(_subtitle, complaint == "" ? p.Gender : $"{p.Gender} · {complaint}");
        string ragName = p.State == PatientState.Deceased ? "Died" : rag switch { 0 => "Red", 1 => "Amber", 2 => "Green", _ => "Not triaged" };
        Ui.SetChip(_ragChip, ragName, ragColour, rag == 1 ? Ui.AmberInk : Colors.White);
        Ui.SetChip(_placeChip, _sim.LocationName(p), Ui.Ground, Ui.Text);
        Ui.SetChip(_arrivalChip, ArrivalText(p), Ui.Ground, Ui.Text);
        bool admitted = p.AdmittedAt > 0;
        double minutes = (now - p.ArrivedAt) / 60.0;
        Ui.SetChip(_timeChip, $"{Ui.Duration(minutes)} {(admitted || p.AeLeftAt > 0 ? "in hospital" : p.AppointmentId != 0 ? "in clinic" : "in A&E")}", Ui.Ground, Ui.Text);

        _journey.Set(Journey(p));
        RefreshVitals(p, now);

        // Tabs and cards.
        SetBadge(Page.Tests, (p.PendingTestId != "" ? 1 : 0));
        StyleTabs();
        var cards = _page switch
        {
            Page.Overview => Overview(p, now),
            Page.Obs => Obs(p, now),
            Page.Tests => Tests(p),
            Page.Treatment => Treatment(p),
            _ => History(p)
        };
        string signature = _page + string.Join("\u0001", cards.Select(c => c.Title + c.Body + c.Tint));
        if (signature != _signature)
        {
            _signature = signature;
            Ui.Clear(_cards);
            foreach (var c in cards) _cards.AddChild(Card(c));
        }
        RefreshActions(p);
    }

    private static string ArrivalText(Patient p)
    {
        if (p.IsBaby) return "Born here";
        if (p.AppointmentId != 0) return "Clinic appointment";
        if (p.Elective) return "Planned admission";
        return p.ArrivalSource switch
        {
            ArrivalSource.Ambulance => "Ambulance",
            ArrivalSource.GpReferral => "GP referral",
            ArrivalSource.InpatientTransfer => "Transfer",
            ArrivalSource.SpecialistReferral => "Referral",
            _ => "Walked in"
        };
    }

    private void RefreshVitals(Patient p, long now)
    {
        var v = Vitals.For(p, now);
        string[] values = v == null
            ? new[] { "–", "–", "–", "–", "–", "–" }
            : new[] { $"{v.HeartRate}", $"{v.Systolic}/{v.Diastolic}", $"{v.RespiratoryRate}", $"{v.SpO2}%", $"{v.Temperature:0.0}", $"{v.Pain}/10" };
        // Part scores in tile order: HR, BP, RR, SpO2, temperature; pain is not part of NEWS2 (shaded when 4 or more).
        int[] scores = v == null ? new int[6] : new[] { v.Scores[0], v.Scores[1], v.Scores[2], v.Scores[3], v.Scores[4], v.Pain >= 7 ? 2 : v.Pain >= 4 ? 1 : 0 };
        for (int i = 0; i < _vitals.Count; i++)
        {
            var (tile, value) = _vitals[i];
            Ui.Set(value, values[i]);
            tile.AddThemeStyleboxOverride("panel", Ui.Inset(ScoreFill[Math.Clamp(scores[i], 0, 3)], null, 9, 4, 6));
            value.AddThemeColorOverride("font_color", scores[i] >= 3 ? Ui.RedText : Ui.Text);
        }

        if (v == null)
        {
            _newsBar.AddThemeStyleboxOverride("panel", Ui.Inset(Ui.Ground, null, 10, 12, 7));
            Ui.Set(_newsText, $"[color={H(Ui.Muted)}]NEWS2 not scored yet: no observations taken[/color]");
            _newsTime.Text = "";
            return;
        }
        int total = v.News2;
        var (bg, fg, risk) = total >= 7 ? (Ui.RedTile, Colors.White, "High risk")
            : total >= 5 ? (new Color("#ef6c00"), Colors.White, "Medium risk")
            : v.RedScore ? (Ui.AmberTile, Ui.AmberInk, "Low–medium risk")
            : total >= 1 ? (Ui.AmberTile, Ui.AmberInk, "Low risk") : (Ui.GreenTile, Colors.White, "Low risk");
        _newsBar.AddThemeStyleboxOverride("panel", Ui.Inset(bg, null, 10, 12, 7));
        string trend = p.Responding ? "improving" : p.Condition < 40 ? "worsening" : "steady";
        Ui.Set(_newsText, $"[color={H(fg)}]NEWS2  [b]{total}[/b]   {risk} · {trend}[/color]");
        _newsTime.Text = SimulationClock.TimeOfDay(v.TakenAt);
        _newsTime.AddThemeColorOverride("font_color", fg);
    }

    private List<(string Label, int State)> Journey(Patient p)
    {
        // State: 0 to do, 1 now, 2 done.
        var steps = new List<(string, bool)>();
        if (p.AppointmentId != 0)
        {
            steps.Add(("Arrived", true));
            steps.Add(("Checked in", p.State >= PatientState.OpToWaiting));
            steps.Add(("Seen", p.State > PatientState.OpConsulting || p.State == PatientState.Leaving));
            steps.Add(("Home", p.State == PatientState.Leaving));
        }
        else if (p.Elective)
        {
            steps.Add(("Arrived", true));
            steps.Add(("Checked", p.State > PatientState.ElectiveCheck));
            steps.Add(("Procedure", p.State > PatientState.InProcedure || p.State is PatientState.InRecovery or PatientState.Leaving || p.AdmittedAt > 0));
            steps.Add(("Recovery", p.State is PatientState.InDischargeLounge or PatientState.Leaving || p.AdmittedAt > 0));
            steps.Add(("Ward / home", p.State == PatientState.Leaving || p.AdmittedAt > 0));
        }
        else
        {
            steps.Add(("Arrived", true));
            steps.Add(("Triaged", p.TriageCategory > 0));
            steps.Add(("Seen", p.Examined));
            steps.Add(("Diagnosed", p.DiagnosisIllnessId != ""));
            steps.Add(("Treated", p.Responding || p.CompletedTreatments.Count > 0));
            steps.Add(("Ward / home", p.AdmittedAt > 0 || p.State == PatientState.Leaving));
        }
        var result = new List<(string, int)>();
        bool current = false;
        foreach (var (label, done) in steps)
        {
            if (done) result.Add((label, 2));
            else if (!current) { result.Add((label, 1)); current = true; }
            else result.Add((label, 0));
        }
        return result;
    }

    // ---------------------------------------------------------------- cards

    private sealed record CardSpec(string Title, string Body, string Tint);

    private Control Card(CardSpec c)
    {
        var (bg, line, title) = c.Tint switch
        {
            "blue" => (BlueCard, BlueLine, BlueText),
            "purple" => (PurpleCard, PurpleLine, PurpleText),
            "red" => (RedCard, RedLine, Ui.RedText),
            "amber" => (AmberCard, AmberLine, Ui.AmberText),
            "green" => (GreenCard, GreenLine, Ui.GreenText),
            "teal" => (TealCard, TealLine, TealText),
            "pink" => (PinkCard, PinkLine, PinkText),
            "grey" => (Ui.Subtle, PlainLine, Ui.Muted),
            _ => (Colors.White, PlainLine, BlueText)
        };
        var stack = Ui.VBox(3);
        stack.MouseFilter = MouseFilterEnum.Ignore;
        if (c.Title != "") stack.AddChild(Ui.Caps(c.Title, title));
        stack.AddChild(Ui.Rt(c.Body, 14, wrap: true));
        return Ui.Section(stack, bg, line, 11, 8);
    }

    private string Muted(string text) => $"[color={H(Ui.Muted)}]{text}[/color]";

    private List<CardSpec> Overview(Patient p, long now)
    {
        var cards = new List<CardSpec>
        {
            new("Right now", $"{_sim.LocationName(p)}\n{Muted(AEFlowSystem.StateText(p.State))}", "blue")
        };

        string diagnosis;
        if (p.DiagnosisIllnessId != "") diagnosis = $"[b]{_sim.Db.Illnesses[p.DiagnosisIllnessId].Name}[/b]  {Muted($"{p.DiagnosisConfidence * 100:0}% sure")}";
        else if (p.Differential.FirstOrDefault(d => d.Confidence >= 0.05) is { } lead)
            diagnosis = $"Not made yet\n{Muted($"Most likely {_sim.Db.Illnesses[lead.IllnessId].Name} ({lead.Confidence * 100:0}%)")}";
        else diagnosis = Muted("Not made yet");
        cards.Add(new("Working diagnosis", diagnosis, "purple"));

        var waiting = new List<string>();
        if (p.PendingTestId != "" && _sim.Db.Tests.TryGetValue(p.PendingTestId, out var test)) waiting.Add(test.Name);
        foreach (string t in p.PendingTreatments) if (_sim.Db.Treatments.TryGetValue(t, out var tr)) waiting.Add(tr.Name);
        if (p.State == PatientState.AwaitingBed) waiting.Add($"A ward bed  {Muted($"since {SimulationClock.TimeOfDay(p.BedRequestedAt)}")}");
        if (p.State == PatientState.AwaitingTheatre) waiting.Add("Theatre");
        if (p.State is PatientState.WaitingTreatment) waiting.Add("A cubicle");
        if (p.State is PatientState.WaitingTriage) waiting.Add("Triage");
        if (p.State is PatientState.AwaitingAssessment) waiting.Add("A doctor to see them");
        if (waiting.Count > 0) cards.Add(new("Waiting for", string.Join("\n", waiting), "white"));

        void Lines(string title, List<string> lines, string tint)
        {
            if (lines.Count > 0) cards.Add(new(title, string.Join("\n", lines), tint));
        }
        Lines("Clinic appointment", _sim.Outpatients.PatientLines(p), "teal");
        Lines("Operation", _sim.Surgery.PatientLines(p), "teal");
        Lines(p.IsBaby ? "Newborn" : "Maternity", _sim.Maternity.PatientLines(p), "pink");
        var stay = _sim.Inpatient.PatientLines(p);
        if (p.AdmittedAt > 0) stay.Insert(0, $"Recovery {p.RecoveryProgress:0}%  ·  admitted {SimulationClock.TimeOfDay(p.AdmittedAt)}");
        Lines("Inpatient stay", stay, "green");

        string how = p.IsBaby ? "Born here" : p.AppointmentId != 0 ? "Came for a clinic appointment" : p.Elective ? "Planned admission from the waiting list"
            : p.ArrivalSource == ArrivalSource.Ambulance ? "Arrived by ambulance" : "Arrived on foot";
        string arrival = $"{how} at {SimulationClock.TimeOfDay(p.ArrivedAt)}";
        if (p.TriageCategory > 0) arrival += $"\n{Muted($"Triage: {PatientTriageSystem.CategoryNames[p.TriageCategory]}")}";
        if (p.IsBounceBack) arrival += $"\n[color={H(Ui.AmberText)}]Return visit after a missed diagnosis[/color]";
        cards.Add(new("Arrival", arrival, "grey"));
        return cards;
    }

    private List<CardSpec> Obs(Patient p, long now)
    {
        var cards = new List<CardSpec>();
        var v = Vitals.For(p, now);
        if (v == null) cards.Add(new("Observations", Muted("No observations taken yet. They are done at triage or handover."), "white"));
        else
        {
            string Row(string name, string value, int score) =>
                $"[cell]{name}[/cell][cell]   [b]{value}[/b][/cell][cell]   {(score == 0 ? Muted("0") : $"[color={H(score >= 3 ? Ui.RedText : Ui.AmberText)}][b]{score}[/b][/color]")}[/cell]";
            var sb = new StringBuilder("[table=3]");
            sb.Append($"[cell]{Muted("Parameter")}[/cell][cell]   {Muted("Reading")}[/cell][cell]   {Muted("Score")}[/cell]");
            sb.Append(Row("Respiration rate", $"{v.RespiratoryRate} /min", v.Scores[2]));
            sb.Append(Row("Oxygen saturation", $"{v.SpO2}% on air", v.Scores[3]));
            sb.Append(Row("Blood pressure", $"{v.Systolic}/{v.Diastolic}", v.Scores[1]));
            sb.Append(Row("Pulse", $"{v.HeartRate} /min", v.Scores[0]));
            sb.Append(Row("Consciousness", v.NewConfusion ? "New confusion" : "Alert", v.Scores[5]));
            sb.Append(Row("Temperature", $"{v.Temperature:0.0} °C", v.Scores[4]));
            sb.Append("[/table]");
            sb.Append($"\nNEWS2 total [b]{v.News2}[/b] ({v.Risk} risk)  {Muted($"· taken {SimulationClock.TimeOfDay(v.TakenAt)}")}");
            cards.Add(new("Observations", sb.ToString(), "white"));
        }

        string Names(IEnumerable<string> ids) => string.Join(", ", ids.Select(s => _sim.Db.Symptoms.TryGetValue(s, out var d) ? d.Name : s));
        cards.Add(new("Symptoms and findings", p.KnownSymptoms.Count == 0 ? Muted("Nothing recorded yet.") : Names(p.KnownSymptoms), "amber"));
        if (p.KnownAbsent.Count > 0) cards.Add(new("Checked and not found", Names(p.KnownAbsent), "grey"));
        var conditionColour = p.Condition < 30 ? Ui.RedText : p.Condition < 60 ? Ui.AmberText : Ui.GreenText;
        cards.Add(new("How unwell", $"{Ui.Bar(p.Condition / 100.0, conditionColour, 22)}  [b]{p.Condition:0}[/b]/100 {Muted("(100 is well)")}", "white"));
        return cards;
    }

    private List<CardSpec> Tests(Patient p)
    {
        var cards = new List<CardSpec>();
        if (p.PendingTestId != "" && _sim.Db.Tests.TryGetValue(p.PendingTestId, out var pending))
            cards.Add(new("Waiting for", pending.Name, "amber"));
        if (p.TestResults.Count > 0)
        {
            var lines = p.TestResults.Select(r =>
                $"{(_sim.Db.Tests.TryGetValue(r.TestId, out var t) ? t.Name : r.TestId)}   " +
                (r.Positive ? $"[color={H(Ui.AmberText)}][b]abnormal[/b][/color]" : $"[color={H(Ui.GreenText)}]normal[/color]") +
                $"  {Muted(SimulationClock.TimeOfDay(r.Time))}");
            cards.Add(new("Results", string.Join("\n", lines), "white"));
        }
        if (p.UnavailableTests.Count > 0)
            cards.Add(new("Can't be done here", string.Join("\n", p.UnavailableTests.Select(id => _sim.Db.Tests.TryGetValue(id, out var t) ? t.Name : id)), "red"));
        if (cards.Count == 0) cards.Add(new("Tests", Muted("No tests yet."), "white"));
        return cards;
    }

    private List<CardSpec> Treatment(Patient p)
    {
        var cards = new List<CardSpec>();
        if (p.DiagnosisIllnessId != "")
            cards.Add(new("Diagnosis", $"[b]{_sim.Db.Illnesses[p.DiagnosisIllnessId].Name}[/b]  {Muted($"at {p.DiagnosisConfidence * 100:0}% confidence")}", "purple"));
        else if (p.Differential.Count == 0) cards.Add(new("What the doctor suspects", Muted("Not assessed yet."), "purple"));
        else
        {
            var lines = p.Differential.Where(d => d.Confidence >= 0.01).Take(5)
                .Select(d => $"{Ui.Bar(d.Confidence, Ui.PurpleTile, 14)} {d.Confidence * 100,3:0}%  {_sim.Db.Illnesses[d.IllnessId].Name}");
            double threshold = _sim.Clinical.EffectiveThreshold(p);
            cards.Add(new("What the doctor suspects", string.Join("\n", lines) + "\n" +
                Muted($"The doctor commits at {threshold * 100:0}% certainty{(p.Condition < 40 ? " (lower because they are very unwell)" : "")}."), "purple"));
        }
        if (p.FailedDiagnoses.Count > 0)
            cards.Add(new("Ruled out", string.Join(", ", p.FailedDiagnoses.Select(d => _sim.Db.Illnesses[d].Name)) + Muted("  (treatment did not work)"), "red"));
        var treatments = new List<string>();
        foreach (string t in p.CompletedTreatments) treatments.Add($"{Ui.Tick(true)} {_sim.Db.Treatments[t].Name}");
        foreach (string t in p.FailedTreatments) treatments.Add($"{Ui.Tick(false)} {_sim.Db.Treatments[t].Name} {Muted("(did not work)")}");
        foreach (string t in p.PendingTreatments) treatments.Add($"… {_sim.Db.Treatments[t].Name} {Muted("(to do)")}");
        if (p.Prescription.Count > 0) treatments.Add(Muted("Take-home prescription: ") + string.Join(", ", p.Prescription.Select(m => _sim.Db.Medicines.TryGetValue(m, out var d) ? d.Name : m)));
        cards.Add(new("Treatment", treatments.Count == 0 ? Muted("No treatment yet.") : string.Join("\n", treatments), "green"));
        if (p.Responding) cards.Add(new("", $"[color={H(Ui.GreenText)}]Responding to treatment[/color]", "green"));
        return cards;
    }

    private List<CardSpec> History(Patient p)
    {
        if (p.History.Count == 0) return new() { new("History", Muted("Nothing yet."), "white") };
        var lines = Enumerable.Reverse(p.History).Take(40).Select(e => $"{Muted(SimulationClock.TimeOfDay(e.Time))}   {e.Text}");
        return new() { new("History", string.Join("\n", lines), "white") };
    }

    private void RefreshActions(Patient p)
    {
        bool live = p.State is not (PatientState.Deceased or PatientState.BeingRemoved or PatientState.Leaving);
        bool canOverride = live && p.Examined && p.DiagnosisIllnessId == "";
        _actions.Visible = _page is Page.Tests or Page.Treatment && canOverride;
        _accept.Visible = _page == Page.Treatment;
        _tests.Visible = _order.Visible = _page == Page.Tests;
        if (!_actions.Visible) return;
        var orderable = _sim.Db.Tests.Values
            .Where(t => _sim.Clinical.IsOrderable(t) && _sim.Clinical.Availability(t, p).Ok && p.TestResults.All(r => r.TestId != t.Id)).ToList();
        string signature = p.Id + ":" + string.Join(",", orderable.Select(t => t.Id));
        if (signature != _testSignature)
        {
            _testSignature = signature;
            _tests.Clear();
            _testIds.Clear();
            foreach (var t in orderable)
            {
                _tests.AddItem($"{t.Name} ({Ui.Money(t.Cost)})");
                _testIds.Add(t.Id);
            }
        }
        _order.Disabled = orderable.Count == 0;
    }
}

/// <summary>The progress stepper across the top of the patient card: ticks for steps done, a ring for the current one.</summary>
public partial class JourneyBar : Control
{
    private List<(string Label, int State)> _steps = new();
    private static readonly Color Done = new("#2e9e57"), Now = new("#1f5fbf"), Todo = new("#c3ccd4");

    public JourneyBar()
    {
        CustomMinimumSize = new Vector2(0, 54);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void Set(List<(string Label, int State)> steps)
    {
        if (steps.SequenceEqual(_steps)) return;
        _steps = steps;
        QueueRedraw();
    }

    public override void _Draw()
    {
        int n = _steps.Count;
        if (n == 0) return;
        float w = Size.X, slot = w / n;
        const float cy = 12, r = 8;
        for (int i = 0; i < n - 1; i++)
        {
            float x0 = slot * (i + 0.5f) + r + 2, x1 = slot * (i + 1.5f) - r - 2;
            DrawLine(new Vector2(x0, cy), new Vector2(x1, cy), _steps[i + 1].State > 0 ? Done : Todo, 2, true);
        }
        var font = Ui.Regular;
        var bold = Ui.SemiBold;
        for (int i = 0; i < n; i++)
        {
            var (label, state) = _steps[i];
            var c = new Vector2(slot * (i + 0.5f), cy);
            if (state == 2)
            {
                DrawCircle(c, r, Done, true, -1, true);
                DrawPolyline(new[] { c + new Vector2(-3.5f, 0), c + new Vector2(-1, 2.5f), c + new Vector2(4, -2.5f) }, Colors.White, 2, true);
            }
            else if (state == 1)
            {
                DrawCircle(c, r, Colors.White, true, -1, true);
                DrawArc(c, r - 1, 0, Mathf.Tau, 32, Now, 2.5f, true);
                DrawCircle(c, 3.5f, Now, true, -1, true);
            }
            else
            {
                DrawCircle(c, r, Colors.White, true, -1, true);
                DrawArc(c, r - 1, 0, Mathf.Tau, 32, Todo, 2, true);
            }
            var colour = state == 1 ? Now : state == 2 ? new Color("#3e4c59") : new Color("#7b8a97");
            var f = state == 1 ? bold : font;
            var lines = label.Contains(" / ") ? label.Replace(" / ", " /\n").Split('\n') : new[] { label };
            for (int l = 0; l < lines.Length; l++)
                DrawString(f, new Vector2(slot * i, cy + r + 15 + l * 13), lines[l].Trim(), HorizontalAlignment.Center, slot, 11, colour);
        }
    }
}
