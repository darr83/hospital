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
    /// <summary>Width of the left rail plus a gap; panels beside it start here.</summary>
    public const int RailRight = RailWidth + Gap;
    private const int RailWidth = 88;
    private const int Gap = 12;

    private PanelContainer _rail = null!;
    private VBoxContainer _railTools = null!;
    private HBoxContainer? _buildTools;
    private PanelContainer? _deptBar;
    private PanelContainer? _tray;
    private readonly Dictionary<string, Button> _buildToolButtons = new();
    private readonly Dictionary<string, (Texture2D Normal, Texture2D Selected)> _deptIcons = new();
    private readonly List<(Button Button, Func<bool> IsOpen, string Icon)> _railButtons = new();
    private string _buildTool = "";
    private string _lastRoomTool = "dept:ae";
    private string _furnitureQuality = "standard";
    private string _furnitureCategory = "";

    public bool BuildMode { get; private set; }
    public string BuildTool => _buildTool;

    private static readonly Color RailHover = new("#e7f0fa");
    private static readonly Color CardBorder = new("#dde4ec");
    private static readonly Color NavText = new("#5b6b79");

    // ---------------------------------------------------------------- styles

    /// <summary>A rounded white floating card with a soft shadow (the department bar and trays).</summary>
    private static StyleBoxFlat FloatBox(int margin = 8, int radius = 14)
    {
        var box = new StyleBoxFlat { BgColor = Ui.P.Panel, AntiAliasing = true };
        box.SetCornerRadiusAll(radius);
        box.SetContentMarginAll(margin);
        box.ShadowColor = new Color(0.09f, 0.14f, 0.18f, 0.16f);
        box.ShadowSize = 12;
        box.ShadowOffset = new Vector2(0, 4);
        box.BorderColor = Ui.Border;
        box.SetBorderWidthAll(1);
        return box;
    }

    private static StyleBoxFlat Flat(Color bg, int radius = 10, int margin = 4, Color? border = null, int borderWidth = 0)
    {
        var box = new StyleBoxFlat { BgColor = bg, AntiAliasing = true };
        box.SetCornerRadiusAll(radius);
        box.SetContentMarginAll(margin);
        if (border is { } b)
        {
            box.BorderColor = b;
            box.SetBorderWidthAll(borderWidth);
        }
        return box;
    }

    /// <summary>A rail button as in Blueprint Hospital 3D: a line icon above a small label, tinted blue when open.</summary>
    private static Button RailButton(string text, string icon, string tip, Action action)
    {
        var b = Icons.Smooth(Ui.Button(text, action, tip));
        b.ToggleMode = true;
        b.Icon = Icons.Get(icon, 22, NavText);
        b.SetMeta("icon", icon);
        b.ExpandIcon = false;
        b.IconAlignment = HorizontalAlignment.Center;
        b.VerticalIconAlignment = VerticalAlignment.Top;
        b.CustomMinimumSize = new Vector2(RailWidth - 12, 56);
        b.AddThemeFontSizeOverride("font_size", 12);
        b.AddThemeFontOverride("font", Ui.Medium);
        b.AddThemeConstantOverride("icon_max_width", 22);
        b.AddThemeConstantOverride("h_separation", 4);
        var clear = Flat(new Color(1, 1, 1, 0), 10, 6);
        var hover = Flat(Ui.Ground, 10, 6);
        var on = Flat(Ui.BlueTint, 10, 6);
        foreach (var box in new[] { clear, hover, on }) box.ContentMarginLeft = box.ContentMarginRight = 2;
        b.AddThemeStyleboxOverride("normal", clear);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", on);
        b.AddThemeStyleboxOverride("hover_pressed", on);
        b.AddThemeStyleboxOverride("disabled", clear);
        foreach (var c in new[] { "font_color", "font_hover_color", "font_focus_color" }) b.AddThemeColorOverride(c, NavText);
        b.AddThemeColorOverride("font_pressed_color", Ui.Accent);
        b.AddThemeColorOverride("font_hover_pressed_color", Ui.Accent);
        b.AddThemeColorOverride("font_disabled_color", new Color(NavText, 0.45f));
        return b;
    }

    // ---------------------------------------------------------------- left rail

    private void BuildToolbar()
    {
        _rail = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        var box = new StyleBoxFlat { BgColor = Colors.White, BorderColor = Ui.Border, BorderWidthRight = 1 };
        box.ContentMarginLeft = box.ContentMarginRight = 6;
        box.ContentMarginTop = 10;
        box.ContentMarginBottom = 8;
        _rail.AddThemeStyleboxOverride("panel", box);
        _rail.SetAnchorsPreset(Control.LayoutPreset.LeftWide);
        _rail.OffsetLeft = 0;
        _rail.OffsetRight = RailWidth;
        _rail.OffsetTop = TopBarHeight;
        _rail.OffsetBottom = 0;
        _root.AddChild(_rail);

        _railTools = Ui.VBox(4);
        _rail.AddChild(Ui.Scroll(_railTools));
        BuildRail();
        SetMode(_sim.State.Rooms.Count == 0);
    }

    /// <summary>The rail's buttons: the same in Play and Build mode, as in Blueprint Hospital 3D.</summary>
    private void BuildRail()
    {
        Ui.Clear(_railTools);
        _railButtons.Clear();
        void Item(string text, string icon, string tip, Action action, Func<bool> isOpen, bool enabled = true)
        {
            var b = RailButton(text, icon, tip, action);
            b.Disabled = !enabled;
            _railTools.AddChild(b);
            _railButtons.Add((b, isOpen, icon));
        }
        bool Left<T>() => _left is T && IsInstanceValid(_left);
        bool Win<T>() => _window is T && IsInstanceValid(_window);

        Item("Hospital", "hospital", "Hospital boards: A&E, Inpatients and Clinics at a glance", () =>
        {
            if (BuildMode) SetMode(false);
            if (Left<BoardPanel>()) CloseLeftPanel(); else ShowBoards();
        }, () => Left<BoardPanel>());
        Item("Build", "layout-grid", "Build rooms, furniture and doors (Tab)", () => SetMode(!BuildMode), () => BuildMode);
        Item("Patients", "user", "Everyone on site, by red, amber and green", () => TogglePeople(false), () => Left<PeoplePanel>() && !((PeoplePanel)_left!).ShowingStaff);
        Item("Staff", "users", "Your staff and what they are doing", () => TogglePeople(true), () => Left<PeoplePanel>() && ((PeoplePanel)_left!).ShowingStaff);
        bool clinics = _sim.Departments.IsUnlocked("outpatients");
        Item("Clinics", "calendar-days", clinics ? "Clinic calendars, referrals and waiting lists" : "Clinics open once Outpatients is unlocked",
            () => PlayWindow<OutpatientsWindow>(() => new OutpatientsWindow(_sim)), () => Win<OutpatientsWindow>(), clinics);
        Item("Hire", "user-plus", "Hire staff, assign them and check shift cover", () => PlayWindow<StaffWindow>(() => new StaffWindow(_sim)), () => Win<StaffWindow>());
        Item("HR", "id-card", "Retention, recruitment campaigns, turnover and agency cover", () => PlayWindow<HrWindow>(() => new HrWindow(_sim)), () => Win<HrWindow>());
        Item("Departments", "clipboard-list", "Department checklists, unlocks and clinical policy", () => PlayWindow<DepartmentsWindow>(() => new DepartmentsWindow(_sim)), () => Win<DepartmentsWindow>());
        Item("Finances", "pound-sterling", "Income, costs, the NHS contract, budgets and loans", () => PlayWindow<FinanceWindow>(() => new FinanceWindow(_sim)), () => Win<FinanceWindow>());
        Item("Stats", "chart-column", "NHS standards, reputation and monthly board reports", () => PlayWindow<PerformanceWindow>(() => new PerformanceWindow(_sim)), () => Win<PerformanceWindow>());
        Item("Journal", "book-open", "Everything that has happened, and patient records", () => PlayWindow<JournalWindow>(() => new JournalWindow(_sim)), () => Win<JournalWindow>());
    }

    private void TogglePeople(bool staff)
    {
        if (BuildMode) SetMode(false);
        if (_left is PeoplePanel open && IsInstanceValid(open) && open.ShowingStaff == staff) CloseLeftPanel();
        else ShowPeople(staff);
    }

    private void PlayWindow<T>(Func<GameWindow> create) where T : GameWindow
    {
        if (BuildMode) SetMode(false);
        ToggleWindow<T>(create);
        RefreshToolbar();
    }

    public void SetMode(bool build)
    {
        BuildMode = build;
        CloseLeft();
        _buildToolButtons.Clear();
        CloseDeptBar();
        // In Build mode the room panel on the right stops above the department bar.
        _rightDock.OffsetBottom = build ? -(Gap + 112) : -Gap;
        if (build)
        {
            CloseWindow();
            CloseLeftPanel();
            BuildDeptBar();
        }
        if (_playButton != null) RefreshTopBar();
        RefreshToolbar();
    }

    /// <summary>Lights the rail button of the open panel or window (called a few times a second).</summary>
    private void RefreshToolbar()
    {
        foreach (var (button, isOpen, icon) in _railButtons)
        {
            if (!IsInstanceValid(button)) continue;
            bool on = isOpen();
            if (button.ButtonPressed != on || button.Icon == null)
            {
                button.SetPressedNoSignal(on);
                button.Icon = Icons.Get(icon, 22, on ? Ui.Accent : button.Disabled ? new Color(NavText, 0.45f) : NavText);
            }
        }
    }

    /// <summary>Rebuilds the rail and department bar after a department unlocks, keeping the player's mode.</summary>
    public void OnDepartmentUnlocked()
    {
        BuildRail();
        if (BuildMode)
        {
            string tool = _buildTool;
            CloseDeptBar();
            BuildDeptBar();
            if (tool != "") SelectBuildTool(tool);
        }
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
        float available = GetViewport().GetVisibleRect().Size.X - RailRight - Gap - 24 - 132;
        float width = Mathf.Clamp(available / count - 4, 78, 84);

        // Furniture, doors and demolish sit at the left end of the bar; the department buttons build rooms.
        var outer = Ui.HBox(8);
        _deptBar.AddChild(outer);
        var tools = Ui.VBox(3);
        tools.Alignment = BoxContainer.AlignmentMode.Center;
        foreach (var (id, text, icon, tip) in new[]
        {
            ("furniture", "Furniture", "sofa", "Furniture and equipment catalogue (F)"),
            ("doors", "Doors", "door-open", "Add or remove doors on walls"),
            ("demolish", "Demolish", "trash-2", "Demolish a room or corridor")
        })
        {
            string tool = id;
            var b = Icons.Smooth(Ui.Button(text, () => SelectBuildTool(_buildTool == tool ? "" : tool), tip));
            b.ToggleMode = true;
            b.Icon = Icons.Get(icon, 16, Colors.White);
            b.Alignment = HorizontalAlignment.Left;
            b.AddThemeColorOverride("icon_normal_color", NavText);
            b.AddThemeColorOverride("icon_hover_color", NavText);
            b.CustomMinimumSize = new Vector2(118, 30);
            b.AddThemeConstantOverride("icon_max_width", 16);
            b.AddThemeFontSizeOverride("font_size", 13);
            b.AddThemeColorOverride("icon_pressed_color", Colors.White);
            b.AddThemeColorOverride("icon_hover_pressed_color", Colors.White);
            _buildToolButtons[id] = b;
            tools.AddChild(b);
        }
        outer.AddChild(tools);
        outer.AddChild(new VSeparator());

        var row = Ui.HBox(4);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        row.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        if (count * (width + 4) > available)
        {
            var scroll = new ScrollContainer { VerticalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(available, 102) };
            scroll.AddChild(row);
            outer.AddChild(scroll);
        }
        else outer.AddChild(row);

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

}
