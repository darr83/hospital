using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BlueprintHospital.Game.UI;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Dev;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.Dev;

/// <summary>
/// Development aid, never part of normal play. Started with "-- --shots=FOLDER" it walks through each
/// feature using the same commands as the player, saves a picture of each stage and quits.
/// </summary>
public partial class ScreenshotHarness : Node
{
    private readonly string _folder;
    private int _count;

    private readonly bool _mockup;

    private readonly bool _art;
    private readonly bool _perf;
    private readonly bool _walls;
    private readonly bool _ui;

    public ScreenshotHarness(string folder, bool mockup = false, bool art = false, bool perf = false, bool walls = false, bool ui = false)
    {
        _ui = ui;
        _walls = walls;
        _perf = perf;
        _folder = folder;
        _mockup = mockup;
        _art = art;
    }

    public override void _Ready() => _ = Run();

    private async Task Frames(int n = 3)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    /// <summary>Waits until the map has finished painting itself, so a picture never catches it half done.</summary>
    private async Task Settle()
    {
        await Frames(4);
        for (int i = 0; i < 600 && GameRoot.I.Map is { Busy: true }; i++) await Frames(1);
        await Frames(2);
    }

    private async Task Shot(string name)
    {
        await Settle();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(_folder);
        string path = System.IO.Path.Combine(_folder, $"{++_count:00}_{name}.png");
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print("shot ", path);
    }

    /// <summary>Screen position of a point given in tiles, through the current camera.</summary>
    private Vector2 Screen(float tileX, float tileY) =>
        GetViewport().GetCanvasTransform() * (new Vector2(tileX, tileY) * GameRoot.Tile);

    /// <summary>Feeds a real mouse event through Godot's input system, exactly as the player's mouse would.</summary>
    private async Task Mouse(Vector2 screen, bool? press = null)
    {
        GetViewport().WarpMouse(screen);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = screen, GlobalPosition = screen });
        await Frames(3);
        if (press is not { } down) return;
        Input.ParseInputEvent(new InputEventMouseButton
        {
            Position = screen, GlobalPosition = screen, ButtonIndex = MouseButton.Left, Pressed = down,
            ButtonMask = down ? MouseButtonMask.Left : 0
        });
        await Frames(2);
    }

    private static Button? FindButton(Node node, string text)
    {
        if (node is Button b && (b.Text == text || b.HasMeta("label") && (string)b.GetMeta("label") == text) && b.IsVisibleInTree()) return b;
        foreach (var child in node.GetChildren())
            if (FindButton(child, text) is { } found) return found;
        return null;
    }

    /// <summary>Clicks an on-screen button by its label with the real mouse.</summary>
    private async Task Click(string text, Node? root = null)
    {
        var button = FindButton(root ?? GameRoot.I.Hud!, text);
        if (button == null) { GD.Print("input check: no button called ", text); return; }
        var centre = button.GetGlobalRect().GetCenter();
        await Mouse(centre, true);
        await Mouse(centre, false);
        await Frames(4);
        if (_ui) await Mouse(new Vector2(800, 880));
    }

    private async Task Run()
    {
        try
        {
            if (_ui) await UiShots();
            else if (_walls) await WallShots();
            else if (_perf) await PerfRun();
            else if (_art) await ArtTour();
            else if (_mockup) await Mockup();
            else await Scenario();
        }
        catch (Exception e)
        {
            GD.PrintErr("Screenshot run failed: ", e);
        }
        GetTree().Quit();
    }

    /// <summary>
    /// Art review: builds the whole demo hospital, then saves a close-up of every department with the
    /// interface hidden, and a catalogue sheet of every furniture item. Started with "-- --art=FOLDER".
    /// </summary>
    private async Task ArtTour()
    {
        var sim = await FullDemo();
        var root = GameRoot.I;
        sim.RunMinutes(5 * 60);
        root.Hud!.Visible = false;
        await Frames(20);

        var view = GetViewport().GetVisibleRect().Size;
        root.Camera.CentreOn(78, 110);
        root.Camera.Zoom = new Vector2(0.42f, 0.42f);
        await Shot("art_whole_site");
        root.Camera.CentreOn(sim.SiteEntrance.X - 4, sim.SiteEntrance.Y - 7);
        root.Camera.Zoom = new Vector2(1.6f, 1.6f);
        await Shot("art_entrance_and_road");

        foreach (var group in sim.State.Rooms.Where(r => sim.Db.Rooms[r.DefId].Kind != "corridor")
                     .GroupBy(r => sim.Db.Rooms[r.DefId].DepartmentId).OrderBy(g => g.Key))
        {
            // Big departments are split into halves along their longer side so items stay readable.
            var rooms = group.OrderBy(r => r.X + r.Y * 0.01f).ToList();
            int parts = rooms.Count > 5 ? 2 : 1;
            for (int part = 0; part < parts; part++)
            {
                var slice = rooms.Skip(part * rooms.Count / parts).Take((rooms.Count + parts - 1) / parts).ToList();
                float x0 = slice.Min(r => r.X) - 1.5f, y0 = slice.Min(r => r.Y) - 1.5f;
                float x1 = slice.Max(r => r.X + r.W) + 1.5f, y1 = slice.Max(r => r.Y + r.H) + 1.5f;
                float zoom = Math.Clamp(Math.Min(view.X / ((x1 - x0) * GameRoot.Tile), view.Y / ((y1 - y0) * GameRoot.Tile)), 1.2f, 3.2f);
                root.Camera.CentreOn((x0 + x1) / 2, (y0 + y1) / 2);
                root.Camera.Zoom = new Vector2(zoom, zoom);
                await Frames(6);
                await Shot("art_" + group.Key + (parts > 1 ? "_" + (part + 1) : ""));
            }
        }

        var sheet = new FurnitureSheet(root.Db);
        root.AddChild(sheet);
        for (int page = 0; page < sheet.Pages; page++)
        {
            root.Camera.CentreOn(sheet.PageCentre(page).X, sheet.PageCentre(page).Y);
            root.Camera.Zoom = new Vector2(4.06f, 4.06f);
            await Frames(6);
            await Shot("art_catalogue_" + (page + 1));
        }
    }

    /// <summary>Two representative screens for comparing interface styles.</summary>

    /// <summary>
    /// Speed check: builds the whole demo hospital and times scrolling, zooming and layout changes.
    /// Started with "-- --perf=FOLDER"; the timings are printed to the log.
    /// </summary>
    private async Task PerfRun()
    {
        var sim = await FullDemo();
        var root = GameRoot.I;
        sim.RunMinutes(5 * 60);
        sim.SpeedIndex = 1;
        var started = System.Diagnostics.Stopwatch.StartNew();
        await Settle();
        GD.Print($"perf: map painted in {started.Elapsed.TotalMilliseconds:0} ms");
        await Frames(30);
        GD.Print($"perf: rooms {sim.State.Rooms.Count} furniture {sim.State.Furniture.Count} patients {sim.State.Patients.Count} staff {sim.State.Staff.Count(s => s.OnSite)}");

        async Task<(double Avg, double Max)> Measure(int frames, Action<int> each)
        {
            double total = 0, max = 0;
            for (int i = 0; i < frames; i++)
            {
                each(i);
                ulong t0 = Time.GetTicksUsec();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                double ms = (Time.GetTicksUsec() - t0) / 1000.0;
                total += ms;
                max = Math.Max(max, ms);
            }
            return (total / frames, max);
        }
        void Report(string what, (double Avg, double Max) t) => GD.Print($"perf: {what}: avg {t.Avg:0.0} ms, worst {t.Max:0.0} ms, script {Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000:0.0} ms, draw calls {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)}, primitives {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame)}, objects {Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame)}");

        foreach (float zoom in new[] { 1f, 0.42f })
        {
            root.Camera.Zoom = new Vector2(zoom, zoom);
            root.Camera.CentreOn(60, 110);
            await Frames(10);
            Report($"still, zoom {zoom}", await Measure(60, _ => { }));
            Report($"panning, zoom {zoom}", await Measure(90, i => root.Camera.CentreOn(60 + i * 0.4f, 110 - i * 0.15f)));
        }
        root.Camera.Zoom = Vector2.One;
        root.Camera.CentreOn(78, 110);
        await Frames(10);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        sim.RebuildLayout();
        GD.Print($"perf: layout rebuild in the simulation: {watch.Elapsed.TotalMilliseconds:0.0} ms");
        Report("frames after a layout change", await Measure(4, _ => { }));
        Report("layout change every frame", await Measure(20, _ => sim.RebuildLayout()));
        var item = sim.State.Furniture[0];
        item.Rotation = (item.Rotation + 1) & 3;
        sim.RebuildLayout();
        Report("frames after turning one item", await Measure(6, _ => { }));
        root.Camera.Zoom = new Vector2(0.42f, 0.42f);
        await Shot("perf_whole");
        root.Camera.Zoom = new Vector2(3, 3);
        await Shot("perf_close");
        await Shot("perf_view");
    }

    private async Task<Simulation> FullDemo()
    {
        var root = GameRoot.I;
        await Frames();
        root.StartSession(Simulation.NewGame(root.Db, 2026, "St Blueprint's Hospital"));
        var sim = root.Sim!;
        sim.SpeedIndex = 0;
        DemoHospital.Build(sim); DemoHospital.Staff(sim);
        DemoHospital.BuildShared(sim); DemoHospital.StaffShared(sim);
        DemoHospital.BuildDiagnostics(sim); DemoHospital.StaffDiagnostics(sim);
        DemoHospital.BuildInpatient(sim); DemoHospital.StaffInpatient(sim);
        DemoHospital.BuildSurgery(sim); DemoHospital.StaffSurgery(sim);
        DemoHospital.BuildDaySurgery(sim); DemoHospital.StaffDaySurgery(sim);
        DemoHospital.BuildOutpatients(sim); DemoHospital.StaffOutpatients(sim);
        DemoHospital.BuildSpecialities(sim); DemoHospital.StaffSpecialities(sim);
        DemoHospital.BuildSpecialities2(sim); DemoHospital.StaffSpecialities2(sim);
        DemoHospital.BuildSpecialities3(sim); DemoHospital.StaffSpecialities3(sim);
        return sim;
    }

    /// <summary>
    /// The interface in the Blueprint Hospital 3D style: top bar, rail, the three boards, the Patients and Staff
    /// lists, the patient card's tabs, the ticker and Build mode. Started with "-- --uishots=FOLDER" (about 2 min).
    /// </summary>
    private async Task UiShots()
    {
        var sim = await FullDemo();
        var root = GameRoot.I;
        var hud = root.Hud!;
        sim.RunMinutes(9 * 60 + 30);
        hud.SetMode(false);
        sim.SpeedIndex = 0;
        root.Camera.CentreOn(80, 126);
        root.Camera.Zoom = new Vector2(1.3f, 1.3f);
        await Frames(20);

        await Click("Hospital");
        await Frames(10);
        await Shot("ui_ae_board");
        hud.ShowBoards(BoardPanel.Board.Inpatients);
        await Frames(10);
        await Shot("ui_inpatients_board");
        hud.ShowBoards(BoardPanel.Board.Clinics);
        await Frames(10);
        await Shot("ui_clinics_board");

        await Click("Patients");
        await Frames(10);
        await Shot("ui_patients_list");
        var patient = sim.State.Patients.Where(p => p.ObsDone && p.Examined && p.AdmittedAt == 0 && p.DiagnosisIllnessId == "" && p.TestResults.Count > 0)
            .OrderBy(p => p.TriageCategory).FirstOrDefault()
            ?? sim.State.Patients.Where(p => p.ObsDone && p.Examined && p.AdmittedAt == 0)
            .OrderByDescending(p => p.TestResults.Count + p.KnownSymptoms.Count).FirstOrDefault()
            ?? sim.State.Patients.FirstOrDefault(p => p.ObsDone) ?? sim.State.Patients.First();
        hud.ShowPatient(patient.Id);
        await Frames(10);
        await Shot("ui_patient_overview");
        foreach (var page in new[] { PatientCard.Page.Obs, PatientCard.Page.Tests, PatientCard.Page.Treatment, PatientCard.Page.History })
        {
            if (FindCard() is { } card) card.ShowPage(page);
            await Frames(8);
            await Shot($"ui_patient_{page.ToString().ToLowerInvariant()}");
        }
        var inpatient = sim.State.Patients.FirstOrDefault(p => p.AdmittedAt > 0 && p.State == PatientState.OnWard);
        if (inpatient != null)
        {
            hud.ShowPatient(inpatient.Id);
            if (FindCard() is { } card) card.ShowPage(PatientCard.Page.Overview);
            await Frames(8);
            await Shot("ui_patient_inpatient");
        }
        hud.CloseRight();
        await Click("Staff");
        await Frames(10);
        await Shot("ui_staff_list");
        hud.CloseLeftPanel();

        // The ticker's drop-down of the latest events.
        hud.Alert("Ambulance arriving: 68-year-old with chest pain", AlertLevel.Warning);
        await Frames(4);
        var ticker = FindTicker(hud);
        if (ticker != null) await Mouse(ticker.GetGlobalRect().GetCenter());
        await Frames(10);
        await Shot("ui_ticker");
        await Mouse(new Vector2(800, 600));

        await Click("Finances");
        await Frames(10);
        await Shot("ui_finance_window");
        hud.CloseWindow();
        await Click("Build");
        hud.SelectBuildTool("dept:ae");
        await Frames(10);
        await Shot("ui_build_mode");
    }

    private PatientCard? FindCard() => FindNode<PatientCard>(GameRoot.I.Hud!);

    private static T? FindNode<T>(Node node) where T : Node
    {
        if (node is T t) return t;
        foreach (var child in node.GetChildren())
            if (FindNode<T>(child) is { } found) return found;
        return null;
    }

    private static Control? FindTicker(Node node)
    {
        if (node is PanelContainer p && p.MouseDefaultCursorShape == Control.CursorShape.PointingHand && p.SizeFlagsHorizontal == Control.SizeFlags.ExpandFill) return p;
        foreach (var child in node.GetChildren())
            if (FindTicker(child) is { } found) return found;
        return null;
    }

    /// <summary>Close-ups of walls, windows and doors in the wall style chosen with "--walls=N", for comparing styles.</summary>
    private async Task WallShots()
    {
        var root = GameRoot.I;
        await Frames();
        root.StartSession(Simulation.NewGame(root.Db, 2026, "St Blueprint's Hospital"));
        var sim = root.Sim!;
        sim.SpeedIndex = 0;
        DemoHospital.Build(sim);
        DemoHospital.Staff(sim);
        sim.RunMinutes(6 * 60);
        root.Hud!.Visible = false;
        sim.SpeedIndex = 1;
        foreach (var (name, x, y, zoom) in new[] { ("close", 86f, 126f, 2.4f), ("rooms", 70f, 129f, 1.5f), ("whole", 78f, 129f, 0.9f) })
        {
            root.Camera.CentreOn(x, y);
            root.Camera.Zoom = new Vector2(zoom, zoom);
            await Frames(50);
            await Shot($"walls{World.MapRenderer.WallStyle}_{name}");
        }
    }

    private async Task Mockup()
    {
        var root = GameRoot.I;
        await Frames();
        root.StartSession(Simulation.NewGame(root.Db, 2026, "St Blueprint's Hospital"));
        var sim = root.Sim!;
        sim.SpeedIndex = 0;
        var hud = root.Hud!;
        DemoHospital.Build(sim);
        sim.RunMinutes(200);
        DemoHospital.Staff(sim);
        sim.RunMinutes(6 * 60);
        root.Camera.CentreOn(78, 129);
        root.Camera.Zoom = new Vector2(0.95f, 0.95f);
        hud.ShowBuildPanel();
        hud.ShowRoom(sim.State.Rooms.First(r => r.DefId == "ae_resus").Id);
        hud.Alert("Megan Brown has been waiting longer than her priority allows", AlertLevel.Warning);
        hud.Alert("A&E Reception built for £17,120", AlertLevel.Info);
        await Frames(40);
        await Shot("game");
        hud.CloseLeft();
        hud.CloseRight();
        var patient = sim.State.Patients
            .OrderByDescending(p => p.TestResults.Count * 10 + p.Differential.Count + (p.DiagnosisIllnessId == "" ? 5 : 0)).First();
        hud.ShowPatient(patient.Id);
        await Frames(40);
        await Shot("patients");
    }

    private async Task Scenario()
    {
        var root = GameRoot.I;
        await Frames();
        await Shot("title_screen");

        // ---- Phase 1: the empty plot, clock and speed controls.
        root.StartSession(Simulation.NewGame(root.Db, 2026, "St Blueprint's Hospital"));
        var sim = root.Sim!;
        sim.SpeedIndex = 0;
        var hud = root.Hud!;
        var tools = root.Tools!;
        root.Camera.CentreOn(75, 138);
        root.Camera.Zoom = new Vector2(0.85f, 0.85f);
        await Shot("phase1_empty_plot");
        root.Camera.Zoom = new Vector2(0.2f, 0.2f);
        root.Camera.CentreOn(75, 75);
        await Shot("phase1_whole_plot_zoomed_out");

        // ---- Phase 2: building.
        root.Camera.CentreOn(82, 129);
        root.Camera.Zoom = new Vector2(0.95f, 0.95f);
        sim.Construction.BuildRoom("corridor", new TileRect(55, 128, 46, 2), "standard", false);
        hud.Alert("Corridor built", AlertLevel.Info);
        // Drag a room out with the mouse, as the player does.
        tools.StartBuildRoom("ae_reception");
        await Frames(4);
        await Mouse(Screen(60.5f, 122.5f), true);
        await Mouse(Screen(63.5f, 125.5f));
        await Mouse(Screen(65.5f, 127.5f));
        await Shot("phase2_drag_preview");
        await Mouse(Screen(65.5f, 127.5f), false);
        GD.Print("input check: drag opened the confirm dialog = ", hud.DialogOpen);
        await Shot("phase2_confirm_build_dialog");
        hud.CloseDialog();
        tools.Cancel();
        // A drag that is not allowed (overlapping the corridor) shows why.
        tools.StartBuildRoom("ae_triage");
        await Frames(4);
        await Mouse(Screen(70.5f, 126.5f), true);
        await Mouse(Screen(72.5f, 128.5f));
        await Shot("phase2_invalid_drag_reason");
        await Mouse(Screen(72.5f, 128.5f), false);
        GD.Print("input check: invalid drag opened a dialog = ", hud.DialogOpen);
        tools.Cancel();

        foreach (string line in DemoHospital.Build(sim).Where(l => l.Contains("FAILED") && !l.StartsWith("corridor"))) GD.Print("demo: ", line);
        await Shot("phase2_rooms_under_construction");

        sim.RunMinutes(200);
        var triage = sim.State.Rooms.First(r => r.DefId == "ae_triage");
        hud.ShowRoom(triage.Id);
        await Frames(30);
        await Shot("phase2_built_and_room_checklist");

        hud.CloseRight();

        // The floating bar: Build mode trays and Play mode screens, clicked with the real mouse.
        root.Camera.CentreOn(78, 124);
        await Click("Build");
        await Click("Foundations");
        GD.Print("input check: bar Foundations -> tool=", hud.BuildTool);
        await Click($"Foundation slab\ndrag any size\n£{sim.Db.Settings.FoundationCostPerTile:N0}/m²");
        GD.Print("input check: slab card started tool = ", tools.Mode);
        long slabsBefore = sim.State.Foundations.Count;
        await Mouse(Screen(63.5f, 115.5f), true);
        await Mouse(Screen(71.5f, 119.5f));
        await Shot("bar_foundations_drag");
        await Mouse(Screen(71.5f, 119.5f), false);
        GD.Print("input check: foundations ", slabsBefore, " -> ", sim.State.Foundations.Count);
        await Click("A&E");
        GD.Print("input check: bar A&E -> mode build=", hud.BuildMode, " tool=", hud.BuildTool);
        await Shot("bar_build_mode_rooms");
        await Click("Triage\nmin 3 × 3 m\n£2,000 + £480/m²");
        GD.Print("input check: room card started tool = ", tools.Mode);
        await Mouse(Screen(65.5f, 116.5f), true);
        await Mouse(Screen(68.5f, 119.5f));
        await Shot("bar_room_on_foundation_preview");
        await Mouse(Screen(68.5f, 119.5f), false);
        hud.CloseDialog();
        await Click($"Locked ({sim.Db.Departments.Values.Count(d => !sim.Departments.IsUnlocked(d.Id))})");
        await Shot("bar_locked_departments");
        await Click("Furniture");
        await Click("Beds");
        GD.Print("input check: bar Furniture -> tool=", hud.BuildTool);
        await Shot("bar_build_mode_furniture");
        await Click("Play");
        GD.Print("input check: bar Play -> mode build=", hud.BuildMode);
        await Click("Finance");
        await Shot("bar_play_mode");
        hud.CloseWindow();

        // Doors, furniture and selection through real mouse clicks.
        int doorsBefore = sim.State.Doors.Count;
        tools.StartDoor();
        await Frames(4);
        var someDoor = sim.State.Doors[0];
        var doorPoint = someDoor.Dir == EdgeDir.Horizontal ? Screen(someDoor.X + 0.5f, someDoor.Y) : Screen(someDoor.X, someDoor.Y + 0.5f);
        await Mouse(doorPoint, true);
        await Mouse(doorPoint, false);
        int doorsAfterRemove = sim.State.Doors.Count;
        await Mouse(doorPoint, true);
        await Mouse(doorPoint, false);
        GD.Print("input check: doors ", doorsBefore, " -> ", doorsAfterRemove, " -> ", sim.State.Doors.Count);
        int furnitureBefore = sim.State.Furniture.Count;
        tools.StartPlaceFurniture("plant", "standard");
        await Frames(4);
        await Mouse(Screen(70.5f, 123.5f), true);
        await Mouse(Screen(70.5f, 123.5f), false);
        GD.Print("input check: furniture ", furnitureBefore, " -> ", sim.State.Furniture.Count);
        tools.StartPlaceFurniture("trolley_bed", "advanced");
        await Frames(4);
        await Mouse(Screen(84.5f, 124.5f));
        await Shot("phase2_placing_furniture");
        await Mouse(Screen(57.5f, 125.5f));
        await Shot("phase2_furniture_not_allowed_reason");
        tools.Cancel();
        await Frames(4);
        await Mouse(Screen(90.5f, 124.5f), true);
        await Mouse(Screen(90.5f, 124.5f), false);
        await Frames(4);
        await Shot("phase2_click_selects_room");
        hud.CloseRight();

        var majors = sim.State.Rooms.First(r => r.DefId == "ae_majors");
        tools.StartResize(majors.Id);
        await Shot("phase2_resize_tool");
        tools.Cancel();
        var bed = sim.State.Furniture.First(f => f.RoomId == majors.Id && sim.Db.Furniture[f.DefId].Category == "Beds");
        hud.ShowFurniture(bed.Id);
        await Frames(30);
        await Shot("phase2_furniture_item_panel");
        hud.CloseRight();

        // ---- Phase 3: staff, patients and money.
        hud.ShowStaffWindow();
        await Shot("phase3_hire_staff");
        DemoHospital.Staff(sim);
        hud.ShowStaffMember(sim.State.Staff.First(s => s.RoleId == "doctor").Id);
        await Frames(30);
        await Shot("phase3_staff_roster");
        hud.CloseWindow();

        sim.RunMinutes(6 * 60);
        root.Camera.CentreOn(78, 129);
        await Frames(30);
        await Shot("phase3_ae_running");
        foreach (var (name, x, y) in new[] { ("art_closeup_triage_resus", 86f, 126f), ("art_closeup_minors_waiting", 67f, 129f) })
        {
            root.Camera.CentreOn(x, y);
            root.Camera.Zoom = new Vector2(2.4f, 2.4f);
            await Frames(20);
            await Shot(name);
        }
        root.Camera.CentreOn(78, 129);
        root.Camera.Zoom = Vector2.One;

        // ---- Phase 4: shifts, fatigue and morale.
        var porter = sim.State.Staff.First(s => s.RoleId == "porter" && s.Shift == "day");
        porter.LastPayDecisionDay = -100;
        for (int i = 0; i < 20 && porter.PayRiseRequested <= 0; i++)
        {
            porter.Morale = 30;
            sim.Morale.EndOfDay();
        }
        hud.ShowStaffMember(porter.Id);
        await Frames(30);
        await Shot("phase4_pay_rise_request");
        double oldPay = porter.Salary;
        await Click("Accept");
        GD.Print("input check: Accept pay rise -> request cleared=", porter.PayRiseRequested <= 0, ", salary ", oldPay, " -> ", porter.Salary);
        var tired = sim.State.Staff.Where(s => s.RoleId == "doctor" && s.OnSite).OrderByDescending(s => s.Fatigue).First();
        hud.ShowStaffMember(tired.Id);
        await Frames(30);
        await Shot("phase4_staff_fatigue_morale");
        var floorNurse = sim.State.Staff.First(s => s.RoleId == "nurse" && s.Shift == "day" && s.RoomId == 0);
        hud.ShowStaffMember(floorNurse.Id);
        await Frames(10);
        await Click("Night 20:00");
        GD.Print("input check: Night shift button -> shift=", floorNurse.Shift, ", duty=", floorNurse.Duty);
        await Click("Day 08:00");
        GD.Print("input check: Day shift button -> shift=", floorNurse.Shift);
        var cover = new StaffWindow(sim);
        hud.OpenWindow(cover);
        cover.ShowCover();
        await Frames(30);
        await Shot("phase4_shift_cover");
        hud.CloseWindow();
        while (!(sim.Clock.Hour == 0 && sim.Clock.Minute >= 20)) sim.RunMinutes(10);
        root.Camera.CentreOn(84, 127);
        root.Camera.Zoom = new Vector2(1.3f, 1.3f);
        await Frames(30);
        await Shot("phase4_night_shift");
        root.Camera.Zoom = Vector2.One;

        var interesting = sim.State.Patients
            .OrderByDescending(p => p.TestResults.Count * 10 + p.Differential.Count + (p.DiagnosisIllnessId == "" ? 5 : 0)).FirstOrDefault();
        if (interesting != null) hud.ShowPatient(interesting.Id);
        await Frames(30);
        await Shot("phase3_patient_differential");

        hud.OpenWindow(new DepartmentsWindow(sim));
        await Frames(30);
        await Shot("phase3_departments_and_policy");

        sim.RunMinutes(20 * 60);
        hud.OpenWindow(new FinanceWindow(sim));
        await Frames(30);
        await Shot("phase3_finance");
        var records = new PatientsWindow(sim);
        hud.OpenWindow(records);
        records.ShowRecordsForCapture();
        await Frames(30);
        await Shot("phase3_patient_records");
        hud.CloseWindow();

        // A death: the covered stretcher wheeled out by a porter, then the farewell.
        var victim = sim.State.Patients.FirstOrDefault(p => p.TreatmentFurnitureId != 0 && !p.Responding && p.State < PatientState.Leaving)
                     ?? sim.State.Patients.FirstOrDefault(p => p.State < PatientState.Leaving);
        if (victim != null)
        {
            victim.Condition = 0.01;
            for (int i = 0; i < 240 && victim.State != PatientState.BeingRemoved; i++) sim.RunMinutes(1);
            sim.RunMinutes(1);
            root.Camera.CentreOn(victim.X, victim.Y);
            root.Camera.Zoom = new Vector2(2f, 2f);
            await Shot("phase3_covered_stretcher");
            for (int i = 0; i < 240 && sim.PatientById(victim.Id) != null; i++) sim.RunMinutes(1);
            root.Camera.CentreOn(sim.SiteEntrance.X, sim.SiteEntrance.Y - 3);
            await Frames(80);
            await Shot("phase3_angel_wings");
        }

        // ---- Phase 5: departments, shared facilities, HR and Finance.
        root.Camera.Zoom = Vector2.One;
        sim.Departments.CheckUnlocks();
        GD.Print("phase5: shared unlocked by milestones=", sim.Departments.IsUnlocked("shared"), ", treated ", sim.State.Stats.Treated, ", reputation ", sim.State.Reputation.ToString("F1"));
        hud.ShowDepartment("radiology");
        await Frames(30);
        await Shot("phase5_locked_department_progress");
        hud.CloseWindow();
        foreach (string line in DemoHospital.BuildShared(sim).Where(l => l.Contains("FAILED"))) GD.Print("demo: ", line);
        DemoHospital.StaffShared(sim);
        while (sim.Clock.Hour != 11) sim.RunMinutes(10);
        hud.SetMode(true);
        await Frames(4);
        await Click("Shared");
        GD.Print("input check: bar Shared -> tool=", hud.BuildTool);
        root.Camera.CentreOn(50, 129);
        await Frames(10);
        await Shot("phase5_build_bar_shared");
        await Click("Play");
        sim.RunMinutes(60);
        root.Camera.CentreOn(49, 128.5f);
        root.Camera.Zoom = new Vector2(1.9f, 1.9f);
        await Frames(30);
        await Shot("phase5_shared_wing");
        root.Camera.CentreOn(45, 130);
        root.Camera.Zoom = new Vector2(2.6f, 2.6f);
        await Frames(20);
        await Shot("phase5_cafe_and_staff_room");
        root.Camera.CentreOn(55, 128.5f);
        await Frames(20);
        await Shot("phase5_toilets_and_offices");
        var toilet = sim.State.Rooms.First(r => r.DefId == "shared_toilet_female");
        toilet.Cleanliness = 38;
        hud.ShowRoom(toilet.Id);
        await Frames(30);
        await Shot("phase5_dirty_toilet_panel");
        hud.CloseRight();
        root.Camera.Zoom = Vector2.One;
        root.Camera.CentreOn(70, 129);

        hud.ShowDepartment("shared");
        await Frames(30);
        await Shot("phase5_departments_shared");
        var fin = new FinanceWindow(sim);
        hud.OpenWindow(fin);
        fin.ShowTab("departments");
        await Frames(30);
        await Shot("phase5_finance_departments");
        await Click("Advice");
        GD.Print("input check: Finance Advice tab -> tab=", fin.CurrentTab);
        await Shot("phase5_finance_advice");
        fin.ShowTab("forecast");
        await Frames(10);
        await Shot("phase5_finance_forecast");
        fin.ShowTab("staff");
        await Frames(10);
        await Shot("phase5_finance_staff_costs");
        var hrWindow = new StaffWindow(sim);
        hud.OpenWindow(hrWindow);
        sim.State.Staff.First(s => s.RoleId == "porter").Morale = 22;
        await Frames(10);
        await Click("HR report");
        await Frames(30);
        await Shot("phase5_hr_report");
        hud.CloseWindow();

        // ---- Phase 6: diagnostics (Radiology) and Pharmacy.
        foreach (string line in DemoHospital.BuildDiagnostics(sim).Where(l => l.Contains("FAILED"))) GD.Print("demo: ", line);
        DemoHospital.StaffDiagnostics(sim);
        while (sim.Clock.Hour != 9) sim.RunMinutes(10);
        hud.SetMode(true);
        await Frames(4);
        await Click("Radiology");
        GD.Print("input check: bar Radiology -> tool=", hud.BuildTool);
        root.Camera.CentreOn(112, 127);
        await Frames(10);
        await Shot("phase6_build_bar_radiology");
        await Click("Play");
        sim.RunMinutes(90);
        root.Camera.CentreOn(113, 128);
        root.Camera.Zoom = new Vector2(1.6f, 1.6f);
        await Frames(30);
        await Shot("phase6_diagnostics_wing");
        // A patient on a scanner.
        Patient? scanned = null;
        for (int i = 0; i < 600 && scanned == null; i++)
        {
            sim.RunMinutes(1);
            scanned = sim.State.Patients.FirstOrDefault(p => p.State == PatientState.Imaging);
        }
        GD.Print("phase6: patient on scanner=", scanned != null, ", scans ", sim.State.Stats.Scans);
        if (scanned != null) root.Camera.CentreOn(scanned.X, scanned.Y);
        else root.Camera.CentreOn(108, 125);
        root.Camera.Zoom = new Vector2(2.8f, 2.8f);
        await Frames(30);
        await Shot("phase6_patient_on_scanner");
        root.Camera.CentreOn(113, 125);
        root.Camera.Zoom = new Vector2(2.4f, 2.4f);
        await Frames(20);
        await Shot("phase6_ct_mri_ultrasound_reporting");
        // A porter carrying a medicines box to A&E.
        BlueprintHospital.Sim.Staff.StaffMember? carrier = null;
        for (int i = 0; i < 600 && carrier == null; i++)
        {
            sim.RunMinutes(1);
            carrier = sim.State.Staff.FirstOrDefault(s => sim.Pharmacy.IsCarrying(s));
        }
        GD.Print("phase6: porter carrying medicines=", carrier != null);
        if (carrier != null) root.Camera.CentreOn(carrier.X, carrier.Y);
        else root.Camera.CentreOn(107, 132);
        root.Camera.Zoom = new Vector2(2.8f, 2.8f);
        await Frames(30);
        await Shot("phase6_porter_medicines_box");
        root.Camera.CentreOn(107, 132);
        root.Camera.Zoom = new Vector2(2.6f, 2.6f);
        await Frames(20);
        await Shot("phase6_pharmacy");
        root.Camera.Zoom = Vector2.One;
        var xrayed = sim.State.Patients.Where(p => p.State < PatientState.Leaving)
            .FirstOrDefault(p => p.TestResults.Any(t => sim.Db.Tests.TryGetValue(t.TestId, out var td) && td.Steps.Count > 1));
        GD.Print("phase6: patient with imaging result=", xrayed != null);
        if (xrayed != null) { hud.ShowPatient(xrayed.Id); await Frames(30); await Shot("phase6_patient_imaging_result"); hud.CloseRight(); }
        hud.ShowDepartment("radiology");
        await Frames(30);
        await Shot("phase6_departments_radiology");
        hud.ShowDepartment("pharmacy");
        await Frames(30);
        await Shot("phase6_departments_pharmacy");
        hud.CloseWindow();

        // ---- Phase 7: inpatient wards.
        foreach (string line in DemoHospital.BuildInpatient(sim).Where(l => l.Contains("FAILED"))) GD.Print("demo: ", line);
        DemoHospital.StaffInpatient(sim);
        hud.SetMode(true);
        await Frames(4);
        await Click("Wards");
        GD.Print("input check: bar Inpatient -> tool=", hud.BuildTool);
        root.Camera.CentreOn(122, 129);
        await Frames(10);
        await Shot("phase7_build_bar_wards");
        await Click("Play");
        // A porter wheeling a patient up to the ward.
        Patient? wheeled = null;
        for (int i = 0; i < 1440 && wheeled == null; i++)
        {
            sim.RunMinutes(1);
            wheeled = sim.State.Patients.FirstOrDefault(p => p.State == PatientState.ToWard && p.CarriedById != 0);
        }
        GD.Print("phase7: patient wheeled to ward=", wheeled != null, ", admissions ", sim.State.Stats.Admissions);
        if (wheeled != null)
        {
            root.Camera.CentreOn(wheeled.X, wheeled.Y);
            root.Camera.Zoom = new Vector2(2.6f, 2.6f);
            await Frames(30);
            await Shot("phase7_porter_wheels_patient_up");
        }
        // Into the next morning's ward round.
        for (int i = 0; i < 2 * 1440 && !(sim.Clock.Hour == 10 && sim.State.Patients.Count(p => p.State == PatientState.OnWard) >= 6); i++) sim.RunMinutes(1);
        BlueprintHospital.Sim.Staff.StaffMember? rounding = null;
        for (int i = 0; i < 180 && rounding == null; i++)
        {
            sim.RunMinutes(1);
            rounding = sim.State.Staff.FirstOrDefault(s => sim.Tasks.ById(s.TaskId) is { Type: BlueprintHospital.Sim.Staff.TaskType.WardRound, State: BlueprintHospital.Sim.Staff.TaskState.InProgress });
        }
        GD.Print("phase7: ward round in progress=", rounding != null, ", on ward ", sim.State.Patients.Count(p => p.State == PatientState.OnWard));
        root.Camera.CentreOn(121, 130.5f);
        root.Camera.Zoom = new Vector2(1.7f, 1.7f);
        await Frames(30);
        await Shot("phase7_wards");
        if (rounding != null) root.Camera.CentreOn(rounding.X, rounding.Y);
        else root.Camera.CentreOn(116.5f, 133);
        root.Camera.Zoom = new Vector2(2.8f, 2.8f);
        await Frames(30);
        await Shot("phase7_ward_round");
        root.Camera.CentreOn(126, 131.5f);
        await Frames(20);
        await Shot("phase7_side_rooms_and_bathroom");
        root.Camera.Zoom = Vector2.One;
        var inpatient = sim.State.Patients.Where(p => p.State == PatientState.OnWard).OrderByDescending(p => p.RecoveryProgress).FirstOrDefault();
        if (inpatient != null) { hud.ShowPatient(inpatient.Id); await Frames(30); await Shot("phase7_patient_inpatient_stay"); hud.CloseRight(); }
        hud.ShowDepartment("inpatient");
        await Frames(30);
        await Shot("phase7_departments_wards");
        hud.CloseWindow();

        // ---- Phase 8: surgery, critical care and day surgery.
        foreach (string line in DemoHospital.BuildSurgery(sim).Where(l => l.Contains("FAILED"))) GD.Print("demo: ", line);
        DemoHospital.StaffSurgery(sim);
        foreach (string line in DemoHospital.BuildDaySurgery(sim).Where(l => l.Contains("FAILED"))) GD.Print("demo: ", line);
        DemoHospital.StaffDaySurgery(sim);
        hud.SetMode(true);
        await Frames(4);
        await Click("Surgery & ICU");
        GD.Print("input check: bar Surgery -> tool=", hud.BuildTool);
        root.Camera.CentreOn(136, 116);
        root.Camera.Zoom = new Vector2(1.3f, 1.3f);
        await Frames(10);
        await Shot("phase8_build_bar_surgery");
        await Click("Play");
        sim.RunMinutes(30);
        for (int i = 0; i < 3; i++) { sim.Arrivals.SpawnWalkIn("appendicitis"); sim.RunMinutes(3); }
        sim.Arrivals.SpawnWalkIn("sepsis", "severe");
        // A patient wheeled into theatre, then the operation itself.
        Patient? toTheatre = null;
        for (int i = 0; i < 1440 && toTheatre == null; i++)
        {
            sim.RunMinutes(1);
            toTheatre = sim.State.Patients.FirstOrDefault(p => p.State is PatientState.ToAnaesthetic or PatientState.ToTheatre && p.CarriedById != 0);
        }
        GD.Print("phase8: patient wheeled to theatre=", toTheatre != null, ", requests ", sim.State.Stats.TheatreRequests);
        if (toTheatre != null)
        {
            root.Camera.CentreOn(toTheatre.X, toTheatre.Y);
            root.Camera.Zoom = new Vector2(2.6f, 2.6f);
            await Frames(30);
            await Shot("phase8_wheeled_to_theatre");
        }
        Patient? operating = null;
        for (int i = 0; i < 600 && operating == null; i++)
        {
            sim.RunMinutes(1);
            operating = sim.State.Patients.FirstOrDefault(p => p.State == PatientState.InTheatre && sim.Tasks.ById(p.TaskId) is { State: BlueprintHospital.Sim.Staff.TaskState.InProgress });
        }
        GD.Print("phase8: operation in progress=", operating != null);
        root.Camera.CentreOn(131, 114);
        root.Camera.Zoom = new Vector2(2.4f, 2.4f);
        await Frames(30);
        await Shot("phase8_theatre_suite");
        if (operating != null) { hud.ShowPatient(operating.Id); await Frames(30); await Shot("phase8_patient_operation"); hud.CloseWindow(); }
        root.Camera.CentreOn(141, 113);
        await Frames(20);
        await Shot("phase8_icu_hdu");
        // Day surgery: run into the next day's planned list.
        for (int i = 0; i < 2 * 1440 && !(sim.Clock.Hour == 10 && sim.State.Patients.Count(p => p.Elective) >= 3); i++) sim.RunMinutes(1);
        GD.Print("phase8: electives in now ", sim.State.Patients.Count(p => p.Elective), ", operations ", sim.State.Stats.Operations,
                 " (elective ", sim.State.Stats.ElectiveOperations, "), referrals ", sim.State.Stats.Referrals);
        root.Camera.CentreOn(138, 131);
        root.Camera.Zoom = new Vector2(2.4f, 2.4f);
        await Frames(30);
        await Shot("phase8_day_surgery");
        root.Camera.Zoom = Vector2.One;
        hud.ShowDepartment("surgery");
        await Frames(30);
        await Shot("phase8_departments_surgery");
        hud.ShowDepartment("day_surgery");
        await Frames(30);
        await Shot("phase8_departments_day_surgery");
        hud.CloseWindow();

        // ---- Phase 9: outpatients.
        foreach (string line in DemoHospital.BuildOutpatients(sim).Where(l => l.Contains("FAILED"))) GD.Print("demo: ", line);
        DemoHospital.StaffOutpatients(sim);
        hud.SetMode(true);
        await Frames(4);
        await Click("Outpatients");
        GD.Print("input check: bar Outpatients -> tool=", hud.BuildTool);
        root.Camera.CentreOn(26, 128);
        root.Camera.Zoom = new Vector2(1.5f, 1.5f);
        await Frames(10);
        await Shot("phase9_build_bar_outpatients");
        await Click("Play");
        // Into a busy clinic morning (the department plans its lists at 06:00).
        for (int i = 0; i < 3 * 1440 && !(sim.Clock.Hour == 10 && sim.Clock.Minute == 30 && sim.State.Stats.OpAttended >= 10); i++) sim.RunMinutes(1);
        GD.Print("phase9: referrals ", sim.State.Stats.OpReferrals, ", booked ", sim.State.Stats.OpBooked, ", seen ", sim.State.Stats.OpAttended,
                 ", A&E bookings ", sim.State.Stats.OpAeBookings, ", on site ", sim.State.Patients.Count(p => BlueprintHospital.Sim.Outpatients.OutpatientSystem.IsOutpatientState(p.State)));
        root.Camera.CentreOn(26, 128);
        root.Camera.Zoom = new Vector2(1.9f, 1.9f);
        await Frames(30);
        await Shot("phase9_outpatients_clinics");
        var consulting = sim.State.Patients.FirstOrDefault(p => p.State == PatientState.OpConsulting);
        if (consulting != null)
        {
            root.Camera.CentreOn(consulting.X, consulting.Y);
            root.Camera.Zoom = new Vector2(3f, 3f);
            await Frames(30);
            await Shot("phase9_consultation");
            root.Camera.Zoom = Vector2.One;
            hud.ShowPatient(consulting.Id);
            await Frames(30);
            await Shot("phase9_patient_appointment");
            hud.CloseWindow();
        }
        root.Camera.Zoom = Vector2.One;
        await Click("Outpatients");
        await Frames(20);
        await Shot("phase9_outpatients_overview");
        hud.ShowOutpatients("calendar");
        await Frames(30);
        await Shot("phase9_clinic_calendar");
        hud.ShowOutpatients("referrals");
        await Frames(30);
        await Shot("phase9_referrals");
        hud.ShowOutpatients("performance");
        await Frames(30);
        await Shot("phase9_performance");
        hud.CloseWindow();

        // ---- Phase 10 part 1: Cardiology, Neurology, Respiratory, Orthopaedics and the Mortuary.
        foreach (string line in DemoHospital.BuildSpecialities(sim).Where(l => l.Contains("FAILED"))) GD.Print("demo: ", line);
        DemoHospital.StaffSpecialities(sim);
        hud.SetMode(true);
        await Frames(4);
        await Click("Cardiology");
        root.Camera.CentreOn(62, 112);
        root.Camera.Zoom = new Vector2(1.3f, 1.3f);
        await Frames(10);
        await Shot("phase10_build_bar_cardiology");
        await Click("Play");
        hud.SetMode(false);
        await Mouse(new Vector2(1500, 300));
        sim.RunMinutes(150);
        for (int i = 0; i < 2; i++) { sim.Arrivals.SpawnWalkIn("heart_attack"); sim.RunMinutes(5); }
        for (int i = 0; i < 2; i++) { sim.Arrivals.SpawnWalkIn("fractured_hip"); sim.RunMinutes(5); }
        Patient? Pci() => sim.State.Patients.FirstOrDefault(p => p.State == PatientState.InTheatre && p.ProcedureId == "primary_pci");
        for (int i = 0; i < 600 && Pci() == null; i++) sim.RunMinutes(1);
        root.Camera.CentreOn(62, 112);
        root.Camera.Zoom = new Vector2(1.6f, 1.6f);
        await Frames(30);
        await Shot("phase10_specialities_overview");
        var pci = Pci();
        GD.Print("phase10: PCI patient ", pci?.Name ?? "none", ", PCIs ", sim.State.Stats.PciProcedures);
        if (pci != null)
        {
            root.Camera.CentreOn(pci.X, pci.Y);
            root.Camera.Zoom = new Vector2(3.2f, 3.2f);
            await Frames(30);
            await Shot("phase10_cath_lab");
            root.Camera.Zoom = Vector2.One;
            hud.ShowPatient(pci.Id);
            await Frames(30);
            await Shot("phase10_patient_pci");
            hud.CloseWindow();
        }
        // A patient dies on the ward: the porter takes them to the Mortuary.
        var dying = sim.State.Patients.FirstOrDefault(p => p.State == PatientState.OnWard) ?? sim.State.Patients.FirstOrDefault(p => p.State == PatientState.AwaitingAssessment);
        if (dying != null)
        {
            sim.AEFlow.OnPatientDied(dying);
            int stored = sim.State.Stats.MortuaryAdmissions;
            for (int i = 0; i < 240 && sim.State.Stats.MortuaryAdmissions == stored; i++)
            {
                sim.RunMinutes(1);
                if (dying.State == PatientState.BeingRemoved && dying.CarriedById != 0 && Math.Abs(dying.X - 83) + Math.Abs(dying.Y - 113) < 12) break;
            }
            root.Camera.CentreOn(82, 112);
            root.Camera.Zoom = new Vector2(3f, 3f);
            await Frames(20);
            await Shot("phase10_mortuary_stretcher");
            for (int i = 0; i < 60 && sim.State.Stats.MortuaryAdmissions == stored; i++) sim.RunMinutes(1);
            await Frames(20);
            await Shot("phase10_mortuary_wings");
        }
        // The next morning: clinics, tests, ward rounds and physiotherapy.
        for (int i = 0; i < 2 * 1440 && !(sim.Clock.Hour == 11 && sim.Clock.Minute == 0 && sim.State.Stats.PhysioSessions >= 1); i++) sim.RunMinutes(1);
        GD.Print("phase10: tests ", sim.State.Stats.OpTests, ", physio ", sim.State.Stats.PhysioSessions, ", PCIs ", sim.State.Stats.PciProcedures,
                 ", mortuary in ", sim.State.Stats.MortuaryAdmissions, " out ", sim.State.Stats.MortuaryReleases);
        root.Camera.CentreOn(56, 110);
        root.Camera.Zoom = new Vector2(2.2f, 2.2f);
        await Frames(30);
        await Shot("phase10_clinics_and_tests");
        var hip = sim.State.Patients.Where(p => p.IllnessId == "fractured_hip" && p.State == PatientState.OnWard)
            .OrderBy(p => sim.RoomById(p.RoomId)?.DefId == "ortho_ward" ? 0 : 1).FirstOrDefault();
        if (hip != null) root.Camera.CentreOn(hip.X, hip.Y); else root.Camera.CentreOn(66, 115);
        root.Camera.Zoom = new Vector2(2.6f, 2.6f);
        await Frames(30);
        await Shot("phase10_orthopaedic_ward");
        root.Camera.Zoom = Vector2.One;
        if (hip != null)
        {
            hud.ShowPatient(hip.Id);
            await Frames(30);
            await Shot("phase10_patient_hip");
            hud.CloseWindow();
        }
        foreach (var d in new[] { "cardiology", "orthopaedics", "respiratory", "mortuary" })
        {
            hud.ShowDepartment(d);
            await Frames(30);
            await Shot("phase10_departments_" + d);
        }
        hud.CloseWindow();
        // Overnight sleep study.
        for (int i = 0; i < 1440 && !(sim.Clock.Hour == 23 && sim.State.Patients.Any(p => p.State == PatientState.OpSleepStudy)); i++) sim.RunMinutes(1);
        root.Camera.CentreOn(65, 107);
        root.Camera.Zoom = new Vector2(3f, 3f);
        await Frames(30);
        await Shot("phase10_sleep_study_night");
        root.Camera.Zoom = Vector2.One;
        hud.SetMode(true);
        await Frames(10);
        await Shot("phase10_build_bar_all_departments");
        await Click("Play");
        hud.SetMode(false);
        await Mouse(new Vector2(1500, 300));

        // ---- Phase 10 part 2: ENT, Gynaecology, Gastroenterology and Oncology.
        foreach (string line in DemoHospital.BuildSpecialities2(sim).Where(l => l.Contains("FAILED"))) GD.Print("demo: ", line);
        DemoHospital.StaffSpecialities2(sim);
        sim.RunMinutes(150);
        for (int i = 0; i < 2; i++) { sim.Arrivals.SpawnWalkIn("upper_gi_bleed"); sim.RunMinutes(5); }
        sim.Arrivals.SpawnWalkIn("ectopic_pregnancy");
        Patient? Scope() => sim.State.Patients.FirstOrDefault(p => p.State == PatientState.InTheatre && p.ProcedureId == "emergency_endoscopy");
        for (int i = 0; i < 600 && Scope() == null; i++) sim.RunMinutes(1);
        root.Camera.CentreOn(104, 111);
        root.Camera.Zoom = new Vector2(1.6f, 1.6f);
        await Frames(30);
        await Shot("phase10b_specialities_overview");
        var scope = Scope();
        GD.Print("phase10b: endoscopy patient ", scope?.Name ?? "none");
        if (scope != null)
        {
            root.Camera.CentreOn(scope.X, scope.Y);
            root.Camera.Zoom = new Vector2(3.2f, 3.2f);
            await Frames(30);
            await Shot("phase10b_emergency_endoscopy");
        }
        // Clinic day: chemotherapy, hearing tests, colposcopy and scopes.
        for (int i = 0; i < 3 * 1440 && !(sim.Clock.Hour >= 11 && sim.State.Patients.Count(p => p.State == PatientState.OpTest && p.InvestigationId == "chemotherapy") >= 1); i++) sim.RunMinutes(1);
        GD.Print("phase10b: tests ", string.Join(", ", sim.State.Outpatients.TestCounts.Select(kv => kv.Key + " " + kv.Value)), ", endoscopies ", sim.State.Stats.EmergencyEndoscopies);
        root.Camera.CentreOn(118, 115);
        root.Camera.Zoom = new Vector2(3f, 3f);
        await Frames(30);
        await Shot("phase10b_chemotherapy_unit");
        root.Camera.CentreOn(96, 110);
        root.Camera.Zoom = new Vector2(2.2f, 2.2f);
        await Frames(30);
        await Shot("phase10b_ent_and_gynae");
        root.Camera.Zoom = Vector2.One;
        var chemo = sim.State.Patients.FirstOrDefault(p => p.State == PatientState.OpTest && p.InvestigationId == "chemotherapy");
        if (chemo != null)
        {
            hud.ShowPatient(chemo.Id);
            await Frames(30);
            await Shot("phase10b_patient_chemo");
            hud.CloseWindow();
        }
        foreach (var d in new[] { "gastroenterology", "gynaecology", "oncology", "ent" })
        {
            hud.ShowDepartment(d);
            await Frames(30);
            await Shot("phase10b_departments_" + d);
        }
        hud.CloseWindow();
        hud.SetMode(true);
        await Frames(4);
        await Click("Oncology");
        root.Camera.CentreOn(104, 111);
        root.Camera.Zoom = new Vector2(1.4f, 1.4f);
        await Frames(10);
        await Shot("phase10b_build_bar_oncology");
        await Click("Play");
        hud.SetMode(false);
        await Mouse(new Vector2(1500, 300));

        // ---- Phase 10 part 3: Maternity (labour, postnatal cots, NICU), the Children's Ward and Mental Health.
        foreach (string line in DemoHospital.BuildSpecialities3(sim).Where(l => l.Contains("FAILED"))) GD.Print("demo: ", line);
        DemoHospital.StaffSpecialities3(sim);
        hud.SetMode(true);
        await Frames(4);
        await Click("Maternity");
        root.Camera.CentreOn(62, 92);
        root.Camera.Zoom = new Vector2(1.4f, 1.4f);
        await Frames(10);
        await Shot("phase10c_build_bar_maternity");
        await Click("Play");
        hud.SetMode(false);
        await Mouse(new Vector2(1500, 300));
        sim.RunMinutes(150);
        double unwell = sim.Db.Maternity.UnwellBabyChance;
        sim.Db.Maternity.UnwellBabyChance = 0.5; // make sure the NICU gets a baby for the pictures
        for (int i = 0; i < 4; i++) { sim.Maternity.SpawnLabour(); sim.RunMinutes(8); }
        sim.Arrivals.SpawnWalkIn("febrile_convulsion");
        sim.Arrivals.SpawnWalkIn("bronchiolitis", "moderate");
        sim.Arrivals.SpawnWalkIn("acute_psychosis", "moderate");
        Patient? Labouring() => sim.State.Patients.FirstOrDefault(p => p.State == PatientState.InLabour && p.LastLabourCheckAt != 0);
        for (int i = 0; i < 600 && Labouring() == null; i++) sim.RunMinutes(1);
        root.Camera.CentreOn(66, 93.5f);
        root.Camera.Zoom = new Vector2(1.3f, 1.3f);
        await Frames(30);
        await Shot("phase10c_overview");
        var labouring = Labouring();
        if (labouring != null)
        {
            for (int i = 0; i < 90 && !sim.State.Staff.Any(s => s.TaskId != 0 && sim.Tasks.ById(s.TaskId)?.PatientId == labouring.Id && !s.HasTarget); i++) sim.RunMinutes(1);
            root.Camera.CentreOn(47, 92.5f);
            root.Camera.Zoom = new Vector2(3.4f, 3.4f);
            await Frames(30);
            await Shot("phase10c_delivery_rooms");
        }
        Patient? InCot() => sim.State.Patients.FirstOrDefault(p => p.State == PatientState.BabyWithMum && p.TreatmentFurnitureId != 0);
        for (int i = 0; i < 30 * 60 && InCot() == null; i++) sim.RunMinutes(1);
        sim.RunMinutes(20);
        GD.Print("phase10c: births ", sim.State.Stats.Births, ", caesareans ", sim.State.Stats.Caesareans, ", NICU ", sim.State.Stats.NicuAdmissions, ", children ", sim.State.Stats.ChildAttendances);
        root.Camera.CentreOn(58, 94);
        root.Camera.Zoom = new Vector2(3.4f, 3.4f);
        await Frames(30);
        await Shot("phase10c_postnatal_ward_cots");
        Patient? InNicu() => sim.State.Patients.FirstOrDefault(p => p.State == PatientState.BabyInNicu);
        for (int i = 0; i < 12 * 60 && InNicu() == null; i++) sim.RunMinutes(1);
        root.Camera.CentreOn(65.5f, 92.5f);
        root.Camera.Zoom = new Vector2(4f, 4f);
        await Frames(30);
        await Shot("phase10c_nicu_incubators");
        sim.Db.Maternity.UnwellBabyChance = unwell;
        root.Camera.Zoom = Vector2.One;
        var baby = InCot() ?? InNicu();
        if (baby != null)
        {
            hud.ShowPatient(baby.Id);
            await Frames(30);
            await Shot("phase10c_patient_baby");
            if (sim.PatientById(baby.MotherId) is { } mum)
            {
                hud.ShowPatient(mum.Id);
                await Frames(30);
                await Shot("phase10c_patient_mum");
            }
            hud.CloseWindow();
        }
        // Children's ward and the mental health ward, mid-morning.
        for (int i = 0; i < 1440 && !(sim.Clock.Hour == 11 && sim.Clock.Minute == 0); i++) sim.RunMinutes(1);
        root.Camera.CentreOn(81, 93);
        root.Camera.Zoom = new Vector2(2.6f, 2.6f);
        await Frames(30);
        await Shot("phase10c_childrens_and_mental_health_wards");
        root.Camera.Zoom = Vector2.One;
        foreach (var d in new[] { "maternity", "paediatrics", "mental_health" })
        {
            hud.ShowDepartment(d);
            await Frames(30);
            await Shot("phase10c_departments_" + d);
        }
        hud.CloseWindow();

        // ---- Phase 11 part 1: NHS contract, budgets, cashflow and loans, board reports and reputation.
        GD.Print("phase11: day ", sim.Clock.Day, ", month ", sim.State.Contract.Month, ", reports ", sim.State.Contract.Reports.Count, ", balance ", sim.Finance.Balance, ", reputation ", sim.State.Reputation);
        if (sim.State.Contract.Reports.Count == 0)
            for (int i = 0; i < 40 * 1440 && sim.State.Contract.Reports.Count == 0; i += 60) sim.RunMinutes(60);
        sim.Contract.Borrow(500000);
        // A week into month 2, so this month's figures are worth reading.
        sim.RunMinutes(7 * 1440 + 600);
        await Click("Performance");
        await Frames(20);
        await Shot("phase11_performance_this_month");
        hud.ShowPerformance("reputation");
        await Frames(30);
        await Shot("phase11_reputation");
        hud.ShowPerformance().ShowReport(sim.State.Contract.Reports.Count - 1);
        await Frames(30);
        await Shot("phase11_board_report");
        foreach (var tab in new[] { "accounts", "contract", "cashflow", "budgets" })
        {
            hud.ShowFinance(tab);
            await Frames(30);
            await Shot("phase11_finance_" + tab);
        }
        hud.CloseWindow();
        await Frames(10);
        await Shot("phase11_bottom_bar");

        // ---- Phase 11 part 2: HR, retention, recruitment and agency cover.
        {
            var nurses = sim.State.Staff.Where(x => x.RoleId == "nurse" && !x.Agency && !x.Leaving).Take(6).ToList();
            // Two nurses hand in their notice (one is offered more to stay), and one has already left.
            foreach (var (n, why) in nurses.Take(3).Zip(new[] { "Workload and tiredness", "Pay for their grade", "Missed breaks (3)" }))
            {
                n.Leaving = true;
                n.EmploymentStatus = "Working notice";
                n.LeavingReason = why;
            }
            sim.Db.Hr.CounterOfferChanceWithHr = 0;
            sim.Hr.CounterOffer(nurses[1].Id);
            sim.Hr.RecordLeaver(nurses[2], nurses[2].LeavingReason);
            sim.Assignment.Dismiss(nurses[2].Id);
            foreach (var n in nurses.Skip(2)) n.Morale = 28;
            sim.Hr.SetWellbeing(true);
            sim.Hr.StartCampaign("nurse");
            sim.Hr.SetPolicy("clinical");
            foreach (var x in sim.State.Staff.Where(x => !x.Agency && x.Shift == sim.Shifts.CurrentShift.Id && sim.Hr.Kind(x.RoleId) != "other" && x.RoomId != 0).Take(3).ToList())
            {
                if (x.OnSite) sim.Shifts.SendHome(x);
                x.Duty = BlueprintHospital.Sim.Staff.StaffDuty.Sick;
                x.SickUntil = sim.State.TimeSeconds + 3L * 86400;
            }
            sim.RunMinutes(70);
            GD.Print("phase11b: agency on shift ", sim.Hr.AgencyOnShift().Count, ", leaving ", sim.State.Staff.Count(x => x.Leaving), ", at risk ", sim.Morale.AtRisk().Count);
        }
        await Click("HR");
        await Frames(20);
        await Shot("phase11b_hr_workforce");
        foreach (var tab in new[] { "retention", "recruitment", "agency" })
        {
            hud.ShowHr(tab);
            await Frames(30);
            await Shot("phase11b_hr_" + tab);
        }
        hud.CloseWindow();
        await Frames(10);
        await Shot("phase11b_bottom_bar");

        // Save and load round trip through the real save files.
        root.Camera.Zoom = Vector2.One;
        root.SaveGame("Screenshot test");
        var slot = SaveFiles.List().First(s => s.Name == "Screenshot test");
        var result = root.LoadGame(slot.Path);
        GD.Print("load: ", result.Ok, " ", result.Message);
        root.Sim!.SpeedIndex = 0;
        root.Camera.CentreOn(78, 129);
        root.Camera.Zoom = new Vector2(0.95f, 0.95f);
        await Frames(10);
        await Shot("save_then_load");
        root.Menu.ShowPause();
        await Shot("pause_menu");

        // ---- Phase 12: the save and load screens.
        root.SaveGame("Screenshot test");   // second save of the same name: the first becomes the backup
        GD.Print("phase12: saves ", string.Join(", ", SaveFiles.List().Select(x => $"{x.Name}{(x.HasBackup ? " (+backup)" : "")}{(x.ThumbPath != "" ? " (thumb)" : "")}")));
        root.Menu.ShowLoadScreen();
        await Frames(10);
        await Shot("phase12_load_menu");
        root.Sim!.RunMinutes(120);
        root.Menu.ShowPause();
        await Frames(6);
        await Click("Quit to title", root.Menu);
        await Frames(5);
        await Shot("phase12_save_before_quitting");
        await Frames(4);
        await Click("Quit without saving", root.Menu);
        await Frames(10);
        await Shot("phase12_title_continue");
    }
}
