using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Construction;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>The room catalogue. Picking a room starts the drag-to-size tool.</summary>
public partial class BuildPanel : GameWindow
{
    public BuildPanel(Simulation sim) : base("Build rooms", new Vector2(330, 0))
    {
        SizeFlagsVertical = SizeFlags.ExpandFill;
        var list = Ui.VBox(5);
        Body.AddChild(Ui.Label("Pick a room, then drag it out on the grid. 1 tile = 1 metre.", 13, Ui.Muted, wrap: true));
        Body.AddChild(Ui.Scroll(list));

        var groups = sim.Db.Rooms.Values
            .GroupBy(r => r.DepartmentId)
            .OrderBy(g => g.Key == "" ? 0 : 1);
        foreach (var group in groups)
        {
            string heading = group.Key == "" ? "General" : sim.Db.Departments[group.Key].Name;
            bool unlocked = group.Key == "" || sim.Departments.IsUnlocked(group.Key);
            list.AddChild(Ui.Label(unlocked ? heading : heading + " (locked)", 15, Ui.Accent.Lightened(0.45f)));
            foreach (var def in group)
            {
                string id = def.Id;
                var row = Ui.HBox(8);
                var swatch = new ColorRect { Color = new Color(def.Color), CustomMinimumSize = new Vector2(18, 0) };
                row.AddChild(swatch);
                var button = Ui.Button($"{def.Name}\nmin {def.MinWidth} × {def.MinHeight} m   {Ui.Money(def.BaseCost)} + {Ui.Money(def.CostPerTile)}/m²",
                    () => GameRoot.I.Tools!.StartBuildRoom(id), def.Description);
                button.Alignment = HorizontalAlignment.Left;
                button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                button.Disabled = !unlocked;
                button.AddThemeFontSizeOverride("font_size", 13);
                row.AddChild(button);
                list.AddChild(row);
            }
        }
    }
}

/// <summary>The furniture and equipment catalogue for manual furnishing.</summary>
public partial class FurniturePanel : GameWindow
{
    private readonly Simulation _sim;
    private readonly VBoxContainer _list = Ui.VBox(4);
    private string _quality = "standard";

    public FurniturePanel(Simulation sim) : base("Furniture and equipment", new Vector2(330, 0))
    {
        _sim = sim;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        var qualityRow = Ui.HBox(4);
        qualityRow.AddChild(Ui.Label("Quality:"));
        var group = new ButtonGroup();
        foreach (var q in sim.Db.QualityOrdered)
        {
            string id = q.Id;
            var b = Ui.Button(q.Name, () => { _quality = id; Rebuild(); },
                $"Cost ×{q.CostMultiplier:0.##}, maintenance ×{q.MaintenanceMultiplier:0.##}, reliability ×{q.Reliability:0.##}");
            b.ToggleMode = true;
            b.ButtonGroup = group;
            b.SetPressedNoSignal(id == _quality);
            qualityRow.AddChild(b);
        }
        Body.AddChild(qualityRow);
        Body.AddChild(Ui.Label("Pick an item, then click inside a room. R rotates.", 13, Ui.Muted, wrap: true));
        Body.AddChild(Ui.Scroll(_list));
        Rebuild();
    }

    private void Rebuild()
    {
        Ui.Clear(_list);
        foreach (var group in _sim.Db.Furniture.Values.GroupBy(f => f.Category).OrderBy(g => g.Key))
        {
            _list.AddChild(Ui.Label(group.Key, 15, Ui.Accent.Lightened(0.45f)));
            foreach (var def in group.OrderBy(f => f.Name))
            {
                string id = def.Id;
                double cost = ConstructionCostCalculator.FurnitureCost(_sim.Db, def, _quality);
                var row = Ui.HBox(8);
                row.AddChild(new ColorRect { Color = new Color(def.Color), CustomMinimumSize = new Vector2(18, 0) });
                string where = def.AllowedRooms.Count == 0 ? "Any room" : "Only: " + string.Join(", ", def.AllowedRooms.Select(r => _sim.Db.Rooms[r].Name));
                var button = Ui.Button($"{def.Name}   {def.Width}×{def.Height} m   {Ui.Money(cost)}",
                    () => GameRoot.I.Tools!.StartPlaceFurniture(id, _quality),
                    $"{where}. Upkeep {Ui.Money(def.MaintenancePerDay)}/day.");
                button.Alignment = HorizontalAlignment.Left;
                button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                button.AddThemeFontSizeOverride("font_size", 13);
                row.AddChild(button);
                _list.AddChild(row);
            }
        }
    }
}

/// <summary>Information about one room: its status, what it still needs, and room actions.</summary>
public partial class RoomPanel : GameWindow
{
    private readonly Simulation _sim;
    private readonly int _roomId;
    private readonly RichTextLabel _text = Ui.Rich();
    private readonly Button _closeToggle;

    public RoomPanel(Simulation sim, int roomId) : base("Room", new Vector2(390, 0))
    {
        _sim = sim;
        _roomId = roomId;
        Body.AddChild(_text);

        var tools = GameRoot.I.Tools!;
        var hud = GameRoot.I.Hud!;
        var row1 = Ui.HBox(6);
        row1.AddChild(Ui.Button("Resize", () => tools.StartResize(_roomId), "Drag the walls to make the room bigger or smaller"));
        row1.AddChild(Ui.Button("Auto furnish", AutoFurnish, "Buy and place anything from the standard layout that is missing"));
        row1.AddChild(Ui.Button("Furniture…", () => hud.Alert("Use the Furniture button on the toolbar, then click inside this room.", AlertLevel.Info)));
        Body.AddChild(row1);
        var row2 = Ui.HBox(6);
        _closeToggle = Ui.Button("Close room", ToggleClosed);
        row2.AddChild(_closeToggle);
        row2.AddChild(Ui.Button("Staff…", () => hud.ShowStaffWindow(), "Open the staff screen to hire or assign people"));
        row2.AddChild(Ui.Button("Demolish", Demolish));
        Body.AddChild(row2);
        Refresh();
    }

    private void AutoFurnish()
    {
        var room = _sim.RoomById(_roomId);
        if (room == null) return;
        var report = _sim.Furnishing.AutoFurnish(room, room.Quality);
        var hud = GameRoot.I.Hud!;
        if (report.Placed > 0) hud.Alert($"{report.Placed} item(s) placed for {Ui.Money(report.Cost)}", AlertLevel.Info);
        else if (report.CouldNotPlace.Count == 0) hud.Alert("The room already has its standard furniture.", AlertLevel.Info);
        if (report.CouldNotPlace.Count > 0) hud.Alert("Could not place: " + string.Join(", ", report.CouldNotPlace), AlertLevel.Warning);
    }

    private void ToggleClosed()
    {
        var room = _sim.RoomById(_roomId);
        if (room == null) return;
        room.ClosedByPlayer = !room.ClosedByPlayer;
        _sim.Operational.UpdateAll();
        Refresh();
    }

    private void Demolish()
    {
        var room = _sim.RoomById(_roomId);
        if (room == null) return;
        string name = _sim.Db.Rooms[room.DefId].Name;
        GameRoot.I.Hud!.Confirm($"Demolish {name}?", "The room and everything in it will be removed. Half of the cost is recovered.", "Demolish", () =>
        {
            var result = _sim.Construction.DemolishRoom(_roomId);
            GameRoot.I.Hud!.Alert(result.Message, result.Ok ? AlertLevel.Info : AlertLevel.Warning);
            GameRoot.I.Hud!.CloseRight();
        });
    }

    public override void Refresh()
    {
        var room = _sim.RoomById(_roomId);
        if (room == null)
        {
            Close();
            return;
        }
        var def = _sim.Db.Rooms[room.DefId];
        Title = def.Name;
        var report = _sim.Operational.Evaluate(room);
        var statusColor = report.Status == RoomStatus.Operational ? Ui.Good : report.Status == RoomStatus.UnderConstruction ? Ui.Warn : Ui.Bad;
        var lines = new List<string>
        {
            $"[color={Ui.Hex(Ui.Muted)}]{def.Description}[/color]",
            $"Size: {room.W} × {room.H} m ({room.W * room.H} m²)    Quality: {_sim.Db.QualityOrDefault(room.Quality).Name}",
            $"Status: [b][color={Ui.Hex(statusColor)}]{RoomOperationalSystem.StatusText(report.Status)}[/color][/b]",
            "",
            "[b]Checklist[/b]"
        };
        foreach (var item in report.Items) lines.Add($"{Ui.Tick(item.Ok)} {item.Text}");

        var staff = _sim.State.Staff.Where(s => s.RoomId == room.Id).ToList();
        if (staff.Count > 0)
        {
            lines.Add("");
            lines.Add("[b]Staff based here[/b]");
            foreach (var s in staff) lines.Add($"{s.Name}, {StaffMatcher.Title(_sim.Db, s)}");
        }
        int patients = _sim.State.Patients.Count(p => _sim.Grid.RoomIdAt(p.Tile.X, p.Tile.Y) == room.Id);
        if (!def.IsCorridor)
        {
            lines.Add("");
            lines.Add($"Patients in the room: {patients}");
        }
        double upkeep = _sim.FurnitureIn(room.Id).Sum(f => _sim.Db.Furniture[f.DefId].MaintenancePerDay * _sim.Db.QualityOrDefault(f.Quality).MaintenanceMultiplier);
        lines.Add($"Equipment upkeep: {Ui.Money(upkeep)}/day");
        string text = string.Join("\n", lines);
        if (_text.Text != text) _text.Text = text;
        _closeToggle.Text = room.ClosedByPlayer ? "Reopen room" : "Close room";
    }
}

/// <summary>One placed item: move, rotate, change quality, replace or sell it.</summary>
public partial class FurnitureInfoPanel : GameWindow
{
    private readonly Simulation _sim;
    private readonly int _id;
    private readonly RichTextLabel _text = Ui.Rich();

    public FurnitureInfoPanel(Simulation sim, int furnitureId) : base("Item", new Vector2(390, 0))
    {
        _sim = sim;
        _id = furnitureId;
        Body.AddChild(_text);
        var item = sim.FurnitureById(furnitureId);
        if (item == null) return;
        var def = sim.Db.Furniture[item.DefId];
        var hud = GameRoot.I.Hud!;

        var row = Ui.HBox(6);
        row.AddChild(Ui.Button("Move", () => { GameRoot.I.Tools!.StartMoveFurniture(_id); }, "Pick it up and put it somewhere else"));
        row.AddChild(Ui.Button("Rotate", Rotate));
        row.AddChild(Ui.Button("Sell", () =>
        {
            var (ok, message) = _sim.FurniturePlacement.Remove(_id);
            hud.Alert(message, ok ? AlertLevel.Info : AlertLevel.Warning);
            if (ok) hud.CloseRight();
        }, "Remove it and recover half of its cost"));
        Body.AddChild(row);

        var qualityRow = Ui.HBox(4);
        qualityRow.AddChild(Ui.Label("Quality:"));
        foreach (var q in sim.Db.QualityOrdered)
        {
            string id = q.Id;
            qualityRow.AddChild(Ui.Button(q.Name, () =>
            {
                var (ok, message) = _sim.FurniturePlacement.SetQuality(_id, id);
                hud.Alert(message, ok ? AlertLevel.Info : AlertLevel.Warning);
                Refresh();
            }, $"{Ui.Money(ConstructionCostCalculator.FurnitureCost(sim.Db, def, id))} new"));
        }
        Body.AddChild(qualityRow);

        // Items of the same size in the same catalogue section can be swapped in place.
        var alternatives = sim.Db.Furniture.Values
            .Where(f => f.Id != def.Id && f.Category == def.Category && f.Width == def.Width && f.Height == def.Height).ToList();
        if (alternatives.Count > 0)
        {
            var replaceRow = Ui.HBox(4);
            replaceRow.AddChild(Ui.Label("Replace with:"));
            var options = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            foreach (var alt in alternatives) options.AddItem(alt.Name);
            replaceRow.AddChild(options);
            replaceRow.AddChild(Ui.Button("Swap", () =>
            {
                var (ok, message) = _sim.FurniturePlacement.Replace(_id, alternatives[options.Selected].Id);
                hud.Alert(message, ok ? AlertLevel.Info : AlertLevel.Warning);
                if (ok) hud.ShowFurniture(_id);
            }));
            Body.AddChild(replaceRow);
        }
        Refresh();
    }

    private void Rotate()
    {
        var item = _sim.FurnitureById(_id);
        if (item == null) return;
        var (ok, message) = _sim.FurniturePlacement.Move(_id, item.X, item.Y, item.Rotation + 1);
        if (!ok) GameRoot.I.Hud!.Alert("Cannot rotate here: " + message, AlertLevel.Warning);
    }

    public override void Refresh()
    {
        var item = _sim.FurnitureById(_id);
        if (item == null)
        {
            Close();
            return;
        }
        var def = _sim.Db.Furniture[item.DefId];
        var quality = _sim.Db.QualityOrDefault(item.Quality);
        Title = def.Name;
        var room = _sim.RoomById(item.RoomId);
        var occupant = _sim.PatientById(item.OccupantId);
        string text =
            $"In: {(room == null ? "nowhere" : _sim.Db.Rooms[room.DefId].Name)}\n" +
            $"Quality: [b]{quality.Name}[/b]\n" +
            $"Value new: {Ui.Money(ConstructionCostCalculator.FurnitureCost(_sim.Db, def, item.Quality))}\n" +
            $"Upkeep: {Ui.Money(def.MaintenancePerDay * quality.MaintenanceMultiplier)}/day\n" +
            (occupant != null ? $"In use by: {occupant.Name}" : "Not in use");
        if (_text.Text != text) _text.Text = text;
    }
}
