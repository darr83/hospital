using System;
using System.Linq;
using BlueprintHospital.Game.Audio;
using BlueprintHospital.Game.Dev;
using BlueprintHospital.Game.UI;
using BlueprintHospital.Game.World;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using Godot;

namespace BlueprintHospital.Game;

/// <summary>
/// Entry point of the game scene. Loads the data files, owns the running simulation and creates the world and UI
/// nodes for it. Game rules live in the simulation (Scripts/Sim); this class only wires things together.
/// </summary>
public partial class GameRoot : Node
{
    public const int Tile = 32;

    public static GameRoot I { get; private set; } = null!;

    public GameDatabase Db { get; private set; } = null!;
    public Simulation? Sim { get; private set; }

    public CameraController Camera { get; private set; } = null!;
    public MapRenderer? Map { get; private set; }
    public AgentLayer? Agents { get; private set; }
    public ToolController? Tools { get; private set; }
    public Hud? Hud { get; private set; }
    public MainMenu Menu { get; private set; } = null!;

    private Node2D? _world;

    public override void _Ready()
    {
        I = this;
        try
        {
            Db = GameDatabase.Load(new GodotDataSource());
        }
        catch (DataValidationException e)
        {
            ShowFatal("The game data files have problems:\n\n" + string.Join("\n", e.Problems));
            return;
        }

        foreach (string arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--theme=") && int.TryParse(arg["--theme=".Length..], out int theme))
                Ui.SetPalette(theme - 1);
            else if (arg.StartsWith("--walls=") && int.TryParse(arg["--walls=".Length..], out int walls))
                World.MapRenderer.WallStyle = walls;

        Camera = new CameraController();
        AddChild(Camera);
        AddChild(new SoundManager { Name = "Sound" });
        Menu = new MainMenu();
        AddChild(Menu);
        Menu.ShowMain();

        foreach (string arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--shots="))
                AddChild(new ScreenshotHarness(arg["--shots=".Length..]));
            else if (arg.StartsWith("--mockup="))
                AddChild(new ScreenshotHarness(arg["--mockup=".Length..], mockup: true));
            else if (arg.StartsWith("--art="))
                AddChild(new ScreenshotHarness(arg["--art=".Length..], art: true));
            else if (arg.StartsWith("--wallshots="))
                AddChild(new ScreenshotHarness(arg["--wallshots=".Length..], walls: true));
            else if (arg.StartsWith("--uishots="))
                AddChild(new ScreenshotHarness(arg["--uishots=".Length..], ui: true));
            else if (arg.StartsWith("--perf="))
                AddChild(new ScreenshotHarness(arg["--perf=".Length..], perf: true));
    }

    public override void _Process(double delta)
    {
        if (Sim == null || Menu.BlocksGame) return;
        Sim.Advance(delta);
    }

    // ---------------------------------------------------------------- sessions

    public void NewGame(string hospitalName)
    {
        ulong seed = (ulong)DateTime.UtcNow.Ticks;
        StartSession(Simulation.NewGame(Db, seed, hospitalName));
        Hud!.Alert("Welcome. Start with a corridor from the road, then build the A&E rooms listed under Departments.", AlertLevel.Info);
    }

    public (bool Ok, string Message) LoadGame(string path)
    {
        var (state, message) = SaveFiles.Read(path, Db);
        if (state == null) return (false, message);
        StartSession(Simulation.FromState(Db, state));
        Hud!.Alert($"Loaded {state.HospitalName}, {SimulationClock.FormatTime(state.TimeSeconds)}", AlertLevel.Info);
        return (true, message);
    }

    /// <summary>Game time of the last save or load, to warn before quitting with unsaved progress.</summary>
    public long SavedAt { get; private set; }
    public bool HasUnsavedProgress => Sim != null && Sim.State.TimeSeconds - SavedAt >= 60 * 60;

    /// <summary>The last frame drawn without a menu over it, for save thumbnails.</summary>
    private Image? _thumbnail;

    /// <summary>Captures the screen as it is now (call before a menu covers it).</summary>
    public void CaptureThumbnail()
    {
        var img = GetViewport().GetTexture().GetImage();
        if (img == null || img.IsEmpty()) return;
        img.Resize(352, 198, Image.Interpolation.Bilinear);
        _thumbnail = img;
    }

    public (bool Ok, string Message) SaveGame(string name)
    {
        if (Sim == null) return (false, "No game is running");
        if (!Menu.BlocksGame) CaptureThumbnail();
        var result = SaveFiles.Write(name, Sim, _thumbnail);
        if (result.Ok) SavedAt = Sim.State.TimeSeconds;
        Hud?.Alert(result.Message, result.Ok ? AlertLevel.Info : AlertLevel.Problem);
        return result;
    }

    private void Autosave(Simulation sim)
    {
        if (sim != Sim) return;
        if (!Menu.BlocksGame) CaptureThumbnail();
        var result = SaveFiles.Autosave(sim, _thumbnail);
        if (result.Ok) SavedAt = sim.State.TimeSeconds;
        else Hud?.Alert("Autosave failed: " + result.Message, AlertLevel.Problem);
    }

    public void StartSession(Simulation sim)
    {
        EndSession();
        Sim = sim;
        sim.SpeedIndex = 1;

        _world = new Node2D { Name = "World" };
        AddChild(_world);
        Map = new MapRenderer(sim);
        _world.AddChild(Map);
        Agents = new AgentLayer(sim);
        _world.AddChild(Agents);
        Tools = new ToolController(sim);
        _world.AddChild(Tools);
        Hud = new Hud(sim);
        AddChild(Hud);

        Camera.Configure(sim.Db.Settings.MapWidth * Tile, sim.Db.Settings.MapHeight * Tile);
        var focus = sim.State.Rooms.Count > 0
            ? new Vector2((float)sim.State.Rooms.Average(r => r.X + r.W / 2.0), (float)sim.State.Rooms.Average(r => r.Y + r.H / 2.0))
            : new Vector2(sim.SiteEntrance.X, sim.SiteEntrance.Y - 12);
        Camera.Position = focus * Tile;
        Camera.Zoom = Vector2.One;

        SavedAt = sim.State.TimeSeconds;
        _thumbnail = null;
        sim.Events.Subscribe<DayRolledEvent>(_ => Autosave(sim));
        SoundManager.I?.Bind(sim);
        Menu.HideAll();
    }

    public void EndSession()
    {
        SoundManager.I?.Unbind();
        _world?.QueueFree();
        Hud?.QueueFree();
        _world = null;
        Hud = null;
        Map = null;
        Agents = null;
        Tools = null;
        Sim = null;
    }

    private void ShowFatal(string text)
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, Control.LayoutPresetMode.Minsize, 40);
        layer.AddChild(label);
        GD.PrintErr(text);
    }
}
