using System;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>Small helpers and the shared look for the interface, which is built in code.</summary>
public static class Ui
{
    public static readonly Color Bg = new("#162029");
    public static readonly Color BgLight = new("#22303d");
    public static readonly Color Border = new("#3a4b5c");
    public static readonly Color Accent = new("#005eb8"); // NHS blue
    public static readonly Color Text = new("#e8eef3");
    public static readonly Color Muted = new("#9fb0bf");
    public static readonly Color Good = new("#5ec26a");
    public static readonly Color Warn = new("#f0b429");
    public static readonly Color Bad = new("#ef5350");

    private static Theme? _theme;

    public static Theme Theme => _theme ??= BuildTheme();

    public static StyleBoxFlat Box(Color bg, int radius = 6, int margin = 8, Color? border = null, int borderWidth = 1)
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

    private static Theme BuildTheme()
    {
        var t = new Theme { DefaultFontSize = 14 };
        t.SetStylebox("panel", "PanelContainer", Box(new Color(Bg, 0.96f), 8, 10, Border));
        t.SetStylebox("normal", "Button", Box(BgLight, 5, 7, Border));
        t.SetStylebox("hover", "Button", Box(BgLight.Lightened(0.12f), 5, 7, Accent.Lightened(0.3f)));
        t.SetStylebox("pressed", "Button", Box(Accent, 5, 7, Accent.Lightened(0.3f)));
        t.SetStylebox("disabled", "Button", Box(new Color(BgLight, 0.5f), 5, 7, new Color(Border, 0.5f)));
        t.SetStylebox("focus", "Button", new StyleBoxEmpty());
        t.SetColor("font_color", "Button", Text);
        t.SetColor("font_disabled_color", "Button", new Color(Muted, 0.6f));
        t.SetColor("font_color", "Label", Text);
        t.SetColor("default_color", "RichTextLabel", Text);
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            t.SetStylebox(state, "CheckBox", Box(new Color(0, 0, 0, 0), 0, 3));
        t.SetColor("font_color", "CheckBox", Text);
        t.SetColor("font_pressed_color", "CheckBox", Text);
        t.SetColor("font_hover_color", "CheckBox", Text);
        t.SetColor("font_hover_pressed_color", "CheckBox", Text);
        t.SetStylebox("normal", "LineEdit", Box(new Color("#0e151c"), 4, 6, Border));
        t.SetStylebox("panel", "ItemList", Box(new Color("#0e151c"), 4, 4, Border));
        t.SetStylebox("selected", "ItemList", Box(Accent, 3, 2));
        t.SetStylebox("selected_focus", "ItemList", Box(Accent, 3, 2));
        t.SetStylebox("focus", "ItemList", new StyleBoxEmpty());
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
        return $"[color={Hex(color)}]{new string('█', filled)}[/color][color=#33414f]{new string('█', cells - filled)}[/color]";
    }
}

/// <summary>A titled panel with a close button. Windows refresh themselves a few times a second while open.</summary>
public partial class GameWindow : PanelContainer
{
    protected readonly VBoxContainer Body = Ui.VBox(8);
    private readonly Label _title;

    public event Action? Closed;

    public GameWindow(string title, Vector2 minSize)
    {
        CustomMinimumSize = minSize;
        MouseFilter = MouseFilterEnum.Stop;
        var outer = Ui.VBox(8);
        AddChild(outer);
        var bar = Ui.HBox();
        _title = Ui.Label(title, 17);
        bar.AddChild(_title);
        bar.AddChild(Ui.Spacer());
        var close = Ui.Button("✕", Close, "Close (Esc)");
        close.CustomMinimumSize = new Vector2(30, 0);
        bar.AddChild(close);
        outer.AddChild(bar);
        outer.AddChild(new HSeparator());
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
