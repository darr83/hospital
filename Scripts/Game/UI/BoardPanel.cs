using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Management;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// The hospital overview boards, opened from Hospital on the left rail: the A&amp;E board (red, amber and green
/// tiles, cubicles in use, free ward beds, ambulances and the headline targets), the Inpatients board (patients by
/// NEWS2 band, each ward's beds and stays, who is going home) and the Clinics board (waiting, in clinic, seen,
/// each clinic's progress). Laid out as in Blueprint Hospital 3D.
/// </summary>
public partial class BoardPanel : GameWindow
{
    public enum Board { Emergency, Inpatients, Clinics }

    private readonly Simulation _sim;
    private Board _board;
    private readonly RichTextLabel _title, _count;
    private readonly Dictionary<Board, Button> _tabs = new();
    private readonly VBoxContainer _aePage = Ui.VBox(10), _ipPage = Ui.VBox(10), _clPage = Ui.VBox(10);

    // A&E
    private readonly (RichTextLabel Count, RichTextLabel Detail)[] _aeTiles = new (RichTextLabel, RichTextLabel)[3];
    private readonly Dictionary<string, (CapacityBar Bar, RichTextLabel Figure)> _cubicles = new();
    private RichTextLabel _closed = null!, _triage = null!, _bedsFree = null!, _bedWait = null!, _ambulances = null!, _handover = null!;
    private CapacityBar _bedsBar = null!;
    private readonly Dictionary<string, RichTextLabel> _values = new();

    // Inpatients and clinics
    private readonly (RichTextLabel Count, RichTextLabel Detail)[] _ipTiles = new (RichTextLabel, RichTextLabel)[3];
    private readonly (RichTextLabel Count, RichTextLabel Detail)[] _clTiles = new (RichTextLabel, RichTextLabel)[3];
    private readonly VBoxContainer _wardRows = Ui.VBox(6), _clinicRows = Ui.VBox(6);
    private string _wardSignature = "", _clinicSignature = "";

    public Board Showing => _board;

    public BoardPanel(Simulation sim, Board board = Board.Emergency) : base(new Vector2(452, 0), 18)
    {
        _sim = sim;
        _board = board;
        Body.AddThemeConstantOverride("separation", 10);
        SizeFlagsVertical = SizeFlags.ShrinkBegin;

        var header = Ui.HBox(8);
        _title = Ui.Rt("", 18, expand: true);
        _title.AddThemeFontOverride("normal_font", Ui.SemiBold);
        header.AddChild(_title);
        _count = Ui.Rt("", 13, Ui.Muted);
        _count.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        header.AddChild(_count);
        header.AddChild(Ui.CloseButton(Close));
        Body.AddChild(header);

        var row = Ui.HBox(4);
        foreach (var (b, text) in new[] { (Board.Emergency, "A&E"), (Board.Inpatients, "Inpatients"), (Board.Clinics, "Clinics") })
        {
            var which = b;
            _tabs[b] = Ui.Tab(text, () => ShowBoard(which));
            row.AddChild(_tabs[b]);
        }
        Body.AddChild(Ui.TabTrack(row));

        BuildAe();
        BuildInpatients();
        BuildClinics();
        Body.AddChild(_aePage);
        Body.AddChild(_ipPage);
        Body.AddChild(_clPage);
        Refresh();
    }

    public void ShowBoard(Board board)
    {
        _board = board;
        Refresh();
    }

    // ---------------------------------------------------------------- building

    private static GridContainer Grid3()
    {
        var grid = new GridContainer { Columns = 3, MouseFilter = MouseFilterEnum.Ignore };
        grid.AddThemeConstantOverride("h_separation", 8);
        return grid;
    }

    private static Control TileRow((RichTextLabel, RichTextLabel)[] store, params (string Title, Color Colour, Color Ink)[] tiles)
    {
        var grid = Grid3();
        for (int i = 0; i < tiles.Length; i++)
        {
            var (title, colour, ink) = tiles[i];
            var stack = Ui.VBox(-2);
            stack.MouseFilter = MouseFilterEnum.Ignore;
            var caption = Ui.Rt(title, 12, ink);
            caption.AddThemeFontOverride("normal_font", Ui.SemiBold);
            stack.AddChild(caption);
            var count = Ui.Rt("0", 30, ink);
            count.AddThemeFontOverride("normal_font", Ui.SemiBold);
            stack.AddChild(count);
            var detail = Ui.Rt("", 11, ink);
            stack.AddChild(detail);
            var tile = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            tile.AddThemeStyleboxOverride("panel", Ui.Inset(colour, null, 12, 10, 7));
            tile.AddChild(stack);
            grid.AddChild(tile);
            store[i] = (count, detail);
        }
        return grid;
    }

    private static Control Titles(string left, string right)
    {
        var titles = Ui.HBox(8);
        titles.MouseFilter = MouseFilterEnum.Ignore;
        var l = Ui.Caps(left);
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        titles.AddChild(l);
        titles.AddChild(Ui.Caps(right));
        return titles;
    }

    private Control LineBox(string key, string caption)
    {
        var line = Ui.HBox(8);
        line.AddChild(Ui.Rt(caption, 14, expand: true));
        var value = Ui.Rt("", 14, align: HorizontalAlignment.Right);
        line.AddChild(value);
        _values[key] = value;
        return Ui.Section(line);
    }

    private Control Stats(params (string Key, string Title, string Note)[] stats)
    {
        var grid = Grid3();
        foreach (var (key, title, note) in stats)
        {
            var (tile, value) = Ui.StatTile(title, note);
            _values[key] = value;
            grid.AddChild(tile);
        }
        return grid;
    }

    private void BuildAe()
    {
        _closed = Ui.Rt("", 13, Ui.AmberText, wrap: true);
        _aePage.AddChild(_closed);
        _aePage.AddChild(TileRow(_aeTiles, ("RED", Ui.RedTile, Colors.White), ("AMBER", Ui.AmberTile, Ui.AmberInk), ("GREEN", Ui.GreenTile, Colors.White)));
        _triage = Ui.Rt("", 12, Ui.Muted);
        _aePage.AddChild(_triage);

        var rows = Ui.VBox(6);
        rows.AddChild(Titles("Cubicles", "In use"));
        foreach (var (name, colour) in new[] { ("Resus", Ui.RedTile), ("Majors", Ui.AmberTile), ("Minors", Ui.GreenTile) })
        {
            var row = Ui.HBox(8);
            var label = Ui.Label(name, 14);
            label.CustomMinimumSize = new Vector2(60, 0);
            row.AddChild(label);
            var bar = new CapacityBar(colour) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddChild(bar);
            var figure = Ui.Rt("", 14, align: HorizontalAlignment.Right);
            figure.CustomMinimumSize = new Vector2(44, 0);
            row.AddChild(figure);
            _cubicles[name] = (bar, figure);
            rows.AddChild(row);
        }
        _aePage.AddChild(Ui.Section(rows));

        var wards = Ui.VBox(6);
        var wardLine = Ui.HBox(8);
        wardLine.AddChild(Ui.Rt("Ward beds free", 14, expand: true));
        _bedsFree = Ui.Rt("", 14, align: HorizontalAlignment.Right);
        wardLine.AddChild(_bedsFree);
        wards.AddChild(wardLine);
        _bedsBar = new CapacityBar(Ui.Accent) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        wards.AddChild(_bedsBar);
        _bedWait = Ui.Rt("", 12, Ui.AmberText, wrap: true);
        wards.AddChild(_bedWait);
        var wardBox = Ui.Section(wards);
        wardBox.MouseFilter = MouseFilterEnum.Pass;
        wardBox.TooltipText = "Empty beds on your wards (the bar fills as beds are taken)";
        _aePage.AddChild(wardBox);

        var amb = Ui.HBox(8);
        _ambulances = Ui.Rt("", 14, expand: true);
        _handover = Ui.Rt("", 13, Ui.Muted);
        _handover.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        amb.AddChild(_ambulances);
        amb.AddChild(_handover);
        _aePage.AddChild(Ui.Section(amb));

        _aePage.AddChild(Stats(("four", "4-hour target", "95% standard"), ("wait", "To cubicle", "average wait"), ("accuracy", "Diagnosis", "accurate")));
    }

    private void BuildInpatients()
    {
        _ipPage.AddChild(TileRow(_ipTiles, ("RED", Ui.RedTile, Colors.White), ("AMBER", Ui.AmberTile, Ui.AmberInk), ("GREEN", Ui.GreenTile, Colors.White)));
        var rows = Ui.VBox(6);
        rows.AddChild(Titles("Wards", "Beds · avg stay"));
        rows.AddChild(_wardRows);
        _ipPage.AddChild(Ui.Section(rows));
        _ipPage.AddChild(LineBox("bedWait", "Waiting in A&E for a ward bed"));
        _ipPage.AddChild(LineBox("goingHome", "Going home today"));
        _ipPage.AddChild(Stats(("avgStay", "Average stay", "on the wards now"), ("longest", "Longest stay", "so far"), ("theatre", "For theatre", "booked or waiting")));
    }

    private void BuildClinics()
    {
        _clPage.AddChild(TileRow(_clTiles, ("WAITING", Ui.Accent, Colors.White), ("IN CLINIC", Ui.PurpleTile, Colors.White), ("SEEN", Ui.GreenTile, Colors.White)));
        var rows = Ui.VBox(6);
        rows.AddChild(Titles("Clinics", "Seen · running"));
        rows.AddChild(_clinicRows);
        _clPage.AddChild(Ui.Section(rows));
        _clPage.AddChild(LineBox("dna", "Did not attend"));
        _clPage.AddChild(LineBox("toArrive", "Still to arrive"));
        _clPage.AddChild(Stats(("avgWait", "Average wait", "checked in to called"), ("onTime", "Seen on time", "within 10 min"), ("income", "Income", "today")));
    }

    private static Control BarRow(string name, int used, int total, Color fill, string figure)
    {
        var row = Ui.HBox(8);
        row.MouseFilter = MouseFilterEnum.Pass;
        var label = new Label
        {
            Text = name, TooltipText = name, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, ClipText = true,
            CustomMinimumSize = new Vector2(150, 0), MouseFilter = MouseFilterEnum.Pass, SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        label.AddThemeFontSizeOverride("font_size", 13);
        row.AddChild(label);
        var bar = new CapacityBar(fill) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bar.Set(used, total);
        row.AddChild(bar);
        var value = Ui.Rt(figure, 13, align: HorizontalAlignment.Right);
        value.CustomMinimumSize = new Vector2(84, 0);
        row.AddChild(value);
        return row;
    }

    // ---------------------------------------------------------------- refreshing

    private static string Hex(Color c) => Ui.Hex(c);

    public override void Refresh()
    {
        foreach (var (b, button) in _tabs) button.SetPressedNoSignal(b == _board);
        _aePage.Visible = _board == Board.Emergency;
        _ipPage.Visible = _board == Board.Inpatients;
        _clPage.Visible = _board == Board.Clinics;
        switch (_board)
        {
            case Board.Emergency: RefreshAe(); break;
            case Board.Inpatients: RefreshInpatients(); break;
            default: RefreshClinics(); break;
        }
    }

    private static void SetTile((RichTextLabel Count, RichTextLabel Detail) tile, int count, string detail)
    {
        Ui.Set(tile.Count, $"{count}");
        Ui.Set(tile.Detail, detail);
    }

    private void RefreshAe()
    {
        var s = Boards.Ae(_sim);
        Ui.Set(_title, "A&E board");
        Ui.Set(_count, $"In department [b][color={Hex(Ui.Text)}]{s.Total}[/color][/b]");
        _closed.Visible = s.Closed.Count > 0;
        Ui.Set(_closed, s.Closed.Count > 0 ? $"[b]Closed to new patients.[/b] {string.Join(", ", s.Closed)}." : "");

        for (int i = 0; i < 3; i++)
        {
            int waiting = s.Waiting[i];
            string text = waiting == 0 ? "none waiting" : $"{waiting} waiting · {Ui.Duration(s.LongestWaitMinutes[i])}";
            bool urgent = waiting > 0 && (i == 0 || s.LongestWaitMinutes[i] > 120);
            SetTile(_aeTiles[i], s.InDepartment[i], urgent ? $"[b]{text}[/b]" : text);
        }
        _triage.Visible = s.AwaitingTriage > 0;
        Ui.Set(_triage, $"{s.AwaitingTriage} awaiting triage");

        foreach (var (name, usage) in new[] { ("Resus", s.Resus), ("Majors", s.Majors), ("Minors", s.Minors) })
        {
            var (bar, figure) = _cubicles[name];
            bar.Set(usage.Used, usage.Total);
            bool full = usage.Total > 0 && usage.Used >= usage.Total;
            Ui.Set(figure, usage.Total == 0 ? $"[color={Hex(Ui.Muted)}]none[/color]"
                : full ? $"[b][color={Hex(Ui.AmberText)}]{usage.Used}/{usage.Total}[/color][/b]" : $"[b]{usage.Used}/{usage.Total}[/b]");
        }

        var (used, total) = s.WardBeds;
        int free = total - used;
        Ui.Set(_bedsFree, total == 0 ? $"[color={Hex(Ui.Muted)}]No wards yet[/color]"
            : free == 0 ? $"[b][color={Hex(Ui.AmberText)}]0 of {total}[/color][/b]" : $"[b]{free} of {total}[/b]");
        _bedsBar.Visible = total > 0;
        _bedsBar.Set(used, total);
        _bedWait.Visible = s.AwaitingBed > 0;
        Ui.Set(_bedWait, $"{s.AwaitingBed} waiting in A&E for a ward bed");

        string ambHex = s.AmbulancesWaiting >= 3 ? Hex(Ui.RedText) : Hex(Ui.Text);
        Ui.Set(_ambulances, $"[color={ambHex}]Ambulances waiting [b]{s.AmbulancesWaiting}[/b][/color]");

        string fourHex = s.FourHour >= 0.95 ? Hex(Ui.GreenText) : s.FourHour >= 0.76 ? Hex(Ui.AmberText) : Hex(Ui.RedText);
        Ui.Set(_values["four"], s.FourHourAttendances == 0 ? $"[color={Hex(Ui.Muted)}]–[/color]" : $"[b][color={fourHex}]{s.FourHour * 100:0}%[/color][/b]");
        Ui.Set(_values["wait"], $"[b]{s.AverageWaitMinutes:0} min[/b]");
        Ui.Set(_values["accuracy"], s.DiagnosesMade == 0 ? $"[color={Hex(Ui.Muted)}]–[/color]" : $"[b]{s.DiagnosisAccuracy * 100:0}%[/b]");
    }

    private static string Days(double days) => days <= 0 ? "–" : days >= 1 ? $"{days:0.0} d" : $"{days * 24:0} h";

    private void RefreshInpatients()
    {
        var b = Boards.Inpatients(_sim);
        Ui.Set(_title, "Inpatients board");
        Ui.Set(_count, $"Admitted [b][color={Hex(Ui.Text)}]{b.Admitted}[/color][/b]");
        SetTile(_ipTiles[0], b.Bands[0], "NEWS2 7+");
        SetTile(_ipTiles[1], b.Bands[1], "NEWS2 5–6");
        SetTile(_ipTiles[2], b.Bands[2], "NEWS2 0–4");

        string signature = string.Join("|", b.Wards.Select(w => $"{w.Name}{w.Used}/{w.Beds}{Days(w.AverageStayDays)}"));
        if (signature != _wardSignature)
        {
            _wardSignature = signature;
            Ui.Clear(_wardRows);
            if (b.Wards.Count == 0)
                _wardRows.AddChild(Ui.Rt($"[color={Hex(Ui.Muted)}]No wards yet. Build one in Build › Inpatient Wards.[/color]", 13, wrap: true));
            foreach (var w in b.Wards.Take(9))
            {
                bool full = w.Used >= w.Beds;
                _wardRows.AddChild(BarRow(w.Name, w.Used, w.Beds, full ? Ui.RedTile : Ui.Accent, $"[b]{w.Used}/{w.Beds}[/b] · {Days(w.AverageStayDays)}"));
            }
            if (b.Wards.Count > 9) _wardRows.AddChild(Ui.Rt($"[color={Hex(Ui.Muted)}]and {b.Wards.Count - 9} more[/color]", 12));
        }

        Ui.Set(_values["bedWait"], b.AwaitingBed > 0 ? $"[b][color={Hex(Ui.RedText)}]{b.AwaitingBed}[/color][/b]" : "[b]0[/b]");
        Ui.Set(_values["goingHome"], $"[b]{b.GoingHomeToday}[/b]");
        Ui.Set(_values["avgStay"], $"[b]{Days(b.AverageStayDays)}[/b]");
        Ui.Set(_values["longest"], $"[b]{Days(b.LongestStayDays)}[/b]");
        Ui.Set(_values["theatre"], $"[b]{b.ForTheatre}[/b]");
    }

    private void RefreshClinics()
    {
        var b = Boards.Clinics(_sim);
        Ui.Set(_title, "Clinics board");
        Ui.Set(_count, $"Booked today [b][color={Hex(Ui.Text)}]{b.BookedToday}[/color][/b]");
        SetTile(_clTiles[0], b.Waiting, b.Waiting == 0 ? "none waiting" : $"longest {b.LongestWaitMinutes} min");
        SetTile(_clTiles[1], b.InClinic, "with a doctor");
        SetTile(_clTiles[2], b.Seen, "gone home");

        string signature = string.Join("|", b.Clinics.Select(c => $"{c.Name}{c.Seen}/{c.Booked}{c.Running}{c.MinutesLate / 5}")) + b.Open;
        if (signature != _clinicSignature)
        {
            _clinicSignature = signature;
            Ui.Clear(_clinicRows);
            if (b.Clinics.Count == 0)
                _clinicRows.AddChild(Ui.Rt($"[color={Hex(Ui.Muted)}]{(b.Open ? "No clinics booked today." : "No clinics yet. Outpatients opens later in the game.")}[/color]", 13, wrap: true));
            foreach (var c in b.Clinics.Take(9))
            {
                bool late = c.MinutesLate >= 15;
                string figure = !c.Running ? $"[color={Hex(Ui.RedText)}]not running[/color]"
                    : $"[b]{c.Seen}/{c.Booked}[/b] · {(late ? $"[color={Hex(Ui.AmberText)}]{c.MinutesLate} m late[/color]" : "on time")}";
                var colour = !c.Running ? Ui.EmptySlot : late ? Ui.AmberTile : Ui.GreenTile;
                _clinicRows.AddChild(BarRow(c.Name, c.Seen, Math.Max(1, c.Booked), colour, figure));
            }
        }

        Ui.Set(_values["dna"], $"[b]{b.DidNotAttend}[/b]");
        Ui.Set(_values["toArrive"], $"[b]{b.StillToArrive}[/b]");
        Ui.Set(_values["avgWait"], $"[b]{b.AverageWaitMinutes:0} min[/b]");
        string onTimeHex = b.SeenOnTimeShare >= 0.85 ? Hex(Ui.GreenText) : b.SeenOnTimeShare >= 0.6 ? Hex(Ui.AmberText) : Hex(Ui.RedText);
        Ui.Set(_values["onTime"], $"[b][color={onTimeHex}]{b.SeenOnTimeShare * 100:0}%[/color][/b]");
        Ui.Set(_values["income"], $"[b]{Ui.Money(b.IncomeToday)}[/b]");
    }
}
