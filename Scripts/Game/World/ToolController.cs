using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Construction;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.World;

public enum ToolMode { Select, BuildRoom, Foundation, Door, PlaceFurniture, MoveFurniture, Resize, Demolish }

/// <summary>
/// Turns mouse input on the map into construction commands and draws the live previews (size, cost and
/// why something is not allowed). All the rules themselves are asked of the simulation.
/// </summary>
public partial class ToolController : Node2D
{
    private const int T = GameRoot.Tile;
    private static readonly Color OkFill = new(0.3f, 0.85f, 0.4f, 0.35f);
    private static readonly Color BadFill = new(0.95f, 0.25f, 0.2f, 0.4f);

    private readonly Simulation _sim;
    private Font _font = null!;

    public ToolMode Mode { get; private set; } = ToolMode.Select;
    public bool Active => Mode != ToolMode.Select;

    private string _roomDefId = "";
    private string _furnitureDefId = "";
    private string _quality = "standard";
    private int _rotation;
    private int _moveId;
    private int _resizeRoomId;
    private int _selectedRoomId, _selectedFurnitureId;

    private bool _dragging;
    private TilePos _dragStart;
    private TileRect? _pendingRect;      // waiting on the confirm dialog
    private TileRect _resizeRect;
    private int _gripLeft, _gripTop, _gripRight, _gripBottom;

    public ToolController(Simulation sim)
    {
        _sim = sim;
        ZIndex = 10;
    }

    public override void _Ready() => _font = ThemeDB.FallbackFont;

    private static UI.Hud Hud => GameRoot.I.Hud!;

    // ---------------------------------------------------------------- starting tools

    public void StartBuildRoom(string defId)
    {
        Reset();
        Mode = ToolMode.BuildRoom;
        _roomDefId = defId;
    }

    public void StartFoundation()
    {
        Reset();
        Mode = ToolMode.Foundation;
    }

    public void StartDoor()
    {
        Reset();
        Mode = ToolMode.Door;
    }

    public void StartDemolish()
    {
        Reset();
        Mode = ToolMode.Demolish;
    }

    public void StartPlaceFurniture(string defId, string quality)
    {
        Reset();
        Mode = ToolMode.PlaceFurniture;
        _furnitureDefId = defId;
        _quality = quality;
    }

    public void StartMoveFurniture(int furnitureId)
    {
        var item = _sim.FurnitureById(furnitureId);
        if (item == null) return;
        Reset();
        Mode = ToolMode.MoveFurniture;
        _moveId = furnitureId;
        _furnitureDefId = item.DefId;
        _rotation = item.Rotation;
    }

    public void StartResize(int roomId)
    {
        var room = _sim.RoomById(roomId);
        if (room == null) return;
        Reset();
        Mode = ToolMode.Resize;
        _resizeRoomId = roomId;
        _resizeRect = room.Rect;
    }

    public void Cancel()
    {
        Reset();
        Hud.SetHint("");
    }

    public void ClearSelection()
    {
        _selectedRoomId = 0;
        _selectedFurnitureId = 0;
        QueueRedraw();
    }

    private void Reset()
    {
        Mode = ToolMode.Select;
        _dragging = false;
        _pendingRect = null;
        _moveId = 0;
        _resizeRoomId = 0;
        _rotation = 0;
        QueueRedraw();
    }

    // ---------------------------------------------------------------- input

    private Vector2 MouseTileF => GetGlobalMousePosition() / T;

    private TilePos MouseTile
    {
        get
        {
            var m = MouseTileF;
            return new TilePos(Mathf.FloorToInt(m.X), Mathf.FloorToInt(m.Y));
        }
    }

    /// <summary>The wall edge nearest the mouse.</summary>
    private EdgePos MouseEdge
    {
        get
        {
            var m = MouseTileF;
            float dx = Math.Abs(m.X - Mathf.Round(m.X)), dy = Math.Abs(m.Y - Mathf.Round(m.Y));
            return dy < dx
                ? new EdgePos(Mathf.FloorToInt(m.X), Mathf.RoundToInt(m.Y), EdgeDir.Horizontal)
                : new EdgePos(Mathf.RoundToInt(m.X), Mathf.FloorToInt(m.Y), EdgeDir.Vertical);
        }
    }

    public override void _Process(double delta)
    {
        UpdateHint();
        QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Hud.DialogOpen || GameRoot.I.Menu.BlocksGame) return;

        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.R } && Mode is ToolMode.PlaceFurniture or ToolMode.MoveFurniture)
        {
            _rotation = (_rotation + 1) & 3;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (e is not InputEventMouseButton mb) return;

        if (mb.ButtonIndex == MouseButton.Right && mb.Pressed)
        {
            if (_dragging) _dragging = false;
            else if (Active)
            {
                Cancel();
                Hud.CloseLeft();
            }
            return;
        }
        if (mb.ButtonIndex != MouseButton.Left) return;

        switch (Mode)
        {
            case ToolMode.Select:
                if (mb.Pressed) ClickSelect();
                break;
            case ToolMode.BuildRoom:
                if (mb.Pressed)
                {
                    _dragging = true;
                    _dragStart = MouseTile;
                }
                else if (_dragging)
                {
                    _dragging = false;
                    FinishRoomDrag(TileRect.FromCorners(_dragStart, MouseTile));
                }
                break;
            case ToolMode.Foundation:
                if (mb.Pressed)
                {
                    _dragging = true;
                    _dragStart = MouseTile;
                }
                else if (_dragging)
                {
                    _dragging = false;
                    var laid = _sim.Construction.BuildFoundation(TileRect.FromCorners(_dragStart, MouseTile));
                    Hud.Alert(laid.Message, laid.Ok ? AlertLevel.Info : AlertLevel.Warning);
                }
                break;
            case ToolMode.Door:
                if (mb.Pressed)
                {
                    var result = _sim.Construction.ToggleDoor(MouseEdge);
                    Hud.Alert(result.Message, result.Ok ? AlertLevel.Info : AlertLevel.Warning);
                }
                break;
            case ToolMode.PlaceFurniture:
                if (mb.Pressed)
                {
                    var t = MouseTile;
                    var (item, message) = _sim.FurniturePlacement.Place(_furnitureDefId, t.X, t.Y, _rotation, _quality);
                    if (item == null) Hud.Alert(message, AlertLevel.Warning);
                }
                break;
            case ToolMode.MoveFurniture:
                if (mb.Pressed)
                {
                    var t = MouseTile;
                    var (ok, message) = _sim.FurniturePlacement.Move(_moveId, t.X, t.Y, _rotation);
                    Hud.Alert(message, ok ? AlertLevel.Info : AlertLevel.Warning);
                    if (ok)
                    {
                        int id = _moveId;
                        Cancel();
                        _selectedFurnitureId = id;
                        Hud.ShowFurniture(id);
                    }
                }
                break;
            case ToolMode.Resize:
                if (mb.Pressed) BeginResizeDrag();
                else if (_dragging)
                {
                    _dragging = false;
                    FinishResize();
                }
                break;
            case ToolMode.Demolish:
                if (mb.Pressed) ClickDemolish();
                break;
        }
    }

    private void ClickSelect()
    {
        var agents = GameRoot.I.Agents!;
        var picked = agents.Pick(GetGlobalMousePosition());
        if (picked is Patient p)
        {
            Hud.ShowPatient(p.Id);
            return;
        }
        if (picked is StaffMember s)
        {
            Hud.ShowStaffMember(s.Id);
            return;
        }

        var t = MouseTile;
        if (!_sim.Grid.InBounds(t.X, t.Y))
        {
            Hud.CloseRight();
            return;
        }
        int idx = _sim.Grid.Index(t.X, t.Y);
        int furnitureId = _sim.Grid.FurnitureAt[idx];
        int roomId = _sim.Grid.RoomAt[idx];
        if (furnitureId != 0)
        {
            Hud.ShowFurniture(furnitureId);
            _selectedFurnitureId = furnitureId;
        }
        else if (roomId != 0)
        {
            Hud.ShowRoom(roomId);
            _selectedRoomId = roomId;
        }
        else
        {
            Hud.CloseRight();
        }
    }

    private void FinishRoomDrag(TileRect rect)
    {
        var check = _sim.Validation.ValidateNew(_roomDefId, rect, "basic");
        // Money is checked again in the dialog against the chosen quality, so ignore it here.
        var reasons = check.Reasons.Where(r => !r.StartsWith("Not enough money")).ToList();
        if (reasons.Count > 0)
        {
            Hud.Alert(reasons[0], AlertLevel.Warning);
            return;
        }
        _pendingRect = rect;
        Hud.ConfirmBuild(_roomDefId, rect, () => _pendingRect = null);
    }

    private void ClickDemolish()
    {
        var t = MouseTile;
        var room = _sim.RoomById(_sim.Grid.RoomIdAt(t.X, t.Y));
        if (room == null)
        {
            var slab = _sim.Construction.FoundationsAt(t).FirstOrDefault();
            if (slab == null) return;
            double slabRefund = slab.W * slab.H * _sim.Db.Settings.FoundationCostPerTile * _sim.Db.Settings.RefundFraction;
            int slabId = slab.Id;
            Hud.Confirm("Break up this foundation?", $"The {slab.W} × {slab.H} m slab will be removed and {UI.Ui.Money(slabRefund)} recovered.", "Remove", () =>
            {
                var removed = _sim.Construction.DemolishFoundation(slabId);
                Hud.Alert(removed.Message, removed.Ok ? AlertLevel.Info : AlertLevel.Warning);
            });
            return;
        }
        var def = _sim.Db.Rooms[room.DefId];
        int patients = _sim.State.Patients.Count(p => _sim.Grid.RoomIdAt(p.Tile.X, p.Tile.Y) == room.Id);
        double refund = ConstructionCostCalculator.RoomCost(_sim.Db, def, room.W * room.H, room.Quality) * _sim.Db.Settings.RefundFraction;
        string text = $"The room and everything in it will be removed. About {UI.Ui.Money(refund)} of the building cost is recovered, plus part of the furniture cost.";
        if (patients > 0) text += $"\n\n{patients} patient(s) are in this room and will have to be moved elsewhere.";
        int id = room.Id;
        Hud.Confirm($"Demolish {def.Name}?", text, "Demolish", () =>
        {
            var result = _sim.Construction.DemolishRoom(id);
            Hud.Alert(result.Message, result.Ok ? AlertLevel.Info : AlertLevel.Warning);
            Hud.CloseRight();
        });
    }

    // ---------------------------------------------------------------- resize

    private void BeginResizeDrag()
    {
        var room = _sim.RoomById(_resizeRoomId);
        if (room == null) { Cancel(); return; }
        var m = MouseTileF;
        var r = _resizeRect;
        const float grab = 1.2f;
        bool withinX = m.X > r.X - grab && m.X < r.Right + grab, withinY = m.Y > r.Y - grab && m.Y < r.Bottom + grab;
        _gripLeft = withinY && Math.Abs(m.X - r.X) < grab ? 1 : 0;
        _gripRight = withinY && _gripLeft == 0 && Math.Abs(m.X - r.Right) < grab ? 1 : 0;
        _gripTop = withinX && Math.Abs(m.Y - r.Y) < grab ? 1 : 0;
        _gripBottom = withinX && _gripTop == 0 && Math.Abs(m.Y - r.Bottom) < grab ? 1 : 0;
        _dragging = _gripLeft + _gripRight + _gripTop + _gripBottom > 0;
        if (!_dragging) Hud.Alert("Drag one of the room's walls or corners to resize it.", AlertLevel.Info);
    }

    private void UpdateResizeDrag()
    {
        var m = MouseTileF;
        int left = _resizeRect.X, top = _resizeRect.Y, right = _resizeRect.Right, bottom = _resizeRect.Bottom;
        if (_gripLeft == 1) left = Math.Min(Mathf.RoundToInt(m.X), right - 1);
        if (_gripRight == 1) right = Math.Max(Mathf.RoundToInt(m.X), left + 1);
        if (_gripTop == 1) top = Math.Min(Mathf.RoundToInt(m.Y), bottom - 1);
        if (_gripBottom == 1) bottom = Math.Max(Mathf.RoundToInt(m.Y), top + 1);
        _resizeRect = new TileRect(left, top, right - left, bottom - top);
    }

    private void FinishResize()
    {
        var room = _sim.RoomById(_resizeRoomId);
        if (room == null) { Cancel(); return; }
        var rect = _resizeRect;
        if (rect == room.Rect) return;
        var result = _sim.Construction.ResizeRoom(room.Id, rect, confirmRemoveFurniture: false);
        if (result.NeedsConfirmation)
        {
            string items = string.Join(", ", result.DisplacedFurniture.Select(f => _sim.Db.Furniture[f.DefId].Name));
            int id = room.Id;
            Hud.Confirm("Furniture will be removed",
                $"{result.Message}: {items}. Half of their cost is recovered. Resize anyway?", "Resize and remove",
                () =>
                {
                    var forced = _sim.Construction.ResizeRoom(id, rect, confirmRemoveFurniture: true);
                    Hud.Alert(forced.Message, forced.Ok ? AlertLevel.Info : AlertLevel.Warning);
                    _resizeRect = _sim.RoomById(id)?.Rect ?? rect;
                },
                () => _resizeRect = room.Rect);
            return;
        }
        Hud.Alert(result.Message, result.Ok ? AlertLevel.Info : AlertLevel.Warning);
        _resizeRect = room.Rect;
    }

    // ---------------------------------------------------------------- hints

    private void UpdateHint()
    {
        string hint = Mode switch
        {
            ToolMode.BuildRoom => $"{_sim.Db.Rooms[_roomDefId].Name}: drag out the room on the grid. Right-click to cancel.",
            ToolMode.Foundation => $"Foundations: drag to lay a concrete slab ({UI.Ui.Money(_sim.Db.Settings.FoundationCostPerTile)}/m²). Rooms built on it later skip the foundation cost. Right-click to finish.",
            ToolMode.Door => $"Doors: click a wall to fit a door ({UI.Ui.Money(_sim.Db.Settings.DoorCost)}), click a door to remove it. Right-click to finish.",
            ToolMode.PlaceFurniture => $"{_sim.Db.Furniture[_furnitureDefId].Name}: click to place, R to rotate. Right-click to finish.",
            ToolMode.MoveFurniture => "Click where the item should go, R to rotate. Right-click to cancel.",
            ToolMode.Resize => "Resize: drag a wall or corner of the highlighted room. Right-click when done.",
            ToolMode.Demolish => "Demolish: click a room, corridor or empty foundation. Right-click to finish.",
            _ => ""
        };
        Hud.SetHint(hint);
    }

    // ---------------------------------------------------------------- drawing

    public override void _Draw()
    {
        if (_selectedRoomId != 0 && Mode == ToolMode.Select && _sim.RoomById(_selectedRoomId) is { } sel)
            DrawRect(RectPx(sel.Rect).Grow(2), new Color(1, 1, 1, 0.9f), false, 3);
        if (_selectedFurnitureId != 0 && Mode == ToolMode.Select && _sim.FurnitureById(_selectedFurnitureId) is { } item)
        {
            var (w, h) = FurnitureGeometry.Size(_sim.Db.Furniture[item.DefId], item.Rotation);
            DrawRect(new Rect2(item.X * T, item.Y * T, w * T, h * T), Colors.White, false, 3);
        }

        switch (Mode)
        {
            case ToolMode.BuildRoom: DrawRoomPreview(); break;
            case ToolMode.Foundation: DrawFoundationPreview(); break;
            case ToolMode.Door: DrawDoorPreview(); break;
            case ToolMode.PlaceFurniture:
            case ToolMode.MoveFurniture: DrawFurniturePreview(); break;
            case ToolMode.Resize: DrawResizePreview(); break;
            case ToolMode.Demolish: DrawDemolishPreview(); break;
        }
    }

    private static Rect2 RectPx(TileRect r) => new(r.X * T, r.Y * T, r.W * T, r.H * T);

    private void DrawRoomPreview()
    {
        var def = _sim.Db.Rooms[_roomDefId];
        if (_pendingRect is { } pending)
        {
            DrawRect(RectPx(pending), new Color(new Color(def.Color), 0.6f));
            DrawRect(RectPx(pending), Colors.White, false, 3);
            return;
        }
        if (!_dragging)
        {
            var t = MouseTile;
            DrawRect(new Rect2(t.X * T, t.Y * T, T, T), new Color(1, 1, 1, 0.35f));
            return;
        }
        var rect = TileRect.FromCorners(_dragStart, MouseTile);
        var check = _sim.Validation.ValidateNew(_roomDefId, rect, "standard");
        DrawRect(RectPx(rect), check.Ok ? OkFill : BadFill);
        DrawRect(RectPx(rect), check.Ok ? new Color(0.2f, 1f, 0.3f) : new Color(1f, 0.3f, 0.25f), false, 3);
        var lines = new List<string> { $"{rect.W} × {rect.H} m  ({rect.Area} m²)   {UI.Ui.Money(check.Cost)}" };
        if (check.FoundationCost > 0) lines.Add($"includes {UI.Ui.Money(check.FoundationCost)} of foundation");
        lines.AddRange(check.Reasons);
        if (check.Ok) lines.Add($"Minimum {def.MinWidth} × {def.MinHeight} m. Release to confirm.");
        DrawTooltip(lines, check.Ok);
    }

    private void DrawFoundationPreview()
    {
        if (!_dragging)
        {
            var t = MouseTile;
            DrawRect(new Rect2(t.X * T, t.Y * T, T, T), new Color(1, 1, 1, 0.35f));
            return;
        }
        var rect = TileRect.FromCorners(_dragStart, MouseTile);
        var check = _sim.Validation.ValidateFoundation(rect);
        DrawRect(RectPx(rect), check.Ok ? new Color(0.85f, 0.84f, 0.8f, 0.6f) : BadFill);
        DrawRect(RectPx(rect), check.Ok ? new Color(0.2f, 1f, 0.3f) : new Color(1f, 0.3f, 0.25f), false, 3);
        int uncovered = _sim.Grid.UncoveredTiles(rect);
        var lines = new List<string> { $"{rect.W} × {rect.H} m   {uncovered} m² new slab   {UI.Ui.Money(check.Cost)}" };
        lines.AddRange(check.Reasons);
        if (check.Ok) lines.Add("Release to lay it.");
        DrawTooltip(lines, check.Ok);
    }

    private void DrawDoorPreview()
    {
        var edge = MouseEdge;
        var (a, b) = MapRenderer.EdgeLine(edge);
        bool existing = _sim.Grid.HasDoor(edge);
        string? problem = existing ? null : _sim.Construction.DoorProblem(edge);
        var color = existing ? new Color(1f, 0.7f, 0.2f) : problem == null ? new Color(0.2f, 1f, 0.3f) : new Color(1f, 0.3f, 0.25f);
        DrawLine(a, b, color, 8);
        if (existing) DrawTooltip(new List<string> { "Click to remove this door" }, true);
        else if (problem != null && _sim.Grid.HasWall(edge)) DrawTooltip(new List<string> { problem }, false);
    }

    private void DrawFurniturePreview()
    {
        var def = _sim.Db.Furniture[_furnitureDefId];
        var t = MouseTile;
        var check = _sim.FurniturePlacement.Validate(_furnitureDefId, t.X, t.Y, _rotation, _moveId);
        var fill = check.Ok ? OkFill : BadFill;
        foreach (var tile in FurnitureGeometry.Footprint(def, t.X, t.Y, _rotation))
        {
            DrawRect(new Rect2(tile.X * T + 2, tile.Y * T + 2, T - 4, T - 4), new Color(new Color(def.Color), 0.75f));
            DrawRect(new Rect2(tile.X * T, tile.Y * T, T, T), fill);
        }
        // The tiles people stand on to use it must stay clear.
        foreach (var (tile, role) in FurnitureGeometry.AccessTiles(def, t.X, t.Y, _rotation))
        {
            var centre = new Vector2((tile.X + 0.5f) * T, (tile.Y + 0.5f) * T);
            DrawArc(centre, 9, 0, Mathf.Tau, 16, role == "staff" ? new Color(1, 1, 1, 0.9f) : new Color(1f, 0.9f, 0.3f, 0.9f), 2);
        }
        var lines = new List<string>();
        if (Mode == ToolMode.PlaceFurniture)
            lines.Add($"{def.Name}  {UI.Ui.Money(ConstructionCostCalculator.FurnitureCost(_sim.Db, def, _quality))}");
        if (!check.Ok) lines.Add(check.Reason);
        if (lines.Count > 0) DrawTooltip(lines, check.Ok);
    }

    private void DrawResizePreview()
    {
        var room = _sim.RoomById(_resizeRoomId);
        if (room == null) return;
        if (_dragging) UpdateResizeDrag();
        var rect = _resizeRect;
        var check = _sim.Validation.ValidateResize(room, rect);
        bool changed = rect != room.Rect;
        var outline = !changed ? Colors.White : check.Ok ? new Color(0.2f, 1f, 0.3f) : new Color(1f, 0.3f, 0.25f);
        if (changed) DrawRect(RectPx(rect), check.Ok ? OkFill : BadFill);
        DrawRect(RectPx(rect), outline, false, 4);
        var px = RectPx(rect);
        foreach (var handle in new[]
                 {
                     px.Position, new Vector2(px.End.X, px.Position.Y), px.End, new Vector2(px.Position.X, px.End.Y),
                     new Vector2(px.GetCenter().X, px.Position.Y), new Vector2(px.GetCenter().X, px.End.Y),
                     new Vector2(px.Position.X, px.GetCenter().Y), new Vector2(px.End.X, px.GetCenter().Y)
                 })
            DrawRect(new Rect2(handle - new Vector2(6, 6), new Vector2(12, 12)), outline);
        foreach (var f in check.DisplacedFurniture)
        {
            var (w, h) = FurnitureGeometry.Size(_sim.Db.Furniture[f.DefId], f.Rotation);
            DrawRect(new Rect2(f.X * T, f.Y * T, w * T, h * T), new Color(1f, 0.2f, 0.2f, 0.7f));
        }
        if (!changed) return;
        var lines = new List<string>
        {
            $"{rect.W} × {rect.H} m  ({rect.Area} m²)   " + (check.Cost >= 0 ? $"costs {UI.Ui.Money(check.Cost)}" : $"refunds {UI.Ui.Money(-check.Cost)}")
        };
        lines.AddRange(check.Reasons);
        if (check.DisplacedFurniture.Count > 0) lines.Add($"{check.DisplacedFurniture.Count} item(s) (in red) will no longer fit");
        DrawTooltip(lines, check.Ok);
    }

    private void DrawDemolishPreview()
    {
        var t = MouseTile;
        var room = _sim.RoomById(_sim.Grid.RoomIdAt(t.X, t.Y));
        if (room == null)
        {
            var slab = _sim.Construction.FoundationsAt(t).FirstOrDefault();
            if (slab == null) return;
            DrawRect(RectPx(slab.Rect), BadFill);
            DrawRect(RectPx(slab.Rect), new Color(1f, 0.3f, 0.25f), false, 3);
            return;
        }
        DrawRect(RectPx(room.Rect), BadFill);
        DrawRect(RectPx(room.Rect), new Color(1f, 0.3f, 0.25f), false, 3);
    }

    /// <summary>A text box beside the cursor that stays the same size on screen whatever the zoom.</summary>
    private void DrawTooltip(List<string> lines, bool ok)
    {
        float zoom = GameRoot.I.Camera.Zoom.X;
        const int size = 15;
        float width = lines.Max(l => _font.GetStringSize(l, HorizontalAlignment.Left, -1, size).X) + 16;
        float height = lines.Count * (size + 6) + 10;
        DrawSetTransform(GetGlobalMousePosition() + new Vector2(18, 18) / zoom, 0, Vector2.One / zoom);
        DrawRect(new Rect2(0, 0, width, height), new Color(0.05f, 0.08f, 0.1f, 0.92f));
        DrawRect(new Rect2(0, 0, width, height), ok ? new Color(0.3f, 0.85f, 0.4f) : new Color(0.95f, 0.35f, 0.3f), false, 2);
        for (int i = 0; i < lines.Count; i++)
        {
            var color = i == 0 ? Colors.White : ok ? new Color(0.75f, 0.85f, 0.9f) : new Color(1f, 0.6f, 0.55f);
            DrawString(_font, new Vector2(8, 8 + size + i * (size + 6) - 2), lines[i], HorizontalAlignment.Left, -1, size, color);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
