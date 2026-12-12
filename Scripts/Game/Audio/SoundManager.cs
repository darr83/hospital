using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.Audio;

/// <summary>
/// All game audio. Sounds are listed in Audio/sounds.json and live in Audio/Sfx (made with Tools/generate_sounds.py).
/// Four layers, each on its own bus with a volume slider:
///  - Ambience: hospital day/night bed and outdoor air, faded by the clock and the camera zoom.
///  - Rooms: looping sounds from the busiest rooms near the camera (monitors, ventilators, café, building works).
///  - Effects: positional one-shots from simulation events and from life in rooms (sirens, coughs, phones, doors).
///  - Interface: clicks, alerts, unlocks.
/// A missing sound file is simply silent, so the game runs before the sounds are generated.
/// </summary>
public partial class SoundManager : Node
{
    public static SoundManager? I { get; private set; }

    public static readonly string[] Buses = { "Ambience", "Rooms", "Sfx", "Ui" };
    public static readonly string[] BusLabels = { "Ambience", "Hospital sounds", "Effects", "Interface" };
    private const string SettingsPath = "user://audio.cfg";
    private const int Tile = GameRoot.Tile;

    private sealed class SoundDef
    {
        public string Id = "";
        public string Bus = "Sfx";
        public bool Loop;
        public float VolumeDb;
        public readonly List<AudioStream> Streams = new();
    }

    private readonly Dictionary<string, SoundDef> _defs = new();
    private readonly Dictionary<string, double> _lastPlayed = new();
    private readonly RandomNumberGenerator _rng = new();
    private double _now;
    private readonly bool _log = OS.GetCmdlineUserArgs().Contains("--sound-log");

    private AudioStreamPlayer _ambDay = null!, _ambNight = null!, _ambOutdoor = null!;
    private readonly List<AudioStreamPlayer2D> _oneShots = new();
    private readonly List<AudioStreamPlayer> _uiPlayers = new();

    private sealed class Emitter
    {
        public AudioStreamPlayer2D Player = null!;
        public string Key = "";
        public string SoundId = "";
        public float BaseDb;
        public float Gain;      // 0..1, faded
        public bool Wanted;
    }
    private readonly List<Emitter> _emitters = new();
    private const int MaxEmitters = 8;

    private Simulation? _sim;
    private int _roomCount, _furnitureCount, _foundationCount, _doorCount, _staffCount, _speed = -1;
    private readonly Dictionary<int, RoomStatus> _roomStatus = new();
    private bool _menuWasOpen;
    private double _roomScan, _lifeTick, _nextPa = 120;
    private readonly Dictionary<int, int> _patientsInRoom = new();

    public override void _Ready()
    {
        I = this;
        ProcessMode = ProcessModeEnum.Always;
        _rng.Randomize();
        EnsureBuses();
        LoadSettings();
        LoadSounds();

        _ambDay = MakeAmbience("amb_day");
        _ambNight = MakeAmbience("amb_night");
        _ambOutdoor = MakeAmbience("amb_outdoor");
        for (int i = 0; i < 14; i++)
        {
            var p = new AudioStreamPlayer2D { MaxDistance = 1500, Attenuation = 1.6f, PanningStrength = 0.8f };
            AddChild(p);
            _oneShots.Add(p);
        }
        for (int i = 0; i < 5; i++)
        {
            var p = new AudioStreamPlayer { Bus = "Ui" };
            AddChild(p);
            _uiPlayers.Add(p);
        }
        for (int i = 0; i < MaxEmitters; i++)
        {
            var p = new AudioStreamPlayer2D { Bus = "Rooms", MaxDistance = 1300, Attenuation = 1.4f, PanningStrength = 0.7f };
            AddChild(p);
            _emitters.Add(new Emitter { Player = p });
        }

        GetTree().NodeAdded += OnNodeAdded;
    }

    public override void _ExitTree()
    {
        if (I == this) I = null;
    }

    // ---------------------------------------------------------------- loading

    private static void EnsureBuses()
    {
        foreach (string name in Buses)
        {
            if (AudioServer.GetBusIndex(name) >= 0) continue;
            AudioServer.AddBus();
            int idx = AudioServer.BusCount - 1;
            AudioServer.SetBusName(idx, name);
            AudioServer.SetBusSend(idx, "Master");
        }
    }

    private void LoadSounds()
    {
        const string manifest = "res://Audio/sounds.json";
        if (!FileAccess.FileExists(manifest)) return;
        using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(manifest));
        int loaded = 0;
        foreach (var s in doc.RootElement.GetProperty("sounds").EnumerateArray())
        {
            var def = new SoundDef
            {
                Id = s.GetProperty("id").GetString()!,
                Bus = s.TryGetProperty("bus", out var b) ? b.GetString()! : "Sfx",
                Loop = s.TryGetProperty("loop", out var l) && l.GetBoolean(),
                VolumeDb = s.TryGetProperty("volumeDb", out var v) ? v.GetSingle() : 0,
            };
            int variants = s.TryGetProperty("variants", out var n) ? n.GetInt32() : 1;
            var names = variants == 1 ? new[] { def.Id } : Enumerable.Range(1, variants).Select(i => $"{def.Id}_{i}").ToArray();
            foreach (string name in names)
                if (LoadStream($"res://Audio/Sfx/{name}.mp3", def.Loop) is { } stream) def.Streams.Add(stream);
            loaded += def.Streams.Count;
            _defs[def.Id] = def;
        }
        GD.Print($"Sound: {loaded} sound files loaded for {_defs.Count} sounds");
    }

    private static AudioStream? LoadStream(string path, bool loop)
    {
        AudioStream? stream = null;
        if (ResourceLoader.Exists(path)) stream = ResourceLoader.Load<AudioStream>(path);
        else if (FileAccess.FileExists(path)) stream = new AudioStreamMP3 { Data = FileAccess.GetFileAsBytes(path) };
        if (stream is AudioStreamMP3 mp3) mp3.Loop = loop;
        return stream;
    }

    public bool Has(string id) => _defs.TryGetValue(id, out var d) && d.Streams.Count > 0;

    private AudioStream? Pick(SoundDef def) => def.Streams.Count == 0 ? null : def.Streams[_rng.RandiRange(0, def.Streams.Count - 1)];

    private AudioStreamPlayer MakeAmbience(string id)
    {
        var p = new AudioStreamPlayer { Bus = "Ambience", VolumeDb = -80 };
        AddChild(p);
        if (_defs.TryGetValue(id, out var def) && Pick(def) is { } s) p.Stream = s;
        return p;
    }

    // ---------------------------------------------------------------- settings

    /// <summary>Volume 0..1 for "Master" or one of <see cref="Buses"/>.</summary>
    public static float GetVolume(string bus)
    {
        int idx = AudioServer.GetBusIndex(bus);
        if (idx < 0 || AudioServer.IsBusMute(idx)) return 0;
        return Mathf.Clamp(Mathf.DbToLinear(AudioServer.GetBusVolumeDb(idx)), 0, 1);
    }

    public static void SetVolume(string bus, float linear, bool save = true)
    {
        int idx = AudioServer.GetBusIndex(bus);
        if (idx < 0) return;
        linear = Mathf.Clamp(linear, 0, 1);
        AudioServer.SetBusMute(idx, linear <= 0.001f);
        AudioServer.SetBusVolumeDb(idx, Mathf.LinearToDb(Mathf.Max(linear, 0.001f)));
        if (save) SaveSettings();
    }

    private static void LoadSettings()
    {
        var cfg = new ConfigFile();
        bool ok = cfg.Load(SettingsPath) == Error.Ok;
        SetVolume("Master", ok ? (float)cfg.GetValue("volume", "Master", 0.8f) : 0.8f, false);
        foreach (string bus in Buses) SetVolume(bus, ok ? (float)cfg.GetValue("volume", bus, 0.8f) : 0.8f, false);
    }

    private static void SaveSettings()
    {
        var cfg = new ConfigFile();
        cfg.SetValue("volume", "Master", GetVolume("Master"));
        foreach (string bus in Buses) cfg.SetValue("volume", bus, GetVolume(bus));
        cfg.Save(SettingsPath);
    }

    // ---------------------------------------------------------------- playing

    /// <summary>Plays a non-positional sound (interface sounds, or effects that belong to the player's action).</summary>
    public void Play(string id, float extraDb = 0, float minGap = 0.05f)
    {
        if (!_defs.TryGetValue(id, out var def) || Pick(def) is not { } stream || !Ready(id, minGap)) return;
        var p = _uiPlayers.FirstOrDefault(x => !x.Playing) ?? _uiPlayers[0];
        p.Stream = stream;
        p.Bus = def.Bus;
        p.VolumeDb = def.VolumeDb + extraDb;
        p.PitchScale = def.Bus == "Ui" ? 1 : _rng.RandfRange(0.96f, 1.04f);
        p.Play();
        if (_log) GD.Print($"[sound] {id}");
    }

    /// <summary>Plays a sound at a tile position on the map, panned and faded by the camera.</summary>
    public void PlayAt(string id, Vector2 tile, float extraDb = 0, float minGap = 0.3f)
    {
        if (!_defs.TryGetValue(id, out var def) || Pick(def) is not { } stream) return;
        Vector2 world = tile * Tile;
        if (!NearView(world, 0.6f) || !Ready(id, minGap)) return;
        var p = _oneShots.FirstOrDefault(x => !x.Playing) ?? _oneShots.OrderBy(x => x.GetPlaybackPosition()).Last();
        p.Stream = stream;
        p.Bus = def.Bus;
        p.GlobalPosition = world;
        p.VolumeDb = def.VolumeDb + extraDb + ZoomDb();
        p.PitchScale = _rng.RandfRange(0.94f, 1.06f);
        p.Play();
        if (_log) GD.Print($"[sound] {id} at {tile.X:0},{tile.Y:0}");
    }

    private bool Ready(string key, float minGap)
    {
        if (_lastPlayed.TryGetValue(key, out double t) && _now - t < minGap) return false;
        _lastPlayed[key] = _now;
        return true;
    }

    private float Zoom => GameRoot.I?.Camera?.Zoom.X ?? 1;

    /// <summary>2D audio is heard in screen space, so zooming out would bring everything close; this keeps a wide view calm.</summary>
    private float ZoomDb() => Zoom >= 1 ? 0 : 20 * MathF.Log10(Mathf.Max(Zoom, 0.2f)) * 0.9f;

    private Rect2 ViewRect(float margin)
    {
        var cam = GameRoot.I?.Camera;
        if (cam == null) return new Rect2();
        Vector2 size = GetViewport().GetVisibleRect().Size / cam.Zoom;
        Vector2 centre = cam.GetScreenCenterPosition();
        return new Rect2(centre - size * (0.5f + margin), size * (1 + 2 * margin));
    }

    private bool NearView(Vector2 world, float margin) => ViewRect(margin).HasPoint(world);

    // ---------------------------------------------------------------- session

    public void Bind(Simulation sim)
    {
        _sim = sim;
        _roomCount = sim.State.Rooms.Count;
        _furnitureCount = sim.State.Furniture.Count;
        _foundationCount = sim.State.Foundations.Count;
        _doorCount = sim.State.Doors.Count;
        _staffCount = sim.State.Staff.Count;
        _speed = sim.SpeedIndex;
        _roomStatus.Clear();
        foreach (var r in sim.State.Rooms) _roomStatus[r.Id] = r.Status;

        sim.Events.Subscribe<GridChangedEvent>(_ => { if (sim == _sim) OnGridChanged(); });
        sim.Events.Subscribe<RoomStatusChangedEvent>(e => { if (sim == _sim) OnRoomStatus(e.RoomId); });
        sim.Events.Subscribe<PatientArrivedEvent>(e => { if (sim == _sim) OnPatientArrived(e.PatientId); });
        sim.Events.Subscribe<PatientMedicalEvent>(e => { if (sim == _sim) OnMedical(e); });
        sim.Events.Subscribe<BodyRemovedEvent>(e => { if (sim == _sim) PlayAt("body_bell", new Vector2(e.X, e.Y), 0, 2); });
        sim.Events.Subscribe<DepartmentUnlockedEvent>(_ => { if (sim == _sim) Play("ui_unlock", 0, 1); });
        sim.Events.Subscribe<DayRolledEvent>(_ => { if (sim == _sim) Play("ui_newday", 0, 5); });
        sim.Events.Subscribe<AlertEvent>(e => { if (sim == _sim) OnAlert(e.Level); });
        sim.Events.Subscribe<StaffChangedEvent>(_ =>
        {
            if (sim != _sim) return;
            if (sim.State.Staff.Count > _staffCount) Play("ui_hire", 0, 0.3f);
            _staffCount = sim.State.Staff.Count;
        });
    }

    public void Unbind()
    {
        _sim = null;
        foreach (var e in _emitters) { e.Player.Stop(); e.Key = ""; e.Gain = 0; }
        foreach (var p in _oneShots) p.Stop();
    }

    private void OnGridChanged()
    {
        var st = _sim!.State;
        if (st.Rooms.Count > _roomCount || st.Foundations.Count > _foundationCount) Play("build_place", 0, 0.15f);
        else if (st.Rooms.Count < _roomCount || st.Foundations.Count < _foundationCount) Play("demolish", 0, 0.3f);
        else if (st.Furniture.Count > _furnitureCount || st.Doors.Count > _doorCount) Play("furniture_place", 0, 0.08f);
        else if (st.Furniture.Count < _furnitureCount || st.Doors.Count < _doorCount) Play("demolish", -6, 0.3f);
        _roomCount = st.Rooms.Count;
        _furnitureCount = st.Furniture.Count;
        _foundationCount = st.Foundations.Count;
        _doorCount = st.Doors.Count;
        foreach (var r in st.Rooms) _roomStatus.TryAdd(r.Id, r.Status);
    }

    private void OnRoomStatus(int roomId)
    {
        var room = _sim!.RoomById(roomId);
        if (room == null) return;
        bool wasBuilding = _roomStatus.TryGetValue(roomId, out var old) && old == RoomStatus.UnderConstruction;
        _roomStatus[roomId] = room.Status;
        if (wasBuilding && room.Status != RoomStatus.UnderConstruction)
            PlayAt("build_done", new Vector2(room.X + room.W / 2f, room.Y + room.H / 2f), 0, 0.5f);
    }

    private void OnPatientArrived(int id)
    {
        var p = _sim!.PatientById(id);
        if (p == null) return;
        var pos = new Vector2(p.X, p.Y);
        if (p.IsBaby) PlayAt("baby_cry", pos, 0, 3);
        else if (p.ArrivalSource == ArrivalSource.Ambulance)
        {
            // The siren is heard from anywhere on site (an ambulance is coming in), the doors only up close.
            if (Ready("ambulance_siren_gate", 25)) Play("ambulance_siren", NearView(pos * Tile, 0.2f) ? 0 : -8);
            GetTree().CreateTimer(4.5).Timeout += () => { if (_sim != null) PlayAt("ambulance_doors", pos, 0, 3); };
        }
    }

    private void OnMedical(PatientMedicalEvent e)
    {
        var p = _sim!.PatientById(e.PatientId);
        if (p == null) return;
        var pos = new Vector2(p.X, p.Y);
        switch (e.Kind)
        {
            case MedicalEventKind.PatientDied:
                PlayAt("flatline", pos, 0, 2);
                break;
            case MedicalEventKind.ConditionBandChanged when e.Detail == "1":
                PlayAt("monitor_alarm", pos, 0, 4);
                break;
            case MedicalEventKind.TreatmentStarted when e.Detail.Contains("resus", StringComparison.OrdinalIgnoreCase)
                                                    || e.Detail.Contains("defib", StringComparison.OrdinalIgnoreCase):
                PlayAt("defib", pos, 0, 4);
                break;
        }
    }

    private void OnAlert(AlertLevel level)
    {
        switch (level)
        {
            case AlertLevel.Problem: Play("ui_alert_problem", 0, 2.5f); break;
            case AlertLevel.Warning: Play("ui_alert_warning", 0, 2.5f); break;
            default: Play("ui_alert_info", -2, 4); break;
        }
    }

    /// <summary>A door leaf has started to open (called by the door layer).</summary>
    public void DoorOpened(Vector2 tile, bool exterior)
    {
        if (Zoom < 0.55f) return;   // too far out to hear doors
        PlayAt(exterior ? "door_slide" : "door_swing", tile, 0, 0.4f);
    }

    private void OnNodeAdded(Node node)
    {
        // Nodes can be re-added when moved between parents, so connect each button only once.
        if (node is BaseButton button and not OptionButton && !button.HasMeta("bh_click"))
        {
            button.SetMeta("bh_click", true);
            button.Pressed += () => Play("ui_click", 0, 0.04f);
        }
    }

    // ---------------------------------------------------------------- per frame

    public override void _Process(double delta)
    {
        _now += delta;
        float dt = (float)delta;
        var root = GameRoot.I;
        bool menuOpen = root?.Menu?.BlocksGame ?? true;
        if (menuOpen != _menuWasOpen && _sim != null) Play(menuOpen ? "ui_open" : "ui_close", 0, 0.1f);
        _menuWasOpen = menuOpen;

        UpdateAmbience(dt, menuOpen);
        if (_sim == null) { FadeEmitters(dt, true); return; }

        if (_sim.SpeedIndex != _speed)
        {
            if (_speed >= 0) Play("ui_speed", 0, 0.05f);
            _speed = _sim.SpeedIndex;
        }

        bool still = menuOpen || _sim.Paused;
        _roomScan -= delta;
        if (_roomScan <= 0)
        {
            _roomScan = 0.4;
            ScanRooms(still);
        }
        FadeEmitters(dt, false);

        _lifeTick -= delta;
        if (_lifeTick <= 0 && !still)
        {
            _lifeTick = 1.0;
            RoomLife();
        }
        _nextPa -= still ? 0 : delta;
        if (_nextPa <= 0)
        {
            _nextPa = _rng.RandfRange(150, 330);
            int hour = _sim.Clock.Hour;
            if (hour >= 7 && hour < 22) Play("pa_chime", -2);
        }
    }

    private float _dayMix = 1, _outdoorMix, _ambGain;

    private void UpdateAmbience(float dt, bool menuOpen)
    {
        bool inGame = _sim != null;
        float hour = inGame ? _sim!.Clock.Hour + _sim.Clock.Minute / 60f : 12;
        // Day bed from 07:00 to 21:00 with an hour's fade either side.
        float day = hour < 6 || hour > 22 ? 0 : hour < 7 ? hour - 6 : hour > 21 ? 22 - hour : 1;
        float z = Zoom;
        float outdoor = inGame ? Mathf.Clamp((0.7f - z) / 0.45f, 0, 1) * 0.85f + 0.15f : 0;
        float target = inGame ? (menuOpen ? 0.45f : 1) : 0;
        float k = 1 - MathF.Exp(-2f * dt);
        _dayMix = Mathf.Lerp(_dayMix, day, k);
        _outdoorMix = Mathf.Lerp(_outdoorMix, outdoor, k);
        _ambGain = Mathf.Lerp(_ambGain, target, k);
        float inside = 1 - _outdoorMix * 0.7f;
        SetLoop(_ambDay, "amb_day", _ambGain * _dayMix * inside);
        SetLoop(_ambNight, "amb_night", _ambGain * (1 - _dayMix) * inside);
        SetLoop(_ambOutdoor, "amb_outdoor", _ambGain * _outdoorMix);
    }

    private void SetLoop(AudioStreamPlayer p, string id, float gain)
    {
        if (p.Stream == null || !_defs.TryGetValue(id, out var def)) return;
        if (gain < 0.01f) { if (p.Playing) p.Stop(); return; }
        p.VolumeDb = def.VolumeDb + Mathf.LinearToDb(gain);
        if (!p.Playing) p.Play(_rng.RandfRange(0, (float)p.Stream.GetLength() * 0.9f));
    }

    // ---------------------------------------------------------------- rooms

    private readonly List<(string Key, string Sound, Vector2 World, float Score)> _candidates = new();

    private void CountPatients()
    {
        _patientsInRoom.Clear();
        var grid = _sim!.Grid;
        foreach (var p in _sim.State.Patients)
        {
            int rid = grid.RoomIdAt((int)p.X, (int)p.Y);
            if (rid != 0) _patientsInRoom[rid] = _patientsInRoom.GetValueOrDefault(rid) + 1;
        }
    }

    private int PatientsIn(Room r) => _patientsInRoom.GetValueOrDefault(r.Id);

    private string Function(Room r) => _sim!.Db.Rooms.TryGetValue(r.DefId, out var d) ? d.Function ?? "" : "";

    /// <summary>Which looping sound a room makes right now, if any.</summary>
    private string? RoomLoop(Room r)
    {
        if (r.Status == RoomStatus.UnderConstruction) return "loop_construction";
        int n = PatientsIn(r);
        return Function(r) switch
        {
            "cafe" => n > 0 || _sim!.Clock.Hour is >= 8 and < 18 ? "loop_cafe" : null,
            "waiting" or "op_waiting" => n >= 2 ? "loop_waiting" : null,
            "icu" or "hdu" => n > 0 ? "loop_ventilator" : null,
            "treatment" when r.DefId is "ae_resus" or "ae_majors" => n > 0 ? "loop_monitor" : null,
            "recovery" or "side_room" or "ward" when r.DefId is not ("mh_ward" or "mat_postnatal") => n > 0 ? "loop_monitor" : null,
            "mri" => n > 0 ? "loop_mri" : null,
            "theatre" or "cath_lab" => n > 0 ? "loop_theatre" : null,
            "nicu" => n > 0 ? "loop_nicu" : null,
            _ => null,
        };
    }

    private void ScanRooms(bool still)
    {
        CountPatients();
        _candidates.Clear();
        if (!still && Zoom >= 0.3f)
        {
            var view = ViewRect(0.25f);
            Vector2 centre = view.GetCenter();
            foreach (var r in _sim!.State.Rooms)
            {
                var rect = new Rect2(r.X * Tile, r.Y * Tile, r.W * Tile, r.H * Tile);
                if (!view.Intersects(rect)) continue;
                if (RoomLoop(r) is not { } sound || !Has(sound)) continue;
                Vector2 world = rect.GetCenter();
                _candidates.Add(($"{r.Id}:{sound}", sound, world, world.DistanceTo(centre)));
            }
        }

        // Keep at most one of each sound type per few emitters so a row of Majors cubicles doesn't stack 8 monitors.
        var chosen = new List<(string Key, string Sound, Vector2 World, float Score)>();
        var perSound = new Dictionary<string, int>();
        foreach (var c in _candidates.OrderBy(c => c.Score))
        {
            int count = perSound.GetValueOrDefault(c.Sound);
            if (count >= 2 || chosen.Count >= MaxEmitters) continue;
            perSound[c.Sound] = count + 1;
            chosen.Add(c);
        }

        foreach (var e in _emitters) e.Wanted = false;
        foreach (var c in chosen)
        {
            var e = _emitters.FirstOrDefault(x => x.Key == c.Key);
            if (e == null)
            {
                e = _emitters.Where(x => x.Gain <= 0.01f && !chosen.Any(cc => cc.Key == x.Key)).FirstOrDefault();
                if (e == null) continue;
                var def = _defs[c.Sound];
                e.Key = c.Key;
                e.SoundId = c.Sound;
                e.BaseDb = def.VolumeDb;
                e.Player.Stream = Pick(def);
                e.Player.GlobalPosition = c.World;
                e.Player.VolumeDb = -60;
                e.Player.Play(_rng.RandfRange(0, (float)e.Player.Stream!.GetLength() * 0.9f));
                if (_log) GD.Print($"[sound] room loop {c.Key}");
            }
            e.Player.GlobalPosition = c.World;
            e.Wanted = true;
        }
    }

    private void FadeEmitters(float dt, bool all)
    {
        float zoomDb = ZoomDb();
        foreach (var e in _emitters)
        {
            if (e.Key == "") continue;
            bool wanted = e.Wanted && !all;
            e.Gain = Mathf.MoveToward(e.Gain, wanted ? 1 : 0, dt * (wanted ? 1.2f : 1.8f));
            if (e.Gain <= 0.001f && !wanted)
            {
                e.Player.Stop();
                e.Key = "";
                continue;
            }
            e.Player.VolumeDb = e.BaseDb + zoomDb + Mathf.LinearToDb(Mathf.Max(e.Gain, 0.001f));
        }
    }

    /// <summary>Little sounds of people using rooms near the camera, rolled once a real second.</summary>
    private void RoomLife()
    {
        if (Zoom < 0.4f) return;
        var view = ViewRect(0.1f);
        int played = 0;
        foreach (var r in _sim!.State.Rooms)
        {
            if (played >= 2) break;
            if (r.Status == RoomStatus.UnderConstruction) continue;
            var rect = new Rect2(r.X * Tile, r.Y * Tile, r.W * Tile, r.H * Tile);
            if (!view.Intersects(rect)) continue;
            int n = PatientsIn(r);
            var spot = new Vector2(r.X + _rng.RandfRange(0.5f, r.W - 0.5f), r.Y + _rng.RandfRange(0.5f, r.H - 0.5f));
            string? sound = Function(r) switch
            {
                "waiting" or "op_waiting" when n > 0 => Roll(0.012f * Mathf.Min(n, 10)) ? (Roll(0.2f) ? "sneeze" : "cough") : null,
                "reception" or "op_reception" or "pharmacy_counter" => Roll(0.012f) ? "phone_ring" : Roll(0.01f) ? "printer" : null,
                "triage" or "treatment" or "clinic" when n > 0 => Roll(0.01f) ? "hand_wash" : Roll(0.006f) ? "cough" : null,
                "xray" when n > 0 => Roll(0.12f) ? "xray" : null,
                "ct" when n > 0 => Roll(0.08f) ? "ct_scan" : null,
                "toilet" or "ward_bathroom" when n > 0 => Roll(0.05f) ? (Roll(0.5f) ? "toilet_flush" : "hand_wash") : null,
                "staff_room" or "cafe" => Roll(0.008f) ? "vending" : null,
                "delivery" or "nicu" when n > 0 => Roll(0.03f) ? "baby_cry" : null,
                "ward" when r.DefId == "mat_postnatal" && n > 0 => Roll(0.02f) ? "baby_cry" : null,
                "treatment" when r.DefId == "ae_resus" && n > 0 => Roll(0.015f) ? "monitor_alarm" : null,
                "corridor" when n > 0 => Roll(0.004f * Mathf.Min(n, 5)) ? "trolley" : null,
                _ => null,
            };
            if (sound != null && Has(sound))
            {
                PlayAt(sound, spot, sound is "baby_cry" or "monitor_alarm" ? -4 : 0, 1.2f);
                played++;
            }
        }
    }

    private bool Roll(float chance) => _rng.Randf() < chance;
}
