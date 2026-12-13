using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Management;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// The slim white top bar, as in Blueprint Hospital 3D: the hospital and the day, the clock with the speed
/// buttons, the Play/Build switch, the pressure level, reputation, a ticker of the latest event (hover for the
/// last few, click for the Journal) and the bank balance.
/// </summary>
public partial class Hud
{
    /// <summary>Height of the top bar; floating panels start below it.</summary>
    public const int TopBarHeight = 58;

    private Label _clock = null!, _date = null!, _money = null!, _pressure = null!, _reputation = null!, _tickerTime = null!, _tickerText = null!;
    private PanelContainer _pressurePill = null!, _ticker = null!, _tickerList = null!;
    private ColorRect _tickerStripe = null!;
    private VBoxContainer _tickerRows = null!;
    private readonly List<Button> _speedButtons = new();
    private Button _playButton = null!, _buildButton = null!;
    private double _tickerClose, _tickerFlash;
    private string _tickerSignature = "";

    /// <summary>Everything that has been announced this session, newest last (shown in the Journal).</summary>
    public readonly List<(long Time, string Text, AlertLevel Level)> Journal = new();

    /// <summary>A white pill with a thin border, the building block of the top bar.</summary>
    private static StyleBoxFlat PillBox(Color? bg = null, Color? border = null)
    {
        var box = Ui.Inset(bg ?? Colors.White, border ?? Ui.Border, 10, 12, 6);
        return box;
    }

    private static PanelContainer Pill(Control content, Color? bg = null, Color? border = null)
    {
        var pill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Pass, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        pill.AddThemeStyleboxOverride("panel", PillBox(bg, border));
        pill.CustomMinimumSize = new Vector2(0, 40);
        pill.AddChild(content);
        return pill;
    }

    private static Button Segment(string text, string tip, Action action)
    {
        var b = Ui.Button(text, action, tip);
        b.ToggleMode = true;
        b.CustomMinimumSize = new Vector2(38, 30);
        b.AddThemeFontSizeOverride("font_size", 13);
        var clear = Ui.Inset(new Color(1, 1, 1, 0), null, 8, 8, 3);
        var hover = Ui.Inset(Ui.Ground, null, 8, 8, 3);
        var on = Ui.Inset(Ui.Accent, null, 8, 8, 3);
        b.AddThemeStyleboxOverride("normal", clear);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", on);
        b.AddThemeStyleboxOverride("hover_pressed", on);
        foreach (var c in new[] { "font_color", "font_hover_color", "font_focus_color" }) b.AddThemeColorOverride(c, Ui.Text);
        b.AddThemeColorOverride("font_pressed_color", Colors.White);
        b.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
        b.AddThemeColorOverride("icon_normal_color", Ui.Text);
        b.AddThemeColorOverride("icon_hover_color", Ui.Text);
        b.AddThemeColorOverride("icon_pressed_color", Colors.White);
        b.AddThemeColorOverride("icon_hover_pressed_color", Colors.White);
        return b;
    }

    private void BuildTopBar()
    {
        var bar = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        var barBox = new StyleBoxFlat { BgColor = Colors.White, BorderColor = Ui.Border, BorderWidthBottom = 1 };
        barBox.ContentMarginLeft = barBox.ContentMarginRight = 12;
        barBox.ContentMarginTop = barBox.ContentMarginBottom = 8;
        bar.AddThemeStyleboxOverride("panel", barBox);
        bar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide, Control.LayoutPresetMode.Minsize);
        bar.CustomMinimumSize = new Vector2(0, TopBarHeight);
        _root.AddChild(bar);
        var row = Ui.HBox(10);
        bar.AddChild(row);

        // The hospital: a blue tile with a cross, its name and the day.
        var logo = Icons.Smooth(new TextureRect
        {
            Texture = Icons.Tile("plus", 36, Colors.White, Ui.Accent, circle: false, iconScale: 0.62f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, CustomMinimumSize = new Vector2(36, 36),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        });
        row.AddChild(logo);
        var who = Ui.VBox(-2);
        who.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        who.AddChild(Ui.Strong(_sim.State.HospitalName, 16));
        _date = Ui.Label("", 12, Ui.Muted);
        who.AddChild(_date);
        who.CustomMinimumSize = new Vector2(176, 0);
        row.AddChild(who);

        // Clock and speed.
        var clockRow = Ui.HBox(8);
        _clock = Ui.Strong("", 18);
        _clock.CustomMinimumSize = new Vector2(54, 0);
        _clock.VerticalAlignment = VerticalAlignment.Center;
        clockRow.AddChild(_clock);
        var speeds = Ui.HBox(2);
        var speedTrack = new PanelContainer();
        speedTrack.AddThemeStyleboxOverride("panel", Ui.Inset(Colors.White, Ui.Border, 9, 2, 2));
        speedTrack.AddChild(speeds);
        for (int i = 0; i < SpeedLabels.Length; i++)
        {
            int index = i;
            var b = Icons.Smooth(Segment(i == 0 ? "" : SpeedLabels[i].Replace("×", "x"), SpeedTips[i], () => SetSpeed(index)));
            if (i == 0)
            {
                b.Icon = Icons.Get("pause", 14, Colors.White);
                b.IconAlignment = HorizontalAlignment.Center;
                b.AddThemeConstantOverride("icon_max_width", 14);
            }
            _speedButtons.Add(b);
            speeds.AddChild(b);
        }
        clockRow.AddChild(speedTrack);
        row.AddChild(Pill(clockRow, border: Ui.Border));

        // Play / Build.
        var modes = Ui.HBox(2);
        _playButton = Segment("Play", "Play mode: run the hospital (Tab)", () => SetMode(false));
        _buildButton = Segment("Build", "Build mode: rooms, furniture, doors and demolition (Tab)", () => SetMode(true));
        foreach (var b in new[] { _playButton, _buildButton })
        {
            b.CustomMinimumSize = new Vector2(62, 30);
            b.AddThemeFontSizeOverride("font_size", 14);
            modes.AddChild(b);
        }
        var modePill = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        modePill.AddThemeStyleboxOverride("panel", Ui.Inset(Colors.White, Ui.Border, 10, 3, 3));
        modePill.AddChild(modes);
        row.AddChild(modePill);

        // Pressure and reputation.
        _pressure = Ui.Strong("", 14);
        _pressurePill = Pill(_pressure);
        _pressurePill.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        _pressurePill.GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) ShowBoards();
        };
        row.AddChild(_pressurePill);
        var rep = Ui.HBox(6);
        rep.AddChild(Icons.Smooth(new TextureRect
        {
            Texture = Icons.Get("star", 16, new Color("#f2a900")), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            CustomMinimumSize = new Vector2(16, 16), StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        }));
        _reputation = Ui.Strong("", 14);
        rep.AddChild(_reputation);
        var repPill = Pill(rep);
        repPill.TooltipText = "Reputation (0 to 100). Stats has the breakdown.";
        row.AddChild(repPill);

        // The ticker: the latest event; hover for the last few, click for the Journal.
        var tick = Ui.HBox(8);
        tick.MouseFilter = Control.MouseFilterEnum.Ignore;
        _tickerStripe = new ColorRect { CustomMinimumSize = new Vector2(4, 0), Color = Ui.Border, MouseFilter = Control.MouseFilterEnum.Ignore };
        tick.AddChild(_tickerStripe);
        _tickerTime = Ui.Label("", 13, Ui.Muted);
        tick.AddChild(_tickerTime);
        _tickerText = Ui.Label("All quiet.", 14);
        _tickerText.AddThemeFontOverride("font", Ui.Medium);
        _tickerText.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _tickerText.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _tickerText.ClipText = true;
        tick.AddChild(_tickerText);
        tick.AddChild(Ui.Label("▾", 12, Ui.Muted));
        _ticker = Pill(tick, Ui.Ground);
        _ticker.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _ticker.MouseFilter = Control.MouseFilterEnum.Stop;
        _ticker.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        _ticker.TooltipText = "";
        _ticker.GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) ToggleWindow<JournalWindow>(() => new JournalWindow(_sim));
        };
        row.AddChild(_ticker);

        _money = Ui.Strong("", 17);
        var moneyPill = Pill(_money);
        moneyPill.TooltipText = "Bank balance";
        row.AddChild(moneyPill);

        var menu = Icons.Smooth(Ui.Button("", () => GameRoot.I.Menu.ShowPause(), "Menu: save, load, settings and quit (Esc)"));
        menu.Icon = Icons.Get("menu", 20, Ui.Text);
        menu.IconAlignment = HorizontalAlignment.Center;
        menu.CustomMinimumSize = new Vector2(40, 40);
        menu.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        menu.AddThemeConstantOverride("icon_max_width", 20);
        menu.AddThemeStyleboxOverride("normal", PillBox());
        menu.AddThemeStyleboxOverride("hover", PillBox(Ui.Ground));
        menu.AddThemeStyleboxOverride("pressed", PillBox(Ui.Ground));
        row.AddChild(menu);

        // The drop-down under the ticker.
        _tickerList = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        _tickerList.AddThemeStyleboxOverride("panel", Ui.Card(12, 12));
        var column = Ui.VBox(6);
        column.AddChild(Ui.Label("Latest events · click for the Journal", 12, Ui.Muted));
        _tickerRows = Ui.VBox(4);
        column.AddChild(_tickerRows);
        _tickerList.AddChild(column);
        _root.AddChild(_tickerList);
    }

    private void SetSpeed(int index)
    {
        if (index != 0) _speedBeforePause = index;
        _sim.SpeedIndex = index;
        RefreshTopBar();
    }

    public override void _Process(double delta)
    {
        _clock.Text = $"{_sim.Clock.Hour:00}:{_sim.Clock.Minute:00}";
        UpdateTicker(delta);
        _refreshIn -= delta;
        if (_refreshIn > 0) return;
        _refreshIn = 0.4;
        RefreshTopBar();
        if (_left != null && IsInstanceValid(_left)) _left.Refresh();
        if (_right != null && IsInstanceValid(_right)) _right.Refresh();
        if (_window != null && IsInstanceValid(_window)) _window.Refresh();
    }

    private static readonly string[] FullDays = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };

    private void RefreshTopBar()
    {
        for (int i = 0; i < _speedButtons.Count; i++)
        {
            _speedButtons[i].SetPressedNoSignal(i == _sim.SpeedIndex);
            if (i == 0) _speedButtons[i].Icon = Icons.Get("pause", 14, _sim.SpeedIndex == 0 ? Colors.White : Ui.Text);
        }
        _playButton.SetPressedNoSignal(!BuildMode);
        _buildButton.SetPressedNoSignal(BuildMode);
        _date.Text = $"{FullDays[(_sim.Clock.Day - 1) % 7]} · Day {_sim.Clock.Day}";

        double balance = _sim.Finance.Balance;
        var today = _sim.State.Finance.Today;
        double net = today.TotalIncome - today.TotalExpenses;
        _money.Text = Ui.Money(balance);
        _money.AddThemeColorOverride("font_color", balance < 0 ? Ui.RedText : Ui.GreenText);
        _money.GetParent<Control>().GetParent<Control>().TooltipText = $"Bank balance. Today so far: {(net >= 0 ? "+" : "")}{Ui.Money(net)}";
        _reputation.Text = $"{_sim.State.Reputation:F0}";

        bool open = _sim.Departments.IsOperational("ae");
        var (level, reason) = open ? Boards.Pressure(_sim) : (0, "A&E is not open yet");
        _pressure.Text = open ? $"Pressure {level}" : "A&E not open";
        var (fg, bg, line) = level switch
        {
            1 => (Ui.GreenText, new Color("#e8f5ec"), new Color("#bfe3c6")),
            2 => (Ui.AmberText, new Color("#fff6e6"), new Color("#f0c878")),
            3 => (new Color("#b5530c"), new Color("#ffeedd"), new Color("#f5c08f")),
            4 => (Ui.RedText, new Color("#fcecec"), new Color("#f5c2c2")),
            _ => (Ui.Muted, Ui.Ground, Ui.Border)
        };
        _pressure.AddThemeColorOverride("font_color", fg);
        _pressurePill.AddThemeStyleboxOverride("panel", PillBox(bg, line));
        _pressurePill.TooltipText = open
            ? $"Hospital pressure {level} of 4: {reason}. Click for the A&E board."
            : "A&E is not open yet: finish its rooms and hire its staff. Click for the A&E board.";
        RefreshToolbar();
    }

    // ---------------------------------------------------------------- alerts, ticker and hints

    private static Color LevelColor(AlertLevel level) => level switch
    {
        AlertLevel.Problem => Ui.RedTile, AlertLevel.Warning => Ui.AmberTile, _ => Ui.Accent
    };

    /// <summary>Announces something on the ticker and records it in the Journal.</summary>
    public void Alert(string message, AlertLevel level)
    {
        Journal.Add((_sim.State.TimeSeconds, message, level));
        if (Journal.Count > 300) Journal.RemoveAt(0);
        _tickerFlash = level == AlertLevel.Info ? 1.2 : 3;
    }

    private void UpdateTicker(double delta)
    {
        var latest = Journal.Count > 0 ? Journal[^1] : default;
        string signature = $"{Journal.Count}:{latest.Text}";
        if (signature != _tickerSignature)
        {
            _tickerSignature = signature;
            _tickerTime.Text = Journal.Count == 0 ? "" : SimulationClock.TimeOfDay(latest.Time);
            _tickerText.Text = Journal.Count == 0 ? "All quiet." : latest.Text;
            _tickerStripe.Color = Journal.Count == 0 ? Ui.Border : LevelColor(latest.Level);
            _tickerText.AddThemeColorOverride("font_color", Journal.Count == 0 ? Ui.Muted : latest.Level == AlertLevel.Problem ? Ui.RedText : Ui.Text);
            Ui.Clear(_tickerRows);
            foreach (var (time, text, level) in Enumerable.Reverse(Journal).Take(8))
            {
                var r = Ui.HBox(8);
                r.AddChild(new ColorRect { CustomMinimumSize = new Vector2(4, 0), Color = LevelColor(level), MouseFilter = Control.MouseFilterEnum.Ignore });
                r.AddChild(Ui.Label(SimulationClock.TimeOfDay(time), 12, Ui.Muted));
                var t = Ui.Label(text, 13, Ui.Text, wrap: true);
                t.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                r.AddChild(t);
                _tickerRows.AddChild(r);
            }
        }

        // A brief tint when something new is announced.
        if (_tickerFlash > 0)
        {
            _tickerFlash -= delta;
            float k = (float)Math.Clamp(_tickerFlash, 0, 1);
            var tint = latest.Level == AlertLevel.Info ? Ui.BlueTint : latest.Level == AlertLevel.Warning ? new Color("#fff3cc") : new Color("#fbd0d0");
            _ticker.AddThemeStyleboxOverride("panel", PillBox(Ui.Ground.Lerp(tint, k)));
        }

        // Hover opens the list of the latest events, with a short grace period to cross the gap.
        var mouse = _root.GetViewport().GetMousePosition();
        bool over = Journal.Count > 0 && (_ticker.GetGlobalRect().Grow(2).HasPoint(mouse) || _tickerList.Visible && _tickerList.GetGlobalRect().Grow(8).HasPoint(mouse));
        _tickerClose = over ? 0.25 : _tickerClose - delta;
        bool show = _tickerClose > 0 && !DialogOpen;
        if (show)
        {
            var rect = _ticker.GetGlobalRect();
            _tickerList.Size = new Vector2(Math.Max(rect.Size.X, 420), 0);
            _tickerList.GlobalPosition = new Vector2(rect.Position.X, rect.End.Y + 6);
        }
        _tickerList.Visible = show;
    }

    public void SetHint(string text)
    {
        _hint.Text = text;
        _hint.Visible = text != "";
    }
}
