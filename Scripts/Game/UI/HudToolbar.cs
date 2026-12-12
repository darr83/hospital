using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Construction;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// The floating toolbar down the left edge (Build/Play switch and the tools for the current mode) and,
/// in Build mode only, the department bar along the bottom with its room tray above it. Play mode has no
/// bottom bar, so the whole map stays visible.
/// </summary>
public partial class Hud
{
    /// <summary>Width of the left toolbar including its gap from the screen edge; other panels start right of it.</summary>
    public const int RailRight = 120;
    private const int Gap = 12;

    private PanelContainer _rail = null!;
    private VBoxContainer _railTools = null!;
    private Button _buildModeButton = null!, _playModeButton = null!;
    private PanelContainer? _deptBar;
    private PanelContainer? _tray;
    private readonly Dictionary<string, Button> _buildToolButtons = new();
    private readonly Dictionary<string, (Texture2D Normal, Texture2D Selected)> _deptIcons = new();
    private readonly List<(Button Button, Type Window)> _playButtons = new();
    private string _buildTool = "";
    private string _lastRoomTool = "dept:ae";
    private string _furnitureQuality = "standard";
    private string _furnitureCategory = "";

    public bool BuildMode { get; private set; }
    public string BuildTool => _buildTool;

    private static readonly Color RailHover = new("#e7f0fa");
    private static readonly Color CardBorder = new("#dde4ec");

    // ---------------------------------------------------------------- styles

    /// <summary>A rounded white floating card with a soft shadow (the toolbar, department bar and trays).</summary>
    private static StyleBoxFlat FloatBox(int margin = 8, int radius = 14)
    {
        var box = new StyleBoxFlat { BgColor = Ui.P.Panel };
        box.SetCornerRadiusAll(radius);
        box.SetContentMarginAll(margin);
        box.ShadowColor = new Color(0.04f, 0.12f, 0.24f, 0.24f);
        box.ShadowSize = 12;
        box.ShadowOffset = new Vector2(0, 4);
        box.BorderColor = new Color(0.04f, 0.12f, 0.24f, 0.10f);
        box.SetBorderWidthAll(1);
        return box;
    }

    private static StyleBoxFlat Flat(Color bg, int radius = 10, int margin = 4, Color? border = null, int borderWidth = 0)
    {
        var box = new StyleBoxFlat { BgColor = bg };
        box.SetCornerRadiusAll(radius);
        box.SetContentMarginAll(margin);
        if (border is { } b)
        {
            box.BorderColor = b;
            box.SetBorderWidthAll(borderWidth);
        }
        return box;
    }

    /// <summary>A toolbar button: icon above a short label, blue when selected.</summary>
    private static Button RailButton(string text, string icon, string tip, Action action)
    {
        var b = Icons.Smooth(Ui.Button(text, action, tip));
        b.ToggleMode = true;
        b.Icon = Icons.Get(icon, 24, Colors.White);
        b.ExpandIcon = false;
        b.IconAlignment = HorizontalAlignment.Center;
        b.VerticalIconAlignment = VerticalAlignment.Top;
        b.CustomMinimumSize = new Vector2(84, 58);
        b.AddThemeFontSizeOverride("font_size", 12);
        b.AddThemeConstantOverride("icon_max_width", 24);
        b.AddThemeConstantOverride("h_separation", 3);
        var clear = Flat(new Color(1, 1, 1, 0), 10, 6);
        var hover = Flat(RailHover, 10, 6);
        var on = Flat(Ui.Accent, 10, 6);
        foreach (var box in new[] { clear, hover, on }) box.ContentMarginLeft = box.ContentMarginRight = 2;
        b.AddThemeStyleboxOverride("normal", clear);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", on);
        b.AddThemeStyleboxOverride("hover_pressed", on);
        b.AddThemeStyleboxOverride("disabled", clear);
        b.AddThemeColorOverride("font_color", Ui.Text);
        b.AddThemeColorOverride("font_hover_color", Ui.Text);
        b.AddThemeColorOverride("font_pressed_color", Colors.White);
        b.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
        b.AddThemeColorOverride("icon_normal_color", Ui.Accent);
        b.AddThemeColorOverride("icon_hover_color", Ui.Accent);
        b.AddThemeColorOverride("icon_focus_color", Ui.Accent);
        b.AddThemeColorOverride("icon_pressed_color", Colors.White);
        b.AddThemeColorOverride("icon_hover_pressed_color", Colors.White);
        return b;
    }

    private static Control RailDivider()
    {
        var line = new ColorRect { Color = Ui.Border, CustomMinimumSize = new Vector2(0, 1), MouseFilter = Control.MouseFilterEnum.Ignore };
        var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        pad.AddThemeConstantOverride("margin_left", 10);
        pad.AddThemeConstantOverride("margin_right", 10);
        pad.AddThemeConstantOverride("margin_top", 4);
        pad.AddThemeConstantOverride("margin_bottom", 4);
        pad.AddChild(line);
        return pad;
    }

    // ---------------------------------------------------------------- left toolbar

    private void BuildToolbar()
    {
        _rail = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        _rail.AddThemeStyleboxOverride("panel", FloatBox(6));
        _rail.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        _rail.OffsetLeft = Gap;
        _rail.OffsetTop = TopBarHeight + Gap;
        _root.AddChild(_rail);

        var column = Ui.VBox(2);
        _rail.AddChild(column);

        // The Build/Play switch sits in its own tinted well at the top.
        var well = new PanelContainer();
        well.AddThemeStyleboxOverride("panel", Flat(new Color("#eef3f9"), 11, 3));
        var modes = Ui.VBox(3);
        well.AddChild(modes);
        _buildModeButton = RailButton("Build", "hammer", "Build mode: rooms, furniture, doors and demolition (Tab)", () => SetMode(true));
        _playModeButton = RailButton("Play", "play", "Play mode: staff, patients, departments and finance (Tab)", () => SetMode(false));
        foreach (var b in new[] { _buildModeButton, _playModeButton })
        {
            b.CustomMinimumSize = new Vector2(78, 50);
            b.AddThemeStyleboxOverride("hover", Flat(new Color("#dde8f4"), 9, 5));
            modes.AddChild(b);
        }
        column.AddChild(well);
        column.AddChild(Ui.Spacer(false, 4));

        _railTools = Ui.VBox(2);
        column.AddChild(_railTools);

        SetMode(_sim.State.Rooms.Count == 0);
    }

    private Button RailTool(string text, string icon, string tip, Action action)
    {
        var b = RailButton(text, icon, tip, action);
        _railTools.AddChild(b);
        return b;
    }

    private void PlayTool<T>(string text, string icon, string tip, Func<GameWindow> create) where T : GameWindow
    {
        var b = RailTool(text, icon, tip, () => ToggleWindow<T>(create));
        _playButtons.Add((b, typeof(T)));
    }

    public void SetMode(bool build)
    {
        BuildMode = build;
        _buildModeButton.SetPressedNoSignal(build);
        _playModeButton.SetPressedNoSignal(!build);
        CloseLeft();
        Ui.Clear(_railTools);
        _buildToolButtons.Clear();
        _playButtons.Clear();
        CloseDeptBar();
        // In Build mode the room panel on the right stops above the department bar.
        _rightDock.OffsetBottom = build ? -(Gap + 112) : -Gap;
        if (build)
        {
            CloseWindow();
            var rooms = RailTool("Rooms", "layout-grid", "Build rooms, department by department (B)", () => SelectBuildTool(_lastRoomTool));
            _buildToolButtons["rooms"] = rooms;
            _buildToolButtons["furniture"] = RailTool("Furniture", "sofa", "Furniture and equipment catalogue (F)",
                () => SelectBuildTool(_buildTool == "furniture" ? "" : "furniture"));
            _buildToolButtons["doors"] = RailTool("Doors", "door-open", "Add or remove doors on walls",
                () => SelectBuildTool(_buildTool == "doors" ? "" : "doors"));
            _buildToolButtons["demolish"] = RailTool("Demolish", "trash-2", "Demolish a room or corridor",
                () => SelectBuildTool(_buildTool == "demolish" ? "" : "demolish"));
            BuildDeptBar();
        }
        else
        {
            PlayTool<StaffWindow>("Staff", "users", "Hire and assign staff", () => new StaffWindow(_sim));
            PlayTool<HrWindow>("HR", "id-card", "Retention, recruitment campaigns, turnover and agency cover", () => new HrWindow(_sim));
            _railTools.AddChild(RailDivider());
            PlayTool<PatientsWindow>("Patients", "clipboard-plus", "Patients on site, their symptoms, tests and diagnosis", () => new PatientsWindow(_sim));
            PlayTool<DepartmentsWindow>("Departments", "hospital", "Department checklists and clinical policy", () => new DepartmentsWindow(_sim));
            if (_sim.Departments.IsUnlocked("outpatients"))
                PlayTool<OutpatientsWindow>("Outpatients", "calendar-check", "Clinic calendars, referrals and waiting lists", () => new OutpatientsWindow(_sim));
            _railTools.AddChild(RailDivider());
            PlayTool<FinanceWindow>("Finance", "pound-sterling", "Income, costs, the NHS contract, budgets and loans", () => new FinanceWindow(_sim));
            PlayTool<PerformanceWindow>("Performance", "chart-line", "NHS standards, reputation and monthly board reports", () => new PerformanceWindow(_sim));
        }
        RefreshToolbar();
    }

    /// <summary>Lights the toolbar button of the open window (called a few times a second).</summary>
    private void RefreshToolbar()
    {
        var open = _window != null && IsInstanceValid(_window) ? _window.GetType() : null;
        foreach (var (button, type) in _playButtons)
            if (IsInstanceValid(button)) button.SetPressedNoSignal(open == type);
    }

    // ---------------------------------------------------------------- department bar (Build mode)

    private void BuildDeptBar()
    {
        _deptIcons.Clear();
        _deptBar = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        _deptBar.AddThemeStyleboxOverride("panel", FloatBox(8));
        _deptBar.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        _deptBar.OffsetLeft = _deptBar.OffsetRight = RailRight;
        _deptBar.GrowHorizontal = Control.GrowDirection.End;
        _deptBar.GrowVertical = Control.GrowDirection.Begin;
        _deptBar.OffsetTop = -Gap;
        _deptBar.OffsetBottom = -Gap;
        _root.AddChild(_deptBar);

        var unlocked = _sim.Db.Departments.Values.Where(d => _sim.Departments.IsUnlocked(d.Id)).OrderBy(d => d.Stage).ToList();
        int locked = _sim.Db.Departments.Values.Count(d => !_sim.Departments.IsUnlocked(d.Id));
        int count = 1 + unlocked.Count + (locked > 0 ? 1 : 0);
        float available = GetViewport().GetVisibleRect().Size.X - RailRight - Gap - 24;
        float width = Mathf.Clamp(available / count - 4, 62, 84);

        var row = Ui.HBox(4);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        row.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        if (count * (width + 4) > available)
        {
            var scroll = new ScrollContainer { VerticalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(available, 102) };
            scroll.AddChild(row);
            _deptBar.AddChild(scroll);
        }
        else _deptBar.AddChild(row);

        row.AddChild(DeptButton("foundations", "Foundations", "brick-wall",
            "Foundations and corridors: lay concrete slabs ahead of time and build corridors", Icons.DepartmentColor("foundations"), width));
        foreach (var dept in unlocked)
            row.AddChild(DeptButton("dept:" + dept.Id, Icons.DepartmentShortName(dept.Id, dept.Name), Icons.DepartmentIcon(dept.Id),
                $"{dept.Name} rooms", Icons.DepartmentColor(dept.Id), width));
        if (locked > 0)
            row.AddChild(DeptButton("locked", $"Locked ({locked})", "lock", "Departments that unlock as the hospital grows",
                new Color("#aab5c2"), width));
    }

    private Button DeptButton(string id, string text, string icon, string tip, Color color, float width)
    {
        var b = Icons.Smooth(Ui.Button(text, () => SelectBuildTool(_buildTool == id ? "" : id), tip));
        b.ToggleMode = true;
        var normal = Icons.Tile(icon, 52, Colors.White, color, circle: true, iconScale: 0.52f, padded: true);
        var selected = Icons.Tile(icon, 52, Colors.White, color, circle: true, iconScale: 0.52f, ring: true);
        _deptIcons[id] = (normal, selected);
        b.Icon = normal;
        b.ExpandIcon = false;
        b.IconAlignment = HorizontalAlignment.Center;
        b.VerticalIconAlignment = VerticalAlignment.Top;
        b.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        b.CustomMinimumSize = new Vector2(width, 86);
        b.AddThemeConstantOverride("icon_max_width", 52);
        b.AddThemeConstantOverride("h_separation", 2);
        b.AddThemeFontSizeOverride("font_size", 11);
        var clear = Flat(new Color(1, 1, 1, 0), 10, 3);
        b.AddThemeStyleboxOverride("normal", clear);
        b.AddThemeStyleboxOverride("hover", Flat(RailHover, 10, 3));
        b.AddThemeStyleboxOverride("pressed", clear);
        b.AddThemeStyleboxOverride("hover_pressed", Flat(RailHover, 10, 3));
        b.AddThemeColorOverride("font_color", Ui.Text);
        b.AddThemeColorOverride("font_hover_color", Ui.Text);
        b.AddThemeColorOverride("font_pressed_color", Ui.Accent);
        b.AddThemeColorOverride("font_hover_pressed_color", Ui.Accent);
        _buildToolButtons[id] = b;
        return b;
    }

    private void CloseDeptBar()
    {
        if (_deptBar != null && IsInstanceValid(_deptBar)) _deptBar.QueueFree();
        _deptBar = null;
    }

    // ---------------------------------------------------------------- tool selection

    /// <summary>
    /// Picks a Build mode tool: "foundations", "dept:ID", "locked", "furniture", "doors", "demolish",
    /// or "rooms" (the last department used), or none ("").
    /// </summary>
    public void SelectBuildTool(string id)
    {
        GameRoot.I.Tools?.Cancel();
        CloseTray();
        if (id == "rooms") id = _lastRoomTool;
        bool roomTool = id == "foundations" || id == "locked" || id.StartsWith("dept:");
        if (roomTool) _lastRoomTool = id;
        _buildTool = id;
        foreach (var (key, button) in _buildToolButtons)
        {
            bool on = key == id || key == "rooms" && roomTool;
            button.SetPressedNoSignal(on);
            if (_deptIcons.TryGetValue(key, out var icons)) button.Icon = key == id ? icons.Selected : icons.Normal;
        }
        switch (id)
        {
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
        foreach (var (key, button) in _buildToolButtons)
        {
            button.SetPressedNoSignal(false);
            if (_deptIcons.TryGetValue(key, out var icons)) button.Icon = icons.Normal;
        }
    }

    private void CloseTray()
    {
        if (_tray != null && IsInstanceValid(_tray)) _tray.QueueFree();
        _tray = null;
    }

    // ---------------------------------------------------------------- catalogue trays

    /// <summary>Opens the floating tray above the department bar. Returns the row to fill: a header column, then cards.</summary>
    private HBoxContainer OpenTray()
    {
        CloseTray();
        _tray = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        _tray.AddThemeStyleboxOverride("panel", FloatBox(12));
        _tray.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        _tray.GrowVertical = Control.GrowDirection.Begin;
        float barHeight = _deptBar != null && IsInstanceValid(_deptBar) ? Math.Max(_deptBar.Size.Y, _deptBar.GetCombinedMinimumSize().Y) : 0;
        _tray.OffsetLeft = RailRight;
        _tray.OffsetTop = _tray.OffsetBottom = -(Gap + barHeight + 10);
        _root.AddChild(_tray);
        var row = Ui.HBox(12);
        _tray.AddChild(row);
        return row;
    }

    /// <summary>The tray's header column: a coloured icon and title, with a short hint below.</summary>
    private VBoxContainer TrayHeader(HBoxContainer tray, string icon, Color color, string title, string hint, float width = 160)
    {
        var head = Ui.VBox(6);
        head.CustomMinimumSize = new Vector2(width, 0);
        head.Alignment = BoxContainer.AlignmentMode.Center;
        var titleRow = Ui.HBox(8);
        titleRow.AddChild(Icons.Smooth(new TextureRect
        {
            Texture = Icons.Get(icon, 22, color), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            CustomMinimumSize = new Vector2(22, 22), StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        }));
        titleRow.AddChild(Ui.Label(title, 16, color));
        head.AddChild(titleRow);
        var h = Ui.Label(hint, 12, Ui.Muted, wrap: true);
        h.CustomMinimumSize = new Vector2(width, 0);
        head.AddChild(h);
        tray.AddChild(head);
        return head;
    }

    /// <summary>A row of catalogue cards that scrolls sideways when it is wider than the screen.</summary>
    private HBoxContainer CardStrip(HBoxContainer tray, int cardCount, float cardWidth, float height, float used = 190, bool reserveRight = true)
    {
        var cards = Ui.HBox(8);
        // Leave the right-hand side free for the room panel, which opens beside the tray.
        float available = GetViewport().GetVisibleRect().Size.X - RailRight - (reserveRight ? 412 : 0) - Gap - 40 - used;
        float wanted = cardCount * (cardWidth + 8);
        var scroll = new ScrollContainer
        {
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(Math.Min(available, wanted), wanted > available ? height + 14 : height)
        };
        scroll.AddChild(cards);
        tray.AddChild(scroll);
        return cards;
    }

    /// <summary>
    /// A catalogue card. With an icon: a coloured icon tile, then the first line in bold and the rest below.
    /// Without one: the text with a coloured stripe down the left edge. The card's text is kept in its
    /// "label" meta so tools and tests can find it.
    /// </summary>
    private static Button Card(string text, string tip, Color color, float width, ButtonGroup group, Action action, string icon = "", float height = 74)
    {
        var b = Ui.Button(icon == "" ? text : "", action, tip);
        b.SetMeta("label", text);
        b.ToggleMode = true;
        b.ButtonGroup = group;
        b.Alignment = HorizontalAlignment.Left;
        b.CustomMinimumSize = new Vector2(width, height);
        b.AddThemeFontSizeOverride("font_size", 12);
        int left = 12;
        if (icon != "")
        {
            var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 10);
            var column = Ui.VBox(1);
            column.MouseFilter = Control.MouseFilterEnum.Ignore;
            margin.AddChild(column);
            column.AddChild(Icons.Smooth(new TextureRect
            {
                Texture = Icons.Tile(icon, 40, color, new Color(color, 0.13f), circle: false, iconScale: 0.55f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspect,
                CustomMinimumSize = new Vector2(40, 40), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
                MouseFilter = Control.MouseFilterEnum.Ignore
            }));
            column.AddChild(Ui.Spacer(false, 4));
            var lines = text.Split('\n');
            var title = Ui.Label(lines[0], 13, Ui.Text);
            title.AddThemeConstantOverride("outline_size", 1);
            title.AddThemeColorOverride("font_outline_color", Ui.Text);
            title.ClipText = true;
            title.MouseFilter = Control.MouseFilterEnum.Ignore;
            column.AddChild(title);
            foreach (string line in lines.Skip(1).Where(l => l != ""))
            {
                var l = Ui.Label(line, 11, Ui.Muted);
                l.ClipText = true;
                l.MouseFilter = Control.MouseFilterEnum.Ignore;
                column.AddChild(l);
            }
            b.AddChild(margin);
        }
        else
        {
            // A stripe of the item colour down the left edge of the card.
            var stripe = new ColorRect { Color = color, MouseFilter = Control.MouseFilterEnum.Ignore };
            stripe.SetAnchorsPreset(Control.LayoutPreset.LeftWide);
            stripe.OffsetLeft = 5;
            stripe.OffsetRight = 10;
            stripe.OffsetTop = 8;
            stripe.OffsetBottom = -8;
            b.AddChild(stripe);
            left = 18;
        }
        var normal = Flat(Ui.P.Panel, 10, 8, CardBorder, 1);
        var hover = Flat(new Color("#f5f9fd"), 10, 8, Ui.Accent, 1);
        var on = Flat(new Color("#eef5fc"), 10, 8, Ui.Accent, 2);
        var off = Flat(new Color("#f3f5f7"), 10, 8, CardBorder, 1);
        foreach (var box in new[] { normal, hover, on, off }) box.ContentMarginLeft = left;
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", on);
        b.AddThemeStyleboxOverride("hover_pressed", on);
        b.AddThemeStyleboxOverride("disabled", off);
        foreach (string c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
            b.AddThemeColorOverride(c, Ui.Text);
        return b;
    }

    private void OpenFoundationTray()
    {
        var tray = OpenTray();
        TrayHeader(tray, "brick-wall", Icons.DepartmentColor("foundations"), "Foundations",
            "Lay slabs ahead of time, or just build: rooms lay their own foundation on bare ground.");
        var corridorRooms = _sim.Db.Rooms.Values.Where(r => r.DepartmentId == "").ToList();
        var cards = CardStrip(tray, 1 + corridorRooms.Count, 170, 122);
        var group = new ButtonGroup();
        var foundationColor = Icons.DepartmentColor("foundations");
        cards.AddChild(Card($"Foundation slab\ndrag any size\n{Ui.Money(_sim.Db.Settings.FoundationCostPerTile)}/m²",
            "A concrete slab. Rooms built on it later skip the foundation cost.", foundationColor, 170, group,
            () => GameRoot.I.Tools!.StartFoundation(), "brick-wall", 122));
        foreach (var def in corridorRooms)
        {
            string id = def.Id;
            cards.AddChild(Card($"{def.Name}\nmin {def.MinWidth} × {def.MinHeight} m\n{Ui.Money(def.BaseCost)} + {Ui.Money(def.CostPerTile)}/m²",
                def.Description, foundationColor, 170, group, () => GameRoot.I.Tools!.StartBuildRoom(id), Icons.RoomIcon(id, ""), 122));
        }
    }

    private void OpenLockedTray()
    {
        var tray = OpenTray();
        TrayHeader(tray, "lock", Ui.Muted, "Locked", "Departments unlock as the hospital grows. Click one to see every milestone.");
        var locked = _sim.Db.Departments.Values.Where(d => !_sim.Departments.IsUnlocked(d.Id)).OrderBy(d => d.Stage).ToList();
        var cards = CardStrip(tray, locked.Count, 210, 122);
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
            var color = _sim.Departments.IsAvailable(dept.Id) ? Icons.DepartmentColor(dept.Id) : Ui.Muted;
            var card = Card($"{dept.Name}\nStage {dept.Stage}: {status}\n{(next != "" ? "Next: " + next : "")}", tip,
                color, 210, group, () =>
                {
                    SetMode(false);
                    ShowDepartment(id);
                }, Icons.DepartmentIcon(dept.Id), 122);
            cards.AddChild(card);
        }
    }

    private void OpenRoomTray(string departmentId)
    {
        var tray = OpenTray();
        var dept = _sim.Db.Departments[departmentId];
        var color = Icons.DepartmentColor(departmentId);
        TrayHeader(tray, Icons.DepartmentIcon(departmentId), color, Icons.DepartmentShortName(departmentId, dept.Name),
            "Pick a room, then drag it out on the grid. 1 tile = 1 metre.");
        var defs = _sim.Db.Rooms.Values.Where(r => r.DepartmentId == departmentId).ToList();
        var cards = CardStrip(tray, defs.Count, 160, 122);
        var group = new ButtonGroup();
        foreach (var def in defs)
        {
            string id = def.Id;
            bool unlocked = def.DepartmentId == "" || _sim.Departments.IsUnlocked(def.DepartmentId);
            string name = def.Name.StartsWith("A&E ") ? def.Name[4..] : def.Name;
            var card = Card($"{name}\nmin {def.MinWidth} × {def.MinHeight} m\n{Ui.Money(def.BaseCost)} + {Ui.Money(def.CostPerTile)}/m²",
                def.Description, color, 160, group, () => GameRoot.I.Tools!.StartBuildRoom(id), Icons.RoomIcon(id, departmentId), 122);
            card.Disabled = !unlocked;
            cards.AddChild(card);
        }
    }

    private void OpenFurnitureTray()
    {
        var tray = OpenTray();
        var categories = _sim.Db.Furniture.Values.Select(f => f.Category).Distinct().OrderBy(c => c).ToList();
        if (!categories.Contains(_furnitureCategory)) _furnitureCategory = categories.FirstOrDefault() ?? "";

        var column = Ui.VBox(8);
        tray.AddChild(column);
        var top = Ui.HBox(4);
        var titleIcon = Icons.Smooth(new TextureRect
        {
            Texture = Icons.Get("sofa", 22, Ui.Accent), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            CustomMinimumSize = new Vector2(22, 22), StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        });
        top.AddChild(titleIcon);
        top.AddChild(Ui.Label("Furniture", 16, Ui.Accent));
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
        column.AddChild(top);
        // Categories on their own row, scrolling sideways if the screen is narrow.
        var categoryRow = Ui.HBox(4);
        var categoryScroll = new ScrollContainer
        {
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(Math.Min(GetViewport().GetVisibleRect().Size.X - RailRight - Gap - 40, categories.Count * 98), 38)
        };
        categoryScroll.AddChild(categoryRow);
        column.AddChild(categoryScroll);
        var categoryGroup = new ButtonGroup();
        foreach (string category in categories)
        {
            string c = category;
            var b = Ui.Button(category, () => { _furnitureCategory = c; GameRoot.I.Tools?.Cancel(); OpenFurnitureTray(); });
            b.ToggleMode = true;
            b.ButtonGroup = categoryGroup;
            b.SetPressedNoSignal(c == _furnitureCategory);
            categoryRow.AddChild(b);
        }

        var items = _sim.Db.Furniture.Values.Where(f => f.Category == _furnitureCategory).OrderBy(f => f.Name).ToList();
        var strip = Ui.HBox(0);
        column.AddChild(strip);
        // The furniture tray is already as wide as its category row, so its cards use the full width.
        var cards = CardStrip(strip, items.Count, 170, 74, used: 0, reserveRight: false);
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

    /// <summary>Rebuilds the toolbar after a department unlocks, keeping the player's mode.</summary>
    public void OnDepartmentUnlocked() => SetMode(BuildMode);
}
