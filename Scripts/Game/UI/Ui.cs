using System;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>Small helpers and the shared look for the interface, which is built in code.</summary>
public static partial class Ui
{
    // The look is a palette so the whole interface can be restyled in one place.
    public static UiPalette P { get; private set; } = UiPalette.All[0];

    public static Color Bg => P.Panel;
    public static Color BgLight => P.Button;
    public static Color Border => P.Border;
    public static Color Accent => P.Accent;
    public static Color Text => P.Text;
    public static Color Muted => P.Muted;
    public static Color Good => P.Good;
    public static Color Warn => P.Warn;
    public static Color Bad => P.Bad;
    /// <summary>Accent colour that reads as a heading on the panel background.</summary>
    public static Color Heading => P.Heading;

    private static Theme? _theme;

    public static Theme Theme => _theme ??= BuildTheme();

    public static void SetPalette(int index)
    {
        P = UiPalette.All[Mathf.Clamp(index, 0, UiPalette.All.Length - 1)];
        _theme = null;
    }

    public static StyleBoxFlat Box(Color bg, int radius = 6, int margin = 8, Color? border = null, int borderWidth = 1)
    {
        var box = new StyleBoxFlat { BgColor = bg };
        box.SetCornerRadiusAll(Math.Min(radius, P.Radius));
        box.SetContentMarginAll(margin);
        if (border is { } b)
        {
            box.BorderColor = b;
            box.SetBorderWidthAll(borderWidth);
        }
        return box;
    }

    /// <summary>A floating panel: window, dialog or dock.</summary>
    public static StyleBoxFlat PanelBox(int margin = 10, Color? border = null, int borderWidth = 1)
    {
        var box = Box(P.Panel, P.Radius, margin, border ?? P.Border, borderWidth);
        if (P.Shadow > 0)
        {
            box.ShadowColor = new Color(0.09f, 0.14f, 0.18f, 0.16f);
            box.ShadowSize = P.Shadow;
            box.ShadowOffset = new Vector2(0, 4);
        }
        box.AntiAliasing = true;
        return box;
    }

    /// <summary>The top and bottom bars.</summary>
    public static StyleBoxFlat BarBox(bool top)
    {
        var box = new StyleBoxFlat { BgColor = top ? P.TopBar : P.BottomBar };
        box.SetContentMarginAll(8);
        box.BorderColor = top ? P.TopBarEdge : P.Border;
        if (top) box.BorderWidthBottom = P.TopBarEdgeWidth;
        else box.BorderWidthTop = 1;
        return box;
    }

    private static StyleBoxFlat ButtonBox(Color bg, Color border, int width = 1)
    {
        var box = Box(bg, P.ButtonRadius, 7, border, width);
        box.SetCornerRadiusAll(P.ButtonRadius);
        box.ContentMarginLeft = box.ContentMarginRight = P.ButtonRadius > 10 ? 14 : 10;
        return box;
    }

    /// <summary>The button look for one state, with a wider left margin (used by catalogue cards).</summary>
    public static StyleBoxFlat ButtonStyle(string state, int leftMargin)
    {
        var box = state switch
        {
            "hover" => ButtonBox(P.ButtonHover, P.Accent),
            "pressed" or "hover_pressed" => ButtonBox(P.Accent, P.Accent),
            "disabled" => ButtonBox(new Color(P.Button, 0.55f), new Color(P.ButtonBorder, 0.5f)),
            _ => ButtonBox(P.Button, P.ButtonBorder)
        };
        box.ContentMarginLeft = leftMargin;
        return box;
    }

    private static ImageTexture CheckIcon(bool on)
    {
        const int n = 18;
        var img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        var edge = on ? P.Accent : P.Muted;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            bool border = x < 2 || y < 2 || x >= n - 2 || y >= n - 2;
            img.SetPixel(x, y, border ? edge : on ? P.Accent : P.Field);
        }
        if (on)
        {
            // A white tick.
            for (int i = 0; i < 4; i++) { img.SetPixel(4 + i, 9 + i, Colors.White); img.SetPixel(4 + i, 10 + i, Colors.White); }
            for (int i = 0; i < 7; i++) { img.SetPixel(7 + i, 12 - i, Colors.White); img.SetPixel(7 + i, 13 - i, Colors.White); }
        }
        return ImageTexture.CreateFromImage(img);
    }

    private static Font? _regular, _medium, _semiBold, _bold;

    /// <summary>Inter, the interface typeface (as in Blueprint Hospital 3D). Falls back to Godot's font for symbols Inter lacks.</summary>
    public static Font Regular => _regular ??= LoadFont("Inter-Regular");
    public static Font Medium => _medium ??= LoadFont("Inter-Medium");
    public static Font SemiBold => _semiBold ??= LoadFont("Inter-SemiBold");
    public static Font Bold => _bold ??= LoadFont("Inter-Bold");

    private static Font LoadFont(string name)
    {
        if (ResourceLoader.Exists($"res://Assets/Fonts/{name}.ttf") && ResourceLoader.Load<FontFile>($"res://Assets/Fonts/{name}.ttf") is { } file)
        {
            var font = (FontFile)file.Duplicate();
            font.Fallbacks = new Godot.Collections.Array<Font> { ThemeDB.FallbackFont };
            font.Hinting = TextServer.Hinting.Light;
            font.SubpixelPositioning = TextServer.SubpixelPositioning.Auto;
            font.Antialiasing = TextServer.FontAntialiasing.Gray;
            return font;
        }
        return ThemeDB.FallbackFont;
    }

    private static Theme BuildTheme()
    {
        var t = new Theme { DefaultFontSize = 14, DefaultFont = Regular };
        t.SetStylebox("panel", "PanelContainer", PanelBox());
        t.SetFont("font", "Button", SemiBold);
        t.SetFont("font", "OptionButton", Medium);
        t.SetFont("bold_font", "RichTextLabel", SemiBold);
        t.SetFont("normal_font", "RichTextLabel", Regular);
        foreach (string type in new[] { "Button", "OptionButton" })
        {
            t.SetStylebox("normal", type, ButtonBox(P.Button, P.ButtonBorder));
            t.SetStylebox("hover", type, ButtonBox(P.ButtonHover, P.Accent));
            t.SetStylebox("pressed", type, ButtonBox(P.Accent, P.Accent));
            t.SetStylebox("hover_pressed", type, ButtonBox(P.Accent.Lightened(0.1f), P.Accent));
            t.SetStylebox("disabled", type, ButtonBox(new Color(P.Button, 0.55f), new Color(P.ButtonBorder, 0.5f)));
            t.SetStylebox("focus", type, new StyleBoxEmpty());
            t.SetColor("font_color", type, P.ButtonText);
            t.SetColor("font_hover_color", type, P.ButtonText);
            t.SetColor("font_focus_color", type, P.ButtonText);
            t.SetColor("font_pressed_color", type, Colors.White);
            t.SetColor("font_hover_pressed_color", type, Colors.White);
            t.SetColor("font_disabled_color", type, new Color(P.Muted, 0.7f));
        }
        t.SetColor("font_color", "Label", P.Text);
        t.SetColor("default_color", "RichTextLabel", P.Text);
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            t.SetStylebox(state, "CheckBox", Box(new Color(0, 0, 0, 0), 0, 3));
        foreach (string color in new[] { "font_color", "font_pressed_color", "font_hover_color", "font_hover_pressed_color", "font_focus_color" })
            t.SetColor(color, "CheckBox", P.Text);
        t.SetIcon("checked", "CheckBox", CheckIcon(true));
        t.SetIcon("unchecked", "CheckBox", CheckIcon(false));
        t.SetStylebox("normal", "LineEdit", Box(P.Field, 4, 6, P.Border));
        t.SetStylebox("focus", "LineEdit", Box(P.Field, 4, 6, P.Accent, 2));
        t.SetColor("font_color", "LineEdit", P.Text);
        t.SetColor("caret_color", "LineEdit", P.Text);
        t.SetStylebox("panel", "ItemList", Box(P.Field, 4, 4, P.Border));
        t.SetStylebox("selected", "ItemList", Box(P.Accent, 3, 2));
        t.SetStylebox("selected_focus", "ItemList", Box(P.Accent, 3, 2));
        t.SetStylebox("hovered", "ItemList", Box(P.ButtonHover, 3, 2));
        t.SetStylebox("focus", "ItemList", new StyleBoxEmpty());
        t.SetColor("font_color", "ItemList", P.Text);
        t.SetColor("font_hovered_color", "ItemList", P.Text);
        t.SetColor("font_selected_color", "ItemList", Colors.White);
        t.SetColor("guide_color", "ItemList", new Color(P.Border, 0.5f));
        t.SetStylebox("panel", "Tree", Box(P.Field, 4, 4, P.Border));
        t.SetStylebox("focus", "Tree", new StyleBoxEmpty());
        t.SetStylebox("selected", "Tree", Box(P.Accent, 0, 2));
        t.SetStylebox("selected_focus", "Tree", Box(P.Accent, 0, 2));
        t.SetStylebox("hovered", "Tree", Box(P.ButtonHover, 0, 2));
        t.SetStylebox("title_button_normal", "Tree", Box(P.Button, 0, 4, P.Border));
        t.SetStylebox("title_button_hover", "Tree", Box(P.Button, 0, 4, P.Border));
        t.SetStylebox("title_button_pressed", "Tree", Box(P.Button, 0, 4, P.Border));
        t.SetColor("title_button_color", "Tree", P.Text);
        t.SetColor("font_color", "Tree", P.Text);
        t.SetColor("font_selected_color", "Tree", Colors.White);
        t.SetColor("guide_color", "Tree", new Color(P.Border, 0.6f));
        t.SetConstant("draw_guides", "Tree", 1);
        t.SetConstant("v_separation", "Tree", 6);
        t.SetConstant("item_margin", "Tree", 0);
        t.SetStylebox("panel", "PopupMenu", Box(P.Panel, 4, 6, P.Border));
        t.SetStylebox("hover", "PopupMenu", Box(P.Accent, 3, 2));
        t.SetColor("font_color", "PopupMenu", P.Text);
        t.SetColor("font_hover_color", "PopupMenu", Colors.White);
        t.SetStylebox("panel", "TooltipPanel", Box(P.Text, 4, 6));
        t.SetColor("font_color", "TooltipLabel", P.Panel);
        var line = new StyleBoxLine { Color = P.Border, Thickness = 1 };
        t.SetStylebox("separator", "HSeparator", line);
        t.SetStylebox("separator", "VSeparator", new StyleBoxLine { Color = P.TopBarSeparator, Thickness = 1, Vertical = true });
        var track = Box(P.Border, 4, 0);
        track.ContentMarginTop = track.ContentMarginBottom = 3;
        t.SetStylebox("slider", "HSlider", track);
        var filled = Box(P.Accent, 4, 0);
        filled.ContentMarginTop = filled.ContentMarginBottom = 3;
        t.SetStylebox("grabber_area", "HSlider", filled);
        t.SetStylebox("grabber_area_highlight", "HSlider", filled);
        var grabber = Box(new Color(P.Muted, 0.6f), 4, 0);
        grabber.ContentMarginLeft = grabber.ContentMarginRight = 4;
        grabber.ContentMarginTop = grabber.ContentMarginBottom = 4;
        foreach (string type in new[] { "VScrollBar", "HScrollBar" })
        {
            t.SetStylebox("scroll", type, Box(new Color(P.Border, 0.35f), 4, 4));
            t.SetStylebox("grabber", type, grabber);
            t.SetStylebox("grabber_highlight", type, grabber);
            t.SetStylebox("grabber_pressed", type, grabber);
        }
        return t;
    }

    public static Label Label(string text, int size = 14, Color? color = null, bool wrap = false)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        if (color is { } c) l.AddThemeColorOverride("font_color", c);
        if (wrap)
        {
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            l.CustomMinimumSize = new Vector2(120, 0);
        }
        return l;
    }

    public static Button Button(string text, Action onPressed, string tooltip = "")
    {
        var b = new Button { Text = text, TooltipText = tooltip, FocusMode = Control.FocusModeEnum.None };
        b.Pressed += onPressed;
        return b;
    }

    public static RichTextLabel Rich(int minHeight = 0)
    {
        var r = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = minHeight == 0, ScrollActive = minHeight != 0,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SelectionEnabled = false,
            CustomMinimumSize = new Vector2(0, minHeight)
        };
        if (minHeight != 0) r.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        return r;
    }

    public static VBoxContainer VBox(int separation = 6)
    {
        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", separation);
        return v;
    }

    public static HBoxContainer HBox(int separation = 6)
    {
        var h = new HBoxContainer();
        h.AddThemeConstantOverride("separation", separation);
        return h;
    }

    public static ScrollContainer Scroll(Control child, int minHeight = 0)
    {
        var s = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, minHeight)
        };
        child.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        s.AddChild(child);
        return s;
    }

    public static Control Spacer(bool expand = true, int min = 0) => new Control
    {
        SizeFlagsHorizontal = expand ? Control.SizeFlags.ExpandFill : Control.SizeFlags.Fill,
        CustomMinimumSize = new Vector2(min, 0), MouseFilter = Control.MouseFilterEnum.Ignore
    };

    public static void Clear(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    public static string Money(double amount) => amount < 0 ? $"-£{-amount:N0}" : $"£{amount:N0}";

    public static string Hex(Color c) => "#" + c.ToHtml(false);

    public static string Tick(bool ok) => ok ? $"[color={Hex(Good)}]✔[/color]" : $"[color={Hex(Bad)}]✘[/color]";

    /// <summary>A text progress bar for rich text, e.g. confidence percentages.</summary>
    public static string Bar(double fraction, Color color, int cells = 20)
    {
        int filled = (int)Math.Round(Math.Clamp(fraction, 0, 1) * cells);
        return $"[color={Hex(color)}]{new string('█', filled)}[/color][color={Hex(P.BarEmpty)}]{new string('█', cells - filled)}[/color]";
    }
}

/// <summary>A titled panel with a close button. Windows refresh themselves a few times a second while open.</summary>
public partial class GameWindow : PanelContainer
{
    protected readonly VBoxContainer Body = Ui.VBox(8);
    private readonly Label _title = new();

    public event Action? Closed;

    /// <summary>A panel with no standard header: the subclass draws its own (boards, lists, patient card).</summary>
    protected GameWindow(Vector2 minSize, int margin)
    {
        CustomMinimumSize = minSize;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", Ui.Card(margin));
        Body.SizeFlagsVertical = SizeFlags.ExpandFill;
        AddChild(Body);
    }

    public GameWindow(string title, Vector2 minSize)
    {
        CustomMinimumSize = minSize;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", Ui.Card(18));
        var outer = Ui.VBox(12);
        AddChild(outer);
        var bar = Ui.HBox(10);
        _title = Ui.Strong(title, 20);
        bar.AddChild(_title);
        bar.AddChild(Ui.Spacer());
        bar.AddChild(Ui.CloseButton(Close));
        outer.AddChild(bar);
        Body.SizeFlagsVertical = SizeFlags.ExpandFill;
        outer.AddChild(Body);
    }

    public string Title
    {
        get => _title.Text;
        set => _title.Text = value;
    }

    public void Close()
    {
        Closed?.Invoke();
        QueueFree();
    }

    /// <summary>Called by the HUD about twice a second while the window is open.</summary>
    public virtual void Refresh() { }
}

/// <summary>One complete interface style.</summary>
public sealed class UiPalette
{
    public string Name = "";
    public Color Panel, Button, ButtonHover, ButtonBorder, ButtonText, Border, Accent, Heading, Text, Muted, Field, BarEmpty;
    public Color Good = new("#1b8a3a"), Warn = new("#b26a00"), Bad = new("#c62828");
    public Color TopBar, TopBarText, TopBarMuted, TopBarEdge, TopBarSeparator, BottomBar;
    public Color TopGood = new("#1b8a3a"), TopWarn = new("#b26a00"), TopBad = new("#c62828");
    public int TopBarEdgeWidth = 1, Radius = 8, ButtonRadius = 5, Shadow = 8;
    /// <summary>The 3D project's layout: separate pills on the top bar, full-height rail, Inter type.</summary>
    public bool Modern;

    public static readonly UiPalette[] All =
    {
        // 0. Clinical Light (default): the Blueprint Hospital 3D look. White rounded cards, one clear blue, a slim
        // white top bar of separate pills, Inter type.
        new()
        {
            Name = "Clinical Light",
            Panel = new("#ffffff"), Button = new("#ffffff"), ButtonHover = new("#f2f5f8"), ButtonBorder = new("#d9e1e8"), ButtonText = new("#17232e"),
            Border = new("#d9e1e8"), Accent = new("#1f5fbf"), Heading = new("#17232e"), Text = new("#17232e"), Muted = new("#5b6b79"),
            Field = new("#ffffff"), BarEmpty = new("#dce3e9"),
            Good = new("#2e7d32"), Warn = new("#8a5300"), Bad = new("#c4373d"),
            TopBar = new("#ffffff"), TopBarText = new("#17232e"), TopBarMuted = new("#5b6b79"), TopBarEdge = new("#d9e1e8"), TopBarSeparator = new("#e6ecf1"),
            TopGood = new("#2e7d32"), TopWarn = new("#8a5300"), TopBad = new("#c4373d"),
            BottomBar = new("#ffffff"), TopBarEdgeWidth = 1, Radius = 14, ButtonRadius = 8, Shadow = 12, Modern = true
        },
        // 1. NHS Blue: white panels, a solid NHS-blue header, square and formal.
        new()
        {
            Name = "NHS Blue",
            Panel = new("#ffffff"), Button = new("#f0f4f5"), ButtonHover = new("#dfe9ef"), ButtonBorder = new("#aeb7bd"), ButtonText = new("#212b32"),
            Border = new("#d8dde0"), Accent = new("#005eb8"), Heading = new("#005eb8"), Text = new("#212b32"), Muted = new("#4c6272"),
            Field = new("#ffffff"), BarEmpty = new("#d8dde0"),
            TopBar = new("#005eb8"), TopBarText = new("#ffffff"), TopBarMuted = new("#c9def2"), TopBarEdge = new("#003087"), TopBarSeparator = new("#4d8fd0"),
            TopGood = new("#b8f5c4"), TopWarn = new("#ffe08a"), TopBad = new("#ffc2c2"),
            BottomBar = new("#f0f4f5"), TopBarEdgeWidth = 3, Radius = 4, ButtonRadius = 4, Shadow = 6
        },
        // 2. Soft Clinic: off-white with aqua-green accents, rounded and calm.
        new()
        {
            Name = "Soft Clinic",
            Panel = new("#fbfdfc"), Button = new("#eef6f4"), ButtonHover = new("#d9efea"), ButtonBorder = new("#bfdcd6"), ButtonText = new("#1f3b39"),
            Border = new("#d5e6e2"), Accent = new("#00a499"), Heading = new("#00857c"), Text = new("#1f3b39"), Muted = new("#5f7d7a"),
            Field = new("#ffffff"), BarEmpty = new("#d5e6e2"),
            TopBar = new("#ffffff"), TopBarText = new("#1f3b39"), TopBarMuted = new("#5f7d7a"), TopBarEdge = new("#00a499"), TopBarSeparator = new("#d5e6e2"),
            BottomBar = new("#ffffff"), TopBarEdgeWidth = 3, Radius = 12, ButtonRadius = 10, Shadow = 12
        },
        // 3. Modern Flat: pure white, charcoal text, one bright blue, pill buttons.
        new()
        {
            Name = "Modern Flat",
            Panel = new("#ffffff"), Button = new("#ffffff"), ButtonHover = new("#eef3ff"), ButtonBorder = new("#d0d5dd"), ButtonText = new("#1d2433"),
            Border = new("#e4e7ec"), Accent = new("#2f6fed"), Heading = new("#2f6fed"), Text = new("#1d2433"), Muted = new("#667085"),
            Field = new("#f7f8fa"), BarEmpty = new("#e4e7ec"),
            TopBar = new("#ffffff"), TopBarText = new("#1d2433"), TopBarMuted = new("#667085"), TopBarEdge = new("#e4e7ec"), TopBarSeparator = new("#e4e7ec"),
            BottomBar = new("#ffffff"), TopBarEdgeWidth = 1, Radius = 14, ButtonRadius = 18, Shadow = 16
        },
        // 4. Ward Chart: paper white, navy ink and NHS green, crisp corners like a printed chart.
        new()
        {
            Name = "Ward Chart",
            Panel = new("#fdfcf8"), Button = new("#f3f1ea"), ButtonHover = new("#e6efe6"), ButtonBorder = new("#9aa5b1"), ButtonText = new("#14284b"),
            Border = new("#c9cfd6"), Accent = new("#007f3b"), Heading = new("#14284b"), Text = new("#14284b"), Muted = new("#52607a"),
            Field = new("#ffffff"), BarEmpty = new("#d9d6cb"),
            TopBar = new("#14284b"), TopBarText = new("#ffffff"), TopBarMuted = new("#b9c4d8"), TopBarEdge = new("#007f3b"), TopBarSeparator = new("#3d5078"),
            TopGood = new("#9be7b0"), TopWarn = new("#ffd77a"), TopBad = new("#ffb3b3"),
            BottomBar = new("#f3f1ea"), TopBarEdgeWidth = 4, Radius = 2, ButtonRadius = 2, Shadow = 4
        }
    };
}
