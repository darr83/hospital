using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Construction;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// The floating bar along the bottom. In Build mode it holds the construction tools, with a floating
/// catalogue tray above it; in Play mode it holds the management screens.
/// </summary>
public partial class Hud
{
    private PanelContainer _bar = null!;
    private HBoxContainer _barContent = null!;
    private Button _buildModeButton = null!, _playModeButton = null!;
    private PanelContainer? _tray;
    private readonly Dictionary<string, Button> _buildToolButtons = new();
    private string _buildTool = "";
    private string _furnitureQuality = "standard";
    private string _furnitureCategory = "";

    public bool BuildMode { get; private set; }
    public string BuildTool => _buildTool;

    private void BuildBottomBar()
    {
        _bar = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        var style = Ui.PanelBox(8);
        style.SetCornerRadiusAll(Math.Max(Ui.P.Radius, 10));
        _bar.AddThemeStyleboxOverride("panel", style);
        _bar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom, Control.LayoutPresetMode.Minsize);
        _bar.GrowHorizontal = Control.GrowDirection.Both;
        _bar.GrowVertical = Control.GrowDirection.Begin;
        _bar.OffsetBottom = -12;
        _bar.OffsetTop = -12;
        _root.AddChild(_bar);

        var row = Ui.HBox(10);
        _bar.AddChild(row);
        var modes = Ui.HBox(0);
        _buildModeButton = ModeButton("Build", () => SetMode(true), "Build mode: rooms, furniture, doors and demolition (Tab)");
        _playModeButton = ModeButton("Play", () => SetMode(false), "Play mode: staff, patients, departments and finance (Tab)");
        modes.AddChild(_buildModeButton);
        modes.AddChild(_playModeButton);
        row.AddChild(modes);
        var divider = new VSeparator();
        divider.AddThemeStyleboxOverride("separator", new StyleBoxLine { Color = Ui.Border, Thickness = 1, Vertical = true });
        row.AddChild(divider);
        _barContent = Ui.HBox(8);
        row.AddChild(_barContent);

        SetMode(_sim.State.Rooms.Count == 0);
    }

    private static Button ModeButton(string text, Action action, string tip)
    {
        var b = Ui.Button(text, action, tip);
        b.ToggleMode = true;
        b.CustomMinimumSize = new Vector2(84, 42);
        b.AddThemeFontSizeOverride("font_size", 16);
        return b;
    }

    private Button BarButton(string text, Action action, string tip)
    {
        var b = Ui.Button(text, action, tip);
        b.CustomMinimumSize = new Vector2(118, 42);
        _barContent.AddChild(b);
        return b;
    }

    public void SetMode(bool build)
    {
        BuildMode = build;
        _buildModeButton.SetPressedNoSignal(build);
        _playModeButton.SetPressedNoSignal(!build);
        CloseLeft();
        Ui.Clear(_barContent);
        _buildToolButtons.Clear();
        if (build)
        {
            CloseWindow();
            AddBuildTool("foundations", "Foundations\n& corridors", "Lay foundations and build corridors (B)");
            var unlocked = _sim.Db.Departments.Values.Where(d => _sim.Departments.IsUnlocked(d.Id)).OrderBy(d => d.Stage).ToList();
            // Many departments: two rows of slim department buttons, so the bar still fits a 1600 px screen.
            bool compact = unlocked.Count > 7;
            GridContainer? grid = null;
            if (compact)
            {
                grid = new GridContainer { Columns = (unlocked.Count + 1) / 2 };
                grid.AddThemeConstantOverride("h_separation", 4);
                grid.AddThemeConstantOverride("v_separation", 2);
                _barContent.AddChild(grid);
            }
            foreach (var dept in unlocked)
            {
                if (!compact)
                {
                    AddBuildTool("dept:" + dept.Id, dept.Name.Replace(" and ", "\n& "), $"{dept.Name} rooms");
                    continue;
                }
                string label = dept.Id switch
                {
                    "shared" => "Shared Facilities",
                    "surgery" => "Surgery & ICU",
                    _ => dept.Name.Replace(" and ", " & ")
                };
                var b = AddBuildTool("dept:" + dept.Id, label, $"{dept.Name} rooms", grid);
                b.CustomMinimumSize = new Vector2(112, 20);
                b.AddThemeFontSizeOverride("font_size", 11);
            }
            int locked = _sim.Db.Departments.Values.Count(d => !_sim.Departments.IsUnlocked(d.Id));
            if (locked > 0) AddBuildTool("locked", $"Locked ({locked})", "Departments that unlock as the hospital grows");
            if (compact)
                foreach (var key in new[] { "foundations", "locked" })
                    if (_buildToolButtons.TryGetValue(key, out var tb))
                    {
                        tb.CustomMinimumSize = new Vector2(96, 42);
                        tb.AddThemeFontSizeOverride("font_size", 12);
                    }
            var divider = new VSeparator();
            divider.AddThemeStyleboxOverride("separator", new StyleBoxLine { Color = Ui.Border, Thickness = 1, Vertical = true });
            _barContent.AddChild(divider);
            AddBuildTool("furniture", "Furniture", "Furniture and equipment catalogue (F)");
            AddBuildTool("doors", "Doors", "Add or remove doors on walls");
            AddBuildTool("demolish", "Demolish", "Demolish a room or corridor");
            if (compact)
                foreach (var key in new[] { "furniture", "doors", "demolish" })
                    _buildToolButtons[key].CustomMinimumSize = new Vector2(92, 42);
        }
        else
        {
            BarButton("Staff", () => ToggleWindow<StaffWindow>(() => new StaffWindow(_sim)), "Hire and assign staff");
            BarButton("HR", () => ToggleWindow<HrWindow>(() => new HrWindow(_sim)), "Retention, recruitment campaigns, turnover and agency cover");
            BarButton("Patients", () => ToggleWindow<PatientsWindow>(() => new PatientsWindow(_sim)), "Patients on site, their symptoms, tests and diagnosis");
            BarButton("Departments", () => ToggleWindow<DepartmentsWindow>(() => new DepartmentsWindow(_sim)), "Department checklists and clinical policy");
            BarButton("Finance", () => ToggleWindow<FinanceWindow>(() => new FinanceWindow(_sim)), "Income, costs, the NHS contract, budgets and loans");
            BarButton("Performance", () => ToggleWindow<PerformanceWindow>(() => new PerformanceWindow(_sim)), "NHS standards, reputation and monthly board reports");
            if (_sim.Departments.IsUnlocked("outpatients"))
                BarButton("Outpatients", () => ToggleWindow<OutpatientsWindow>(() => new OutpatientsWindow(_sim)), "Clinic calendars, referrals and waiting lists");
        }
    }

    private Button AddBuildTool(string id, string text, string tip, Container? parent = null)
    {
        var b = BarButton(text, () => SelectBuildTool(_buildTool == id ? "" : id), tip);
        if (parent != null) { _barContent.RemoveChild(b); parent.AddChild(b); }
        b.ToggleMode = true;
        if (text.Contains('\n')) b.AddThemeFontSizeOverride("font_size", 13);
        _buildToolButtons[id] = b;
        return b;
    }

    /// <summary>Picks one of the Build mode tools ("rooms", "furniture", "doors", "demolish") or none ("").</summary>
    public void SelectBuildTool(string id)
    {
        GameRoot.I.Tools?.Cancel();
        CloseTray();
        _buildTool = id;
        foreach (var (key, button) in _buildToolButtons) button.SetPressedNoSignal(key == id);
        switch (id)
        {
            case "rooms":
            case "foundations": OpenFoundationTray(); break;
            case "locked": OpenLockedTray(); break;
            case var d when d.StartsWith("dept:"): OpenRoomTray(d[5..]); break;
            case "furniture": OpenFurnitureTray(); break;
            case "doors": GameRoot.I.Tools!.StartDoor(); break;
            case "demolish": GameRoot.I.Tools!.StartDemolish(); break;
        }
    }

    public void ShowBuildPanel()
    {
        SetMode(true);
        SelectBuildTool("dept:ae");
    }

    /// <summary>Closes the catalogue tray and deselects the build tool (the tool controller calls this on right-click).</summary>
    public void CloseLeft()
    {
        CloseTray();
        _buildTool = "";
        foreach (var button in _buildToolButtons.Values) button.SetPressedNoSignal(false);
    }

    private void CloseTray()
    {
        if (_tray != null && IsInstanceValid(_tray)) _tray.QueueFree();
        _tray = null;
    }

    // ---------------------------------------------------------------- catalogue trays

    private VBoxContainer OpenTray()
    {
        CloseTray();
        _tray = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        var style = Ui.PanelBox(10);
        style.SetCornerRadiusAll(Math.Max(Ui.P.Radius, 10));
        _tray.AddThemeStyleboxOverride("panel", style);
        _tray.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom, Control.LayoutPresetMode.Minsize);
        _tray.GrowHorizontal = Control.GrowDirection.Both;
        _tray.GrowVertical = Control.GrowDirection.Begin;
        _tray.OffsetBottom = -84;
        _tray.OffsetTop = -84;
        _root.AddChild(_tray);
        var box = Ui.VBox(6);
        _tray.AddChild(box);
        return box;
    }

    /// <summary>A row of catalogue cards that scrolls sideways when it is wider than the screen.</summary>
    private HBoxContainer CardStrip(VBoxContainer tray, int cardCount, float cardWidth)
    {
        var cards = Ui.HBox(6);
        float available = GetViewport().GetVisibleRect().Size.X - 80;
        float wanted = cardCount * (cardWidth + 6) + 6;
        var scroll = new ScrollContainer
        {
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(Math.Min(available, wanted), wanted > available ? 92 : 78)
        };
        scroll.AddChild(cards);
        tray.AddChild(scroll);
        return cards;
    }

    private static Button Card(string text, string tip, Color swatch, float width, ButtonGroup group, Action action)
    {
        var b = Ui.Button(text, action, tip);
        b.ToggleMode = true;
        b.ButtonGroup = group;
        b.Alignment = HorizontalAlignment.Left;
        b.CustomMinimumSize = new Vector2(width, 74);
        b.AddThemeFontSizeOverride("font_size", 13);
        // A stripe of the room or item colour down the left edge of the card.
        var stripe = new ColorRect { Color = swatch, MouseFilter = Control.MouseFilterEnum.Ignore };
        stripe.SetAnchorsPreset(Control.LayoutPreset.LeftWide);
        stripe.OffsetLeft = 3;
        stripe.OffsetRight = 9;
        stripe.OffsetTop = 6;
        stripe.OffsetBottom = -6;
        b.AddChild(stripe);
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
            b.AddThemeStyleboxOverride(state, Ui.ButtonStyle(state, 16));
        return b;
    }

    private void OpenFoundationTray()
    {
        var tray = OpenTray();
        tray.AddChild(Ui.Label("Lay foundations ahead of time, or just build: rooms lay their own foundation on bare ground.", 13, Ui.Muted));
        var cards = CardStrip(tray, 1 + _sim.Db.Rooms.Values.Count(r => r.DepartmentId == ""), 170);
        var group = new ButtonGroup();
        cards.AddChild(Card($"Foundation slab\ndrag any size\n{Ui.Money(_sim.Db.Settings.FoundationCostPerTile)}/m²",
            "A concrete slab. Rooms built on it later skip the foundation cost.", new Color("#cfccc4"), 170, group,
            () => GameRoot.I.Tools!.StartFoundation()));
        foreach (var def in _sim.Db.Rooms.Values.Where(r => r.DepartmentId == ""))
        {
            string id = def.Id;
            cards.AddChild(Card($"{def.Name}\nmin {def.MinWidth} × {def.MinHeight} m\n{Ui.Money(def.BaseCost)} + {Ui.Money(def.CostPerTile)}/m²",
                def.Description, new Color(def.Color), 170, group, () => GameRoot.I.Tools!.StartBuildRoom(id)));
        }
    }

    private void OpenLockedTray()
    {
        var tray = OpenTray();
        tray.AddChild(Ui.Label("Departments unlock as the hospital grows. Click one to see every milestone on the Departments screen.", 13, Ui.Muted));
        var locked = _sim.Db.Departments.Values.Where(d => !_sim.Departments.IsUnlocked(d.Id)).OrderBy(d => d.Stage).ToList();
        var cards = CardStrip(tray, locked.Count, 190);
        var group = new ButtonGroup();
        foreach (var dept in locked)
        {
            var milestones = _sim.Departments.Milestones(dept);
            int met = milestones.Count(m => m.Met);
            string next = milestones.FirstOrDefault(m => !m.Met).Label ?? "";
            string status = !_sim.Departments.IsAvailable(dept.Id) ? "In a later update" : $"{met}/{milestones.Count} milestones";
            string tip = dept.Description + "\n\nTo unlock:\n" + string.Join("\n", milestones.Select(m =>
                $"{(m.Met ? "✔" : "✘")} {m.Label}" + (m.Target > 1 && !m.Met ? $" ({m.Current:N0} of {m.Target:N0})" : "")));
            string id = dept.Id;
            var card = Card($"{dept.Name}\nStage {dept.Stage}: {status}\n{(next != "" ? "Next: " + next : "")}", tip,
                _sim.Departments.IsAvailable(dept.Id) ? Ui.Accent : Ui.Muted, 190, group, () =>
                {
                    SetMode(false);
                    ShowDepartment(id);
                });
            cards.AddChild(card);
        }
    }

    private void OpenRoomTray(string departmentId)
    {
        var tray = OpenTray();
        tray.AddChild(Ui.Label($"{_sim.Db.Departments[departmentId].Name}: pick a room, then drag it out on the grid. 1 tile = 1 metre.", 13, Ui.Muted));
        var defs = _sim.Db.Rooms.Values.Where(r => r.DepartmentId == departmentId).ToList();
        var cards = CardStrip(tray, defs.Count, 150);
        var group = new ButtonGroup();
        foreach (var def in defs)
        {
            string id = def.Id;
            bool unlocked = def.DepartmentId == "" || _sim.Departments.IsUnlocked(def.DepartmentId);
            string name = def.Name.StartsWith("A&E ") ? def.Name[4..] : def.Name;
            var card = Card($"{name}\nmin {def.MinWidth} × {def.MinHeight} m\n{Ui.Money(def.BaseCost)} + {Ui.Money(def.CostPerTile)}/m²",
                def.Description, new Color(def.Color), 150, group, () => GameRoot.I.Tools!.StartBuildRoom(id));
            card.Disabled = !unlocked;
            cards.AddChild(card);
        }
    }

    private void OpenFurnitureTray()
    {
        var tray = OpenTray();
        var categories = _sim.Db.Furniture.Values.Select(f => f.Category).Distinct().OrderBy(c => c).ToList();
        if (!categories.Contains(_furnitureCategory)) _furnitureCategory = categories.FirstOrDefault() ?? "";

        var top = Ui.HBox(4);
        var categoryGroup = new ButtonGroup();
        foreach (string category in categories)
        {
            string c = category;
            var b = Ui.Button(category, () => { _furnitureCategory = c; GameRoot.I.Tools?.Cancel(); OpenFurnitureTray(); });
            b.ToggleMode = true;
            b.ButtonGroup = categoryGroup;
            b.SetPressedNoSignal(c == _furnitureCategory);
            top.AddChild(b);
        }
        top.AddChild(Ui.Spacer(true, 24));
        top.AddChild(Ui.Label("Quality:", 13, Ui.Muted));
        var qualityGroup = new ButtonGroup();
        foreach (var q in _sim.Db.QualityOrdered)
        {
            string id = q.Id;
            var b = Ui.Button(q.Name, () => { _furnitureQuality = id; GameRoot.I.Tools?.Cancel(); OpenFurnitureTray(); },
                $"Cost ×{q.CostMultiplier:0.##}, maintenance ×{q.MaintenanceMultiplier:0.##}, reliability ×{q.Reliability:0.##}");
            b.ToggleMode = true;
            b.ButtonGroup = qualityGroup;
            b.SetPressedNoSignal(id == _furnitureQuality);
            top.AddChild(b);
        }
        tray.AddChild(top);

        var items = _sim.Db.Furniture.Values.Where(f => f.Category == _furnitureCategory).OrderBy(f => f.Name).ToList();
        var cards = CardStrip(tray, items.Count, 170);
        var group = new ButtonGroup();
        foreach (var def in items)
        {
            string id = def.Id;
            double cost = ConstructionCostCalculator.FurnitureCost(_sim.Db, def, _furnitureQuality);
            string where = def.AllowedRooms.Count == 0 ? "Any room" : "Only: " + string.Join(", ", def.AllowedRooms.Select(r => _sim.Db.Rooms[r].Name));
            cards.AddChild(Card($"{def.Name}\n{def.Width} × {def.Height} m\n{Ui.Money(cost)}",
                $"{where}. Upkeep {Ui.Money(def.MaintenancePerDay)}/day. Click inside a room to place, R rotates.",
                new Color(def.Color), 170, group, () => GameRoot.I.Tools!.StartPlaceFurniture(id, _furnitureQuality)));
        }
    }

    /// <summary>Opens the Departments screen on one department (play mode).</summary>
    public void ShowDepartment(string departmentId)
    {
        var w = new DepartmentsWindow(_sim);
        OpenWindow(w);
        w.Select(departmentId);
    }

    /// <summary>Rebuilds the build bar after a department unlocks, keeping the player's mode.</summary>
    public void OnDepartmentUnlocked()
    {
        if (BuildMode) SetMode(true);
    }
}
