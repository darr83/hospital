using System;
using System.Linq;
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

    private VBoxContainer Open(string title, string subtitle, float width = 460)
    {
        _root.Visible = true;
        _panel?.QueueFree();
        _panel = new PanelContainer { CustomMinimumSize = new Vector2(width, 0) };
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
        box.AddChild(Big(saves.Count > 0 && saves[0].Summary is { } last ? $"Continue: {last.HospitalName}, {Sim.Core.SimulationClock.FormatTime(last.TimeSeconds)}" : "Continue",
            () => Load(saves[0].Path, ShowMain), saves.Count > 0));
        box.AddChild(Big("New hospital", ShowNew));
        box.AddChild(Big("Load game", () => ShowLoad(ShowMain), saves.Count > 0));
        box.AddChild(Big("Sound", () => ShowSound(ShowMain)));
        box.AddChild(Big("Quit", () => GetTree().Quit()));
    }

    public void ShowPause()
    {
        if (!_root.Visible) GameRoot.I.CaptureThumbnail();
        var box = Open("Paused", GameRoot.I.Sim?.State.HospitalName ?? "");
        box.AddChild(Big("Resume", HideAll));
        box.AddChild(Big("Save game", ShowSave));
        box.AddChild(Big("Load game", () => ShowLoad(ShowPause), SaveFiles.List().Count > 0));
        box.AddChild(Big("New hospital", ShowNew));
        box.AddChild(Big("Sound", () => ShowSound(ShowPause)));
        box.AddChild(Big("Quit to title", () => ConfirmQuit(() => { GameRoot.I.EndSession(); ShowMain(); })));
        box.AddChild(Big("Quit to desktop", () => ConfirmQuit(() => GetTree().Quit())));
    }

    /// <summary>Offers to save first when there is progress since the last save or autosave.</summary>
    private void ConfirmQuit(Action quit)
    {
        if (!GameRoot.I.HasUnsavedProgress) { quit(); return; }
        var sim = GameRoot.I.Sim!;
        var box = Open("Save before quitting?", $"Progress since {Sim.Core.SimulationClock.FormatTime(GameRoot.I.SavedAt)} has not been saved.");
        box.AddChild(Big("Save and quit", () => { if (GameRoot.I.SaveGame(sim.State.HospitalName).Ok) quit(); }));
        box.AddChild(Big("Quit without saving", quit));
        box.AddChild(Big("Cancel", ShowPause));
    }

    /// <summary>Volume sliders for the master output and each sound layer (saved in user://audio.cfg).</summary>
    private void ShowSound(Action back)
    {
        var box = Open("Sound", "Volume for each kind of sound.");
        void Row(string bus, string label)
        {
            var row = Ui.HBox(10);
            var name = Ui.Label(label, 15);
            name.CustomMinimumSize = new Vector2(150, 0);
            row.AddChild(name);
            var slider = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, Value = Audio.SoundManager.GetVolume(bus) * 100,
                CustomMinimumSize = new Vector2(220, 28), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var value = Ui.Label($"{slider.Value:0}%", 14, Ui.Muted);
            value.CustomMinimumSize = new Vector2(48, 0);
            slider.ValueChanged += v => { Audio.SoundManager.SetVolume(bus, (float)v / 100f); value.Text = $"{v:0}%"; };
            slider.DragEnded += _ => Audio.SoundManager.I?.Play("ui_click");
            row.AddChild(slider);
            row.AddChild(value);
            box.AddChild(row);
        }
        Row("Master", "Master");
        for (int i = 0; i < Audio.SoundManager.Buses.Length; i++) Row(Audio.SoundManager.Buses[i], Audio.SoundManager.BusLabels[i]);
        box.AddChild(Big("Back", back));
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
        var box = Open("Save game", "Saves are compressed and checked before they replace an older one; the previous version is kept as a backup.", 620);
        var name = new LineEdit { Text = GameRoot.I.Sim?.State.HospitalName ?? "Save", MaxLength = 40 };
        box.AddChild(name);
        box.AddChild(Big("Save", () => SaveAs(name.Text)));
        var list = Ui.VBox(6);
        foreach (var slot in SaveFiles.List().Where(x => !x.IsAutosave && !x.IsQuicksave))
        {
            var existing = slot;
            list.AddChild(Ui.Button($"Replace \"{slot.Name}\"\n{slot.Details}", () => SaveAs(existing.Name)));
        }
        if (list.GetChildCount() > 0) box.AddChild(Ui.Scroll(list, 300));
        box.AddChild(Big("Back", ShowPause));
    }

    /// <summary>Saves, asking first when that would replace an existing save.</summary>
    private void SaveAs(string name)
    {
        void Do() { if (GameRoot.I.SaveGame(name).Ok) HideAll(); else ShowSave(); }
        if (!SaveFiles.Exists(name)) { Do(); return; }
        var box = Open("Replace this save?", $"\"{SaveFiles.Sanitise(name)}\" already exists. Saving replaces it (the old one is kept as a backup).");
        box.AddChild(Big("Replace", Do));
        box.AddChild(Big("Cancel", ShowSave));
    }

    private void ShowLoad(Action back)
    {
        var saves = SaveFiles.List();
        var box = Open("Load game", saves.Count == 0 ? "No saves yet." : "Autosaves are made at midnight every game day (the last three are kept). F5 quicksaves and F9 quickloads.", 820);
        var list = Ui.VBox(8);
        foreach (var slot in saves) list.AddChild(SlotRow(slot, back));
        box.AddChild(Ui.Scroll(list, 460));
        box.AddChild(Big("Back", back));
    }

    private Control SlotRow(SaveSlot slot, Action back)
    {
        var row = Ui.HBox(10);
        var thumb = new TextureRect
        {
            CustomMinimumSize = new Vector2(176, 99), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered
        };
        if (slot.ThumbPath != "" && Image.LoadFromFile(slot.ThumbPath) is { } img && !img.IsEmpty())
            thumb.Texture = ImageTexture.CreateFromImage(img);
        row.AddChild(thumb);
        var text = Ui.VBox(2);
        text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        text.AddChild(Ui.Label(slot.Name, 17));
        text.AddChild(Ui.Label(slot.Details, 13, Ui.Muted, wrap: true));
        row.AddChild(text);
        var buttons = Ui.VBox(4);
        buttons.AddChild(Ui.Button("Load", () => Load(slot.Path, () => ShowLoad(back))));
        if (slot.HasBackup)
            buttons.AddChild(Ui.Button("Load backup", () => Load(slot.Path + ".bak", () => ShowLoad(back)), "The version saved before this one"));
        buttons.AddChild(Ui.Button("Delete", () =>
        {
            var box = Open("Delete this save?", $"\"{slot.Name}\" and its backup will be deleted. This cannot be undone.");
            box.AddChild(Big("Delete", () => { SaveFiles.Delete(slot.Name); ShowLoad(back); }));
            box.AddChild(Big("Cancel", () => ShowLoad(back)));
        }));
        row.AddChild(buttons);
        return row;
    }

    private void Load(string path, Action onFail)
    {
        var result = GameRoot.I.LoadGame(path);
        if (result.Ok) return;
        var box = Open("Could not load", result.Message);
        box.AddChild(Big("Back", onFail));
    }

    /// <summary>The load screen, for the screenshot harness.</summary>
    public void ShowLoadScreen() => ShowLoad(() => { if (GameRoot.I.Sim == null) ShowMain(); else ShowPause(); });
}
