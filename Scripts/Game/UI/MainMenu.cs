using System;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>Title screen and the in-game pause menu: new game, continue, save, load and quit.</summary>
public partial class MainMenu : CanvasLayer
{
    private Control _root = null!;
    private PanelContainer? _panel;
    private ColorRect _shade = null!;

    /// <summary>True while a menu covers the game, which holds the simulation still.</summary>
    public bool BlocksGame => _root.Visible;

    public override void _Ready()
    {
        Layer = 20;
        _root = new Control { Theme = Ui.Theme };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);
        _shade = new ColorRect { Color = new Color(0.88f, 0.92f, 0.95f, 0.82f) };
        _shade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(_shade);
    }

    public void HideAll()
    {
        _root.Visible = false;
    }

    private VBoxContainer Open(string title, string subtitle)
    {
        _root.Visible = true;
        _panel?.QueueFree();
        _panel = new PanelContainer { CustomMinimumSize = new Vector2(460, 0) };
        _panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center, Control.LayoutPresetMode.Minsize);
        _panel.GrowHorizontal = Control.GrowDirection.Both;
        _panel.GrowVertical = Control.GrowDirection.Both;
        _root.AddChild(_panel);
        var box = Ui.VBox(10);
        _panel.AddChild(box);
        var heading = Ui.Label(title, 30);
        heading.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(heading);
        if (subtitle != "")
        {
            var sub = Ui.Label(subtitle, 14, Ui.Muted, wrap: true);
            sub.HorizontalAlignment = HorizontalAlignment.Center;
            box.AddChild(sub);
        }
        box.AddChild(new HSeparator());
        return box;
    }

    private static Button Big(string text, Action action, bool enabled = true)
    {
        var b = Ui.Button(text, action);
        b.CustomMinimumSize = new Vector2(0, 44);
        b.AddThemeFontSizeOverride("font_size", 17);
        b.Disabled = !enabled;
        return b;
    }

    public void ShowMain()
    {
        var box = Open("Blueprint Hospital", "Build and run an NHS-style hospital, starting with A&E.");
        var saves = SaveFiles.List();
        box.AddChild(Big("Continue", () => Load(saves[0].Path, ShowMain), saves.Count > 0));
        box.AddChild(Big("New hospital", ShowNew));
        box.AddChild(Big("Load game", () => ShowLoad(ShowMain), saves.Count > 0));
        box.AddChild(Big("Quit", () => GetTree().Quit()));
    }

    public void ShowPause()
    {
        var box = Open("Paused", GameRoot.I.Sim?.State.HospitalName ?? "");
        box.AddChild(Big("Resume", HideAll));
        box.AddChild(Big("Save game", ShowSave));
        box.AddChild(Big("Load game", () => ShowLoad(ShowPause), SaveFiles.List().Count > 0));
        box.AddChild(Big("New hospital", ShowNew));
        box.AddChild(Big("Quit to title", () =>
        {
            GameRoot.I.EndSession();
            ShowMain();
        }));
        box.AddChild(Big("Quit to desktop", () => GetTree().Quit()));
    }

    private void ShowNew()
    {
        var box = Open("New hospital", "Choose a name for your hospital.");
        var name = new LineEdit { Text = "St Blueprint's Hospital", MaxLength = 40 };
        box.AddChild(name);
        box.AddChild(Big("Start", () => GameRoot.I.NewGame(name.Text.Trim() == "" ? "Blueprint Hospital" : name.Text.Trim())));
        box.AddChild(Big("Back", () => { if (GameRoot.I.Sim == null) ShowMain(); else ShowPause(); }));
    }

    private void ShowSave()
    {
        var box = Open("Save game", "Saving with an existing name replaces that save.");
        var name = new LineEdit { Text = GameRoot.I.Sim?.State.HospitalName ?? "Save", MaxLength = 40 };
        box.AddChild(name);
        box.AddChild(Big("Save", () =>
        {
            if (GameRoot.I.SaveGame(name.Text).Ok) HideAll();
        }));
        foreach (var slot in SaveFiles.List())
        {
            if (slot.Name == SaveFiles.AutosaveName) continue;
            var existing = slot;
            box.AddChild(Ui.Button($"Replace \"{slot.Name}\"  ({slot.Summary})", () =>
            {
                if (GameRoot.I.SaveGame(existing.Name).Ok) HideAll();
            }));
        }
        box.AddChild(Big("Back", ShowPause));
    }

    private void ShowLoad(Action back)
    {
        var box = Open("Load game", "");
        var list = Ui.VBox(6);
        foreach (var slot in SaveFiles.List())
        {
            var s = slot;
            list.AddChild(Ui.Button($"{slot.Name}\n{slot.Summary}", () => Load(s.Path, () => ShowLoad(back))));
        }
        box.AddChild(Ui.Scroll(list, 320));
        box.AddChild(Big("Back", back));
    }

    private void Load(string path, Action onFail)
    {
        var result = GameRoot.I.LoadGame(path);
        if (result.Ok) return;
        var box = Open("Could not load", result.Message);
        box.AddChild(Big("Back", onFail));
    }
}
