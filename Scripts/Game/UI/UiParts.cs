using System;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// The building blocks of the Blueprint Hospital 3D look, shared by the boards, lists and patient card:
/// white cards, grey sections, tabs in a grey track, chips, stat tiles and capacity bars.
/// </summary>
public static partial class Ui
{
    // Tile colours: a shade deeper than the triage colours so the numbers read clearly on them.
    public static readonly Color RedTile = new("#d32f2f");
    public static readonly Color AmberTile = new("#f9a825");
    public static readonly Color GreenTile = new("#2e7d32");
    public static readonly Color PurpleTile = new("#6b4fbb");
    public static readonly Color AmberInk = new("#2b1d00");
    public static readonly Color SectionBg = new("#f5f7fa");
    public static readonly Color Subtle = new("#f7f9fb");
    public static readonly Color Ground = new("#f2f5f8");
    public static readonly Color BlueTint = new("#e6eefa");
    public static readonly Color EmptySlot = new("#dce3e9");
    public static readonly Color AmberText = new("#8a5300");
    public static readonly Color RedText = new("#c4373d");
    public static readonly Color GreenText = new("#2e7d32");

    /// <summary>Colour of the stripe and tile for red (0), amber (1) and green (2).</summary>
    public static Color RagColor(int rag) => rag switch { 0 => RedTile, 1 => AmberTile, 2 => GreenTile, _ => new Color("#9aa6b1") };

    /// <summary>The white card every panel sits on: soft border, rounded corners and a shadow.</summary>
    public static StyleBoxFlat Card(int margin = 18, int radius = 14)
    {
        var box = Box(P.Panel, 99, margin, P.Border);
        box.SetCornerRadiusAll(radius);
        box.ShadowColor = new Color(0.09f, 0.14f, 0.18f, 0.16f);
        box.ShadowSize = 12;
        box.ShadowOffset = new Vector2(0, 4);
        box.AntiAliasing = true;
        return box;
    }

    /// <summary>A rounded box inside a card (grey section, white tile, tinted card).</summary>
    public static StyleBoxFlat Inset(Color bg, Color? border = null, int radius = 12, int h = 12, int v = 9)
    {
        var box = new StyleBoxFlat { BgColor = bg, AntiAliasing = true };
        box.SetCornerRadiusAll(radius);
        box.ContentMarginLeft = box.ContentMarginRight = h;
        box.ContentMarginTop = box.ContentMarginBottom = v;
        if (border is { } b)
        {
            box.BorderColor = b;
            box.SetBorderWidthAll(1);
        }
        return box;
    }

    public static PanelContainer Section(Control child, Color? bg = null, Color? border = null, int h = 12, int v = 9)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", Inset(bg ?? SectionBg, border, 12, h, v));
        panel.AddChild(child);
        return panel;
    }

    /// <summary>A label in the semibold weight, for names and figures.</summary>
    public static Label Strong(string text, int size = 14, Color? color = null)
    {
        var l = Label(text, size, color);
        l.AddThemeFontOverride("font", SemiBold);
        return l;
    }

    /// <summary>Small grey capitals above a group, e.g. "CUBICLES".</summary>
    public static Label Caps(string text, Color? color = null)
    {
        var l = Label(text.ToUpperInvariant(), 11, color ?? Muted);
        l.AddThemeFontOverride("font", SemiBold);
        return l;
    }

    /// <summary>A rich text label that sizes itself to its text and never takes the mouse.</summary>
    public static RichTextLabel Rt(string bbcode, int size, Color? color = null, bool expand = false, bool wrap = false,
        HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var label = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, ScrollActive = false, SelectionEnabled = false,
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = expand || wrap ? Control.SizeFlags.ExpandFill : Control.SizeFlags.ShrinkBegin,
            HorizontalAlignment = align, Text = bbcode
        };
        label.AddThemeColorOverride("default_color", color ?? P.Text);
        label.AddThemeFontSizeOverride("normal_font_size", size);
        label.AddThemeFontSizeOverride("bold_font_size", size);
        return label;
    }

    public static void Set(RichTextLabel label, string text)
    {
        if (label.Text != text) label.Text = text;
    }

    public static void Set(Label label, string text)
    {
        if (label.Text != text) label.Text = text;
    }

    /// <summary>The same small square close button on every panel.</summary>
    public static Button CloseButton(Action onPressed)
    {
        var b = Icons.Smooth(Button("", onPressed, "Close (Esc)"));
        b.Icon = Icons.Get("x", 16, P.Text);
        b.IconAlignment = HorizontalAlignment.Center;
        b.CustomMinimumSize = new Vector2(32, 32);
        b.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        b.AddThemeConstantOverride("icon_max_width", 16);
        var normal = Inset(P.Panel, P.Border, 8, 6, 6);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", Inset(Ground, P.Border, 8, 6, 6));
        b.AddThemeStyleboxOverride("pressed", Inset(Ground, P.Border, 8, 6, 6));
        return b;
    }

    /// <summary>A white icon button with a grey border, like the close button (rename, etc.).</summary>
    public static Button IconButton(string icon, string tip, Action onPressed)
    {
        var b = CloseButton(onPressed);
        b.Icon = Icons.Get(icon, 16, P.Text);
        b.TooltipText = tip;
        return b;
    }

    /// <summary>Makes a button the solid blue main action (e.g. "Find on map").</summary>
    public static Button Primary(Button b, int height = 40)
    {
        b.CustomMinimumSize = new Vector2(b.CustomMinimumSize.X, height);
        b.AddThemeStyleboxOverride("normal", Inset(Accent, null, 10, 14, 8));
        b.AddThemeStyleboxOverride("hover", Inset(Accent.Lightened(0.08f), null, 10, 14, 8));
        b.AddThemeStyleboxOverride("pressed", Inset(Accent.Darkened(0.15f), null, 10, 14, 8));
        b.AddThemeStyleboxOverride("disabled", Inset(new Color("#c3ccd4"), null, 10, 14, 8));
        foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
            b.AddThemeColorOverride(c, Colors.White);
        b.AddThemeFontSizeOverride("font_size", 15);
        return b;
    }

    /// <summary>The grey track that holds a row of tabs.</summary>
    public static PanelContainer TabTrack(Control row)
    {
        var track = new PanelContainer();
        track.AddThemeStyleboxOverride("panel", Inset(new Color("#e9eef2"), null, 12, 4, 4));
        track.AddChild(row);
        return track;
    }

    /// <summary>A tab: white with a grey border, solid blue when it is the open one.</summary>
    public static Button Tab(string text, Action onPressed, int height = 34)
    {
        var b = Button(text, onPressed);
        b.ToggleMode = true;
        b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        b.CustomMinimumSize = new Vector2(0, height);
        b.AddThemeFontSizeOverride("font_size", 13);
        StyleTab(b);
        return b;
    }

    public static void StyleTab(Button b)
    {
        var on = Inset(Accent, Accent, 9, 14, 5);
        on.ShadowColor = new Color(0.12f, 0.37f, 0.75f, 0.3f);
        on.ShadowSize = 4;
        on.ShadowOffset = new Vector2(0, 2);
        b.AddThemeStyleboxOverride("normal", Inset(P.Panel, P.Border, 9, 14, 5));
        b.AddThemeStyleboxOverride("hover", Inset(new Color("#f5f8fb"), new Color("#b9c4ce"), 9, 14, 5));
        b.AddThemeStyleboxOverride("pressed", on);
        b.AddThemeStyleboxOverride("hover_pressed", on);
        foreach (var c in new[] { "font_color", "font_hover_color", "font_focus_color" }) b.AddThemeColorOverride(c, P.Text);
        b.AddThemeColorOverride("font_pressed_color", Colors.White);
        b.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
    }

    /// <summary>A small rounded tag: "Amber", "Majors 1", "Walked in".</summary>
    public static (PanelContainer Chip, Label Text) Chip(string text = "", Color? bg = null, Color? fg = null)
    {
        var chip = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var label = Label(text, 13, fg ?? P.Text);
        label.AddThemeFontOverride("font", Medium);
        chip.AddChild(label);
        SetChip((chip, label), text, bg ?? Ground, fg ?? P.Text);
        return (chip, label);
    }

    public static void SetChip((PanelContainer Chip, Label Text) chip, string text, Color bg, Color fg)
    {
        chip.Text.Text = text;
        chip.Text.AddThemeColorOverride("font_color", fg);
        chip.Chip.AddThemeStyleboxOverride("panel", Inset(bg, null, 7, 9, 3));
        chip.Chip.Visible = text != "";
    }

    /// <summary>A white tile with a small caption, a big figure and a note: "4-hour target / 100% / 95% standard".</summary>
    public static (PanelContainer Tile, RichTextLabel Value) StatTile(string title, string note)
    {
        var stack = VBox(0);
        stack.MouseFilter = Control.MouseFilterEnum.Ignore;
        stack.AddChild(Label(title, 11, Muted));
        var value = Rt("", 19);
        stack.AddChild(value);
        stack.AddChild(Label(note, 11, Muted));
        var tile = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Pass };
        tile.AddThemeStyleboxOverride("panel", Inset(P.Panel, P.Border, 12, 9, 6));
        tile.AddChild(stack);
        return (tile, value);
    }

    /// <summary>A round badge with someone's initials.</summary>
    public static (PanelContainer Badge, Label Initials) Avatar(int size)
    {
        var badge = new PanelContainer { CustomMinimumSize = new Vector2(size, size), MouseFilter = Control.MouseFilterEnum.Ignore };
        var initials = Strong("", size * 2 / 5, Colors.White);
        initials.HorizontalAlignment = HorizontalAlignment.Center;
        initials.VerticalAlignment = VerticalAlignment.Center;
        badge.AddChild(initials);
        return (badge, initials);
    }

    public static void SetAvatar((PanelContainer Badge, Label Initials) avatar, string name, Color color)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        avatar.Initials.Text = parts.Length switch
        {
            0 => "?",
            1 => parts[0][..1].ToUpperInvariant(),
            _ => (parts[0][..1] + parts[^1][..1]).ToUpperInvariant()
        };
        var box = new StyleBoxFlat { BgColor = color, AntiAliasing = true };
        box.SetCornerRadiusAll(99);
        avatar.Badge.AddThemeStyleboxOverride("panel", box);
    }

    /// <summary>Minutes as "35 min", "1 h 05 m" or "2 d 4 h".</summary>
    public static string Duration(double minutes)
    {
        if (minutes < 60) return $"{Math.Max(0, minutes):0} min";
        if (minutes < 48 * 60) return $"{(int)(minutes / 60)} h {(int)(minutes % 60):00} m";
        return $"{(int)(minutes / 1440)} d {(int)(minutes % 1440 / 60)} h";
    }
}

/// <summary>A row of rounded slots, one per bed or cubicle, filled for each in use (one smooth bar when there are many).</summary>
public partial class CapacityBar : Control
{
    private const float Height = 10, Gap = 3;
    private const int MaxSlots = 12;
    private Color _fill;
    private readonly Color _empty;
    private int _used, _total;

    public CapacityBar(Color fill, Color? empty = null)
    {
        _fill = fill;
        _empty = empty ?? Ui.EmptySlot;
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(40, Height);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    public CapacityBar() : this(Colors.Gray) { }

    public void Set(int used, int total, Color? fill = null)
    {
        var colour = fill ?? _fill;
        if (used == _used && total == _total && colour == _fill) return;
        _used = used;
        _total = total;
        _fill = colour;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float width = Size.X;
        if (_total <= 0)
        {
            Slot(0, width, _empty);
            return;
        }
        if (_total > MaxSlots || (width - Gap * (_total - 1)) / _total < 8)
        {
            Slot(0, width, _empty);
            float share = Math.Clamp(_used / (float)_total, 0, 1);
            if (share > 0) Slot(0, Math.Max(Height, width * share), _fill);
            return;
        }
        float slot = (width - Gap * (_total - 1)) / _total;
        for (int i = 0; i < _total; i++) Slot(i * (slot + Gap), slot, i < _used ? _fill : _empty);
    }

    private void Slot(float x, float w, Color colour)
    {
        var box = new StyleBoxFlat { BgColor = colour, AntiAliasing = true };
        box.SetCornerRadiusAll((int)(Height / 2));
        DrawStyleBox(box, new Rect2(x, (Size.Y - Height) / 2, w, Height));
    }
}
