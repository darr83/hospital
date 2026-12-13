using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Game.World;
using BlueprintHospital.Sim.Construction;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// The in-game interface: top bar (clock, speed, money), left toolbar, alerts, and the docks that hold
/// the build menus, information panels and management windows. The left toolbar and build bar are in HudToolbar.cs.
/// </summary>
public partial class Hud : CanvasLayer
{
    private static readonly string[] SpeedLabels = { "Pause", "1×", "2×", "4×", "8×" };
    private static readonly string[] SpeedTips =
    {
        "Pause (Space)", "Normal speed: 1 second = 1 game minute (key 1)", "Fast: 2× (key 2)", "Faster: 4× (key 3)", "Fastest: 8× (key 4)"
    };

    private readonly Simulation _sim;
    private Control _root = null!;
    private Label _hint = null!;
    private Control _rightDock = null!, _leftDock = null!;
    private CenterContainer _centre = null!;
    private GameWindow? _right, _window, _left;
    private PanelContainer? _dialog;
    private double _refreshIn;
    private int _speedBeforePause = 1;

    public bool DialogOpen => _dialog != null && IsInstanceValid(_dialog);

    public Hud(Simulation sim) => _sim = sim;

    public override void _Ready()
    {
        Layer = 5;
        _root = new Control { Theme = Ui.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        _hint = Ui.Label("", 15, Ui.Text);
        _hint.HorizontalAlignment = HorizontalAlignment.Center;
        _hint.AddThemeStyleboxOverride("normal", Ui.PanelBox(8, Ui.Accent));
        _hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop, Control.LayoutPresetMode.Minsize);
        _hint.OffsetTop = TopBarHeight + 10;
        _hint.GrowHorizontal = Control.GrowDirection.Both;
        _hint.Visible = false;
        _hint.MouseFilter = Control.MouseFilterEnum.Ignore;

        _leftDock = Dock(Control.LayoutPreset.LeftWide, RailRight, 460);
        _rightDock = Dock(Control.LayoutPreset.RightWide, -432, 420);

        _centre = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _centre.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _centre.OffsetLeft = RailRight;
        _centre.OffsetTop = TopBarHeight;
        _root.AddChild(_centre);

        BuildToolbar();
        BuildTopBar();
        _root.AddChild(_hint);

        _sim.Events.Subscribe<AlertEvent>(e => Alert(e.Message, e.Level));
        _sim.Events.Subscribe<DepartmentUnlockedEvent>(_ => OnDepartmentUnlocked());
        RefreshTopBar();
    }

    private Control Dock(Control.LayoutPreset preset, float left, float width)
    {
        var dock = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        dock.SetAnchorsPreset(preset);
        dock.OffsetLeft = left;
        dock.OffsetRight = left + width;
        dock.OffsetTop = TopBarHeight + Gap;
        dock.GrowHorizontal = Control.GrowDirection.End;
        dock.OffsetBottom = -Gap;
        _root.AddChild(dock);
        return dock;
    }

    // ---------------------------------------------------------------- docks and windows

    public void OpenRight(GameWindow window)
    {
        CloseRight();
        _right = window;
        window.Closed += () =>
        {
            if (GameRoot.I.Agents is { } agents)
            {
                agents.SelectedPatientId = 0;
                agents.SelectedStaffId = 0;
            }
            GameRoot.I.Tools?.ClearSelection();
        };
        _rightDock.AddChild(window);
    }

    public void CloseRight()
    {
        if (_right != null && IsInstanceValid(_right)) _right.Close();
        _right = null;
    }

    private void ToggleWindow<T>(Func<GameWindow> create) where T : GameWindow
    {
        bool wasOpen = _window is T && IsInstanceValid(_window);
        CloseWindow();
        if (!wasOpen) OpenWindow(create());
    }

    public void OpenWindow(GameWindow window)
    {
        CloseWindow();
        CloseLeftPanel();
        _window = window;
        _centre.AddChild(window);
    }

    public void CloseWindow()
    {
        if (_window != null && IsInstanceValid(_window)) _window.Close();
        _window = null;
    }

    public void ShowRoom(int roomId) => OpenRight(new RoomPanel(_sim, roomId));

    public void ShowFurniture(int furnitureId) => OpenRight(new FurnitureInfoPanel(_sim, furnitureId));

    /// <summary>Opens the patient card on the right (or switches it to this patient).</summary>
    public void ShowPatient(int patientId)
    {
        if (_right is PatientCard card && IsInstanceValid(card))
        {
            card.Select(patientId);
        }
        else OpenRight(new PatientCard(_sim, patientId));
        if (GameRoot.I.Agents is { } agents) agents.SelectedPatientId = patientId;
    }

    public void ShowStaffMember(int staffId)
    {
        if (GameRoot.I.Agents is { } agents) agents.SelectedStaffId = staffId;
        var window = new StaffWindow(_sim);
        OpenWindow(window);
        window.Select(staffId);
    }

    /// <summary>The hospital overview boards (A&amp;E, Inpatients, Clinics) on the left, beside the rail.</summary>
    public BoardPanel ShowBoards(BoardPanel.Board board = BoardPanel.Board.Emergency)
    {
        if (_left is BoardPanel open && IsInstanceValid(open))
        {
            open.ShowBoard(board);
            return open;
        }
        var panel = new BoardPanel(_sim, board);
        OpenLeft(panel);
        return panel;
    }

    /// <summary>The Patients or Staff list on the left, beside the rail.</summary>
    public PeoplePanel ShowPeople(bool staff)
    {
        if (_left is PeoplePanel open && IsInstanceValid(open))
        {
            open.ShowTab(staff);
            return open;
        }
        var panel = new PeoplePanel(_sim, staff);
        OpenLeft(panel);
        return panel;
    }

    public void OpenLeft(GameWindow window)
    {
        CloseLeftPanel();
        CloseWindow();
        _left = window;
        window.Closed += () => { if (_left == window) _left = null; RefreshToolbar(); };
        _leftDock.AddChild(window);
        RefreshToolbar();
    }

    public void CloseLeftPanel()
    {
        if (_left != null && IsInstanceValid(_left)) _left.Close();
        _left = null;
    }

    public void ShowStaffWindow() => OpenWindow(new StaffWindow(_sim));

    public void ShowOutpatients(string tab = "overview")
    {
        var w = new OutpatientsWindow(_sim);
        OpenWindow(w);
        w.ShowTab(tab);
    }

    public void ShowFinance(string tab = "accounts")
    {
        var w = new FinanceWindow(_sim);
        OpenWindow(w);
        w.ShowTab(tab);
    }

    public HrWindow ShowHr(string tab = "workforce")
    {
        var w = new HrWindow(_sim);
        OpenWindow(w);
        w.ShowTab(tab);
        return w;
    }

    public PerformanceWindow ShowPerformance(string tab = "month")
    {
        var w = new PerformanceWindow(_sim);
        OpenWindow(w);
        w.ShowTab(tab);
        return w;
    }

    // ---------------------------------------------------------------- dialogs

    /// <summary>A small modal question. The world tools ignore clicks while it is open.</summary>
    public VBoxContainer OpenDialog(string title, string text)
    {
        CloseDialog();
        _dialog = new PanelContainer { CustomMinimumSize = new Vector2(440, 0), MouseFilter = Control.MouseFilterEnum.Stop };
        _dialog.AddThemeStyleboxOverride("panel", Ui.PanelBox(14, Ui.Accent, 2));
        _centre.AddChild(_dialog);
        var box = Ui.VBox(10);
        _dialog.AddChild(box);
        box.AddChild(Ui.Label(title, 18));
        if (text != "") box.AddChild(Ui.Label(text, 14, Ui.Muted, wrap: true));
        return box;
    }

    public void CloseDialog()
    {
        if (_dialog != null && IsInstanceValid(_dialog)) _dialog.QueueFree();
        _dialog = null;
    }

    public void Confirm(string title, string text, string yesText, Action onYes, Action? onNo = null)
    {
        var box = OpenDialog(title, text);
        var row = Ui.HBox(8);
        row.Alignment = BoxContainer.AlignmentMode.End;
        row.AddChild(Ui.Button("Cancel", () => { CloseDialog(); onNo?.Invoke(); }));
        row.AddChild(Ui.Button(yesText, () => { CloseDialog(); onYes(); }));
        box.AddChild(row);
    }

    /// <summary>The confirm step of building a room: choose quality and whether to furnish it automatically.</summary>
    public void ConfirmBuild(string defId, TileRect rect, Action onClosed)
    {
        var def = _sim.Db.Rooms[defId];
        var box = OpenDialog($"Build {def.Name}", $"{rect.W} × {rect.H} m ({rect.Area} m²). {def.Description}");
        string quality = "standard";
        bool furnish = def.FurnishTemplate.Count > 0;
        var summary = Ui.Rich();
        var confirm = Ui.Button("Build", () => { });

        void Update()
        {
            var check = _sim.Validation.ValidateNew(defId, rect, quality);
            double furnishCost = furnish ? _sim.Furnishing.EstimateCost(def, rect.Area, quality) : 0;
            int minutes = ConstructionCostCalculator.ConstructionMinutes(_sim.Db.Settings, rect.Area);
            string text = $"Construction: [b]{Ui.Money(check.Cost - check.FoundationCost)}[/b]\n";
            if (check.FoundationCost > 0) text += $"Foundation for {(int)(check.FoundationCost / _sim.Db.Settings.FoundationCostPerTile)} m² of bare ground: [b]{Ui.Money(check.FoundationCost)}[/b]\n";
            if (def.FurnishTemplate.Count > 0)
                text += furnish ? $"Furniture and equipment (estimate): [b]{Ui.Money(furnishCost)}[/b]\n" : "Furniture: you will place it yourself\n";
            text += $"Total: [b]{Ui.Money(check.Cost + furnishCost)}[/b]   " + (minutes > 0 ? $"Build time: about {minutes} min" : "Built straight away") + "\n";
            bool afford = _sim.Finance.CanAfford(check.Cost + furnishCost);
            foreach (string reason in check.Reasons) text += $"[color={Ui.Hex(Ui.Bad)}]{reason}[/color]\n";
            if (check.Ok && !afford) text += $"[color={Ui.Hex(Ui.Bad)}]Not enough money for the furniture as well[/color]\n";
            summary.Text = text.TrimEnd();
            confirm.Disabled = !check.Ok || !afford;
        }

        if (def.HasWalls && !def.IsCorridor || def.FurnishTemplate.Count > 0)
        {
            var qualityRow = Ui.HBox(6);
            qualityRow.AddChild(Ui.Label("Quality:"));
            var group = new ButtonGroup();
            foreach (var q in _sim.Db.QualityOrdered)
            {
                string id = q.Id;
                var b = Ui.Button(q.Name, () => { quality = id; Update(); },
                    $"Cost ×{q.CostMultiplier:0.##}, maintenance ×{q.MaintenanceMultiplier:0.##}, reliability ×{q.Reliability:0.##}");
                b.ToggleMode = true;
                b.ButtonGroup = group;
                b.SetPressedNoSignal(id == quality);
                qualityRow.AddChild(b);
            }
            box.AddChild(qualityRow);
        }
        if (def.FurnishTemplate.Count > 0)
        {
            var auto = new CheckBox { Text = "Furnish automatically (recommended)", ButtonPressed = true, FocusMode = Control.FocusModeEnum.None };
            auto.Toggled += on => { furnish = on; Update(); };
            box.AddChild(auto);
        }
        box.AddChild(summary);

        var row = Ui.HBox(8);
        row.Alignment = BoxContainer.AlignmentMode.End;
        row.AddChild(Ui.Button("Cancel", () => { CloseDialog(); onClosed(); }));
        confirm.Pressed += () =>
        {
            CloseDialog();
            var result = _sim.Construction.BuildRoom(defId, rect, quality, furnish);
            Alert(result.Message, result.Ok ? AlertLevel.Info : AlertLevel.Problem);
            if (result.Ok && result.Room != null && furnish)
            {
                var report = _sim.Operational.Evaluate(result.Room);
                var missing = report.Items.Where(i => !i.Ok && !i.Text.StartsWith("Under construction") && !i.Text.Contains("assigned") && !i.Text.Contains("floor team")).ToList();
                if (missing.Count > 0)
                    Alert($"{def.Name}: some required items did not fit ({string.Join(", ", missing.Select(m => m.Text))}). Make the room larger or place them by hand.", AlertLevel.Warning);
            }
            onClosed();
        };
        row.AddChild(confirm);
        box.AddChild(row);
        Update();
    }

    // ---------------------------------------------------------------- keyboard

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (GameRoot.I.Menu.BlocksGame) return;
        switch (key.Keycode)
        {
            case Key.Space:
                SetSpeed(_sim.Paused ? _speedBeforePause : 0);
                break;
            case Key.Key1: SetSpeed(1); break;
            case Key.Key2: SetSpeed(2); break;
            case Key.Key3: SetSpeed(3); break;
            case Key.Key4: SetSpeed(4); break;
            case Key.B: SetMode(true); SelectBuildTool("dept:ae"); break;
            case Key.F: SetMode(true); SelectBuildTool("furniture"); break;
            case Key.Tab: SetMode(!BuildMode); break;
            case Key.G:
                if (GameRoot.I.Map is { } map)
                {
                    map.ShowGrid = !map.ShowGrid;
                    map.QueueRedraw();
                }
                break;
            case Key.F5: GameRoot.I.SaveGame(SaveFiles.QuicksaveName); break;
            case Key.F9:
                if (SaveFiles.Exists(SaveFiles.QuicksaveName))
                {
                    var r = GameRoot.I.LoadGame(SaveFiles.PathFor(SaveFiles.QuicksaveName));
                    if (!r.Ok) Alert(r.Message, AlertLevel.Problem);
                }
                else Alert("No quicksave yet. Press F5 to make one.", AlertLevel.Info);
                break;
            case Key.Escape:
                if (DialogOpen) CloseDialog();
                else if (GameRoot.I.Tools is { Active: true } tools) { tools.Cancel(); CloseLeft(); }
                else if (_window != null && IsInstanceValid(_window)) CloseWindow();
                else if (_right != null && IsInstanceValid(_right)) CloseRight();
                else if (_left != null && IsInstanceValid(_left)) CloseLeftPanel();
                else if (_buildTool != "") CloseLeft();
                else GameRoot.I.Menu.ShowPause();
                break;
            default: return;
        }
        GetViewport().SetInputAsHandled();
    }
}
