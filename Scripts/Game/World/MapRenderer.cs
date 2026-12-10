using System;
using BlueprintHospital.Sim.Construction;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>
/// Draws the plot: grass, road, grid, room floors, walls, doors and furniture. Everything is placeholder
/// art drawn from the data files' colours and labels. It only redraws when the layout changes.
/// </summary>
public partial class MapRenderer : Node2D
{
    private const int T = GameRoot.Tile;
    private static readonly Color Grass = new("#5f9150");
    private static readonly Color GrassEdge = new("#4f7d43");
    private static readonly Color Road = new("#4a4d52");
    private static readonly Color WallColor = new("#2f3640");
    private static readonly Color DoorColor = new("#8d5a2b");

    private readonly Simulation _sim;
    private Font _font = null!;

    public bool ShowGrid { get; set; } = true;

    public MapRenderer(Simulation sim)
    {
        _sim = sim;
        ZIndex = 0;
    }

    public override void _Ready()
    {
        _font = ThemeDB.FallbackFont;
        _sim.Events.Subscribe<GridChangedEvent>(_ => QueueRedraw());
        _sim.Events.Subscribe<RoomStatusChangedEvent>(_ => QueueRedraw());
    }

    public static Color Hex(string hex, float alpha = 1f)
    {
        var c = new Color(hex);
        c.A = alpha;
        return c;
    }

    public override void _Draw()
    {
        var s = _sim.Db.Settings;
        int w = s.MapWidth, h = s.MapHeight;
        DrawRect(new Rect2(-T * 4, -T * 4, (w + 8) * T, (h + 8) * T), GrassEdge);
        DrawRect(new Rect2(0, 0, w * T, h * T), Grass);

        // The public road along the bottom of the plot, where patients, staff and ambulances arrive.
        int roadY = h - s.RoadRows;
        DrawRect(new Rect2(-T * 4, roadY * T, (w + 8) * T, s.RoadRows * T), Road);
        for (int x = 0; x < w; x += 2)
            DrawRect(new Rect2(x * T + 8, (roadY + s.RoadRows / 2f) * T - 2, T - 6, 4), new Color(1, 1, 1, 0.55f));
        var entrance = _sim.SiteEntrance;
        DrawRect(new Rect2((entrance.X - 1) * T, (roadY - 0.35f) * T, 3 * T, 0.35f * T), new Color("#d9c27a"));
        DrawString(_font, new Vector2((entrance.X - 4) * T, (roadY - 0.55f) * T), "SITE ENTRANCE", HorizontalAlignment.Center, 9 * T, 14, new Color(1, 1, 1, 0.85f));

        DrawFoundations();
        foreach (var room in _sim.State.Rooms) DrawFloor(room);

        if (ShowGrid)
        {
            var line = new Color(0, 0, 0, 0.07f);
            for (int x = 0; x <= w; x++) DrawLine(new Vector2(x * T, 0), new Vector2(x * T, h * T), line, 1);
            for (int y = 0; y <= h; y++) DrawLine(new Vector2(0, y * T), new Vector2(w * T, y * T), line, 1);
        }
        var area = _sim.Validation.BuildableArea;
        DrawRect(new Rect2(area.X * T, area.Y * T, area.W * T, area.H * T), new Color(1, 1, 1, 0.25f), false, 2);

        foreach (var f in _sim.State.Furniture) DrawFurniture(f);
        DrawWallsAndDoors();
        foreach (var room in _sim.State.Rooms) DrawRoomLabel(room);
    }

    /// <summary>Concrete slabs: a pale grey surface with a darker kerb where the slab meets the grass.</summary>
    private void DrawFoundations()
    {
        var grid = _sim.Grid;
        var slab = new Color("#cfccc4");
        var kerb = new Color("#9c978c");
        for (int y = 0; y < grid.Height; y++)
        {
            int runStart = -1;
            for (int x = 0; x <= grid.Width; x++)
            {
                bool on = x < grid.Width && grid.FoundationAt[grid.Index(x, y)];
                if (on && runStart < 0) runStart = x;
                if (!on && runStart >= 0)
                {
                    DrawRect(new Rect2(runStart * T, y * T, (x - runStart) * T, T), slab);
                    runStart = -1;
                }
            }
        }
        for (int y = 0; y < grid.Height; y++)
        for (int x = 0; x < grid.Width; x++)
        {
            if (!grid.FoundationAt[grid.Index(x, y)]) continue;
            bool Bare(int nx, int ny) => !grid.InBounds(nx, ny) || !grid.FoundationAt[grid.Index(nx, ny)];
            if (Bare(x, y - 1)) DrawRect(new Rect2(x * T, y * T, T, 3), kerb);
            if (Bare(x, y + 1)) DrawRect(new Rect2(x * T, (y + 1) * T - 3, T, 3), kerb);
            if (Bare(x - 1, y)) DrawRect(new Rect2(x * T, y * T, 3, T), kerb);
            if (Bare(x + 1, y)) DrawRect(new Rect2((x + 1) * T - 3, y * T, 3, T), kerb);
        }
    }

    private void DrawFloor(Room room)
    {
        var def = _sim.Db.Rooms[room.DefId];
        var rect = new Rect2(room.X * T, room.Y * T, room.W * T, room.H * T);
        var color = new Color(def.Color);
        if (room.Status == RoomStatus.UnderConstruction)
        {
            DrawRect(rect, color.Lerp(new Color("#8a8f98"), 0.6f));
            // Builder's hazard stripes while the room is under construction.
            for (float d = -rect.Size.Y; d < rect.Size.X; d += 24)
            {
                var a = new Vector2(rect.Position.X + Math.Max(d, 0), rect.Position.Y + Math.Max(-d, 0));
                float len = Math.Min(rect.Size.X - Math.Max(d, 0), rect.Size.Y - Math.Max(-d, 0));
                if (len > 0) DrawLine(a, a + new Vector2(len, len), new Color(1f, 0.8f, 0.1f, 0.35f), 3);
            }
        }
        else
        {
            DrawRect(rect, color);
        }
        if (def.IsOutdoor)
            DrawRect(rect.Grow(-2), new Color(1, 1, 1, 0.6f), false, 2);
    }

    private void DrawFurniture(FurnitureInstance f)
    {
        var def = _sim.Db.Furniture[f.DefId];
        var (fw, fh) = FurnitureGeometry.Size(def, f.Rotation);
        var rect = new Rect2(f.X * T, f.Y * T, fw * T, fh * T);
        var color = new Color(def.Color);
        if (!def.Blocking && def.Category != "Outdoor")
        {
            // Seats and other small items people can walk past: drawn smaller than solid furniture.
            var seat = rect.Grow(-6);
            DrawRect(seat, color);
            DrawRect(seat, color.Darkened(0.4f), false, 2);
            DrawRect(new Rect2(seat.Position, new Vector2(seat.Size.X, 4)), color.Darkened(0.4f));
            DrawLabel(def.Label, rect, color.Luminance > 0.55f ? new Color(0, 0, 0, 0.8f) : new Color(1, 1, 1, 0.92f), 10);
            return;
        }
        if (!def.Blocking)
        {
            // Floor markings (for example an ambulance parking space) are outlines people can walk over.
            DrawRect(rect.Grow(-4), new Color(1f, 0.85f, 0.2f, 0.9f), false, 3);
            DrawLabel(def.Label, rect, new Color(1f, 0.9f, 0.4f), 13);
            return;
        }
        var body = rect.Grow(-3);
        DrawRect(body, color);
        DrawRect(body, color.Darkened(0.45f), false, 2);
        if (def.Category == "Beds")
        {
            // A pillow at the head end so beds read as beds.
            var head = FurnitureGeometry.Transform(def, f.X, f.Y, f.Rotation, 0, 0);
            DrawRect(new Rect2(head.X * T + 8, head.Y * T + 6, T - 16, T - 18), new Color(1, 1, 1, 0.85f));
        }
        // Quality pip: bronze for Basic, none for Standard, gold for Advanced.
        if (f.Quality == "basic") DrawCircle(body.Position + new Vector2(6, 6), 3.5f, new Color("#a0622d"));
        else if (f.Quality == "advanced") DrawCircle(body.Position + new Vector2(6, 6), 3.5f, new Color("#ffd54a"));
        DrawLabel(def.Label, rect, color.Luminance > 0.55f ? new Color(0, 0, 0, 0.8f) : new Color(1, 1, 1, 0.92f), 10);
    }

    private void DrawLabel(string text, Rect2 rect, Color color, int size)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (rect.Size.X >= rect.Size.Y)
        {
            DrawString(_font, new Vector2(rect.Position.X, rect.Position.Y + rect.Size.Y / 2 + size * 0.35f), text,
                HorizontalAlignment.Center, rect.Size.X, size, color);
        }
        else
        {
            // Tall items get their label along the long side.
            DrawSetTransform(new Vector2(rect.Position.X + rect.Size.X / 2 + size * 0.35f, rect.Position.Y + rect.Size.Y), -Mathf.Pi / 2, Vector2.One);
            DrawString(_font, Vector2.Zero, text, HorizontalAlignment.Center, rect.Size.Y, size, color);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
    }

    private void DrawWallsAndDoors()
    {
        var grid = _sim.Grid;
        for (int y = 0; y <= grid.Height; y++)
        {
            for (int x = 0; x <= grid.Width; x++)
            {
                var top = new EdgePos(x, y, EdgeDir.Horizontal);
                if (x < grid.Width && grid.HasWall(top))
                    DrawEdge(top, grid.HasDoor(top));
                var left = new EdgePos(x, y, EdgeDir.Vertical);
                if (y < grid.Height && grid.HasWall(left))
                    DrawEdge(left, grid.HasDoor(left));
            }
        }
    }

    public static (Vector2 A, Vector2 B) EdgeLine(EdgePos e)
    {
        var a = new Vector2(e.X * T, e.Y * T);
        return (a, e.Dir == EdgeDir.Horizontal ? a + new Vector2(T, 0) : a + new Vector2(0, T));
    }

    private void DrawEdge(EdgePos edge, bool door)
    {
        var (a, b) = EdgeLine(edge);
        if (!door)
        {
            var pad = (b - a).Normalized() * 2;
            DrawLine(a - pad, b + pad, WallColor, 5);
            return;
        }
        // A doorway: short wall stubs either side, with the door drawn open.
        var dir = (b - a).Normalized();
        DrawLine(a - dir * 2, a + dir * 3, WallColor, 5);
        DrawLine(b - dir * 3, b + dir * 2, WallColor, 5);
        DrawLine(a + dir * 3, b - dir * 3, new Color(DoorColor, 0.35f), 3);
        var normal = new Vector2(-dir.Y, dir.X);
        DrawLine(a + dir * 3, a + dir * 3 + (dir * 0.55f + normal * 0.6f).Normalized() * (T - 8), DoorColor, 3);
    }

    private void DrawRoomLabel(Room room)
    {
        var def = _sim.Db.Rooms[room.DefId];
        if (def.IsCorridor) return;
        var rect = new Rect2(room.X * T, room.Y * T, room.W * T, room.H * T);
        int size = room.W >= 5 ? 14 : 11;
        string name = def.Name;
        float textWidth = _font.GetStringSize(name, HorizontalAlignment.Left, -1, size).X;
        if (textWidth > rect.Size.X - 8 && name.StartsWith("A&E ")) name = name[4..];
        textWidth = Math.Min(rect.Size.X - 4, _font.GetStringSize(name, HorizontalAlignment.Left, -1, size).X);
        // A name plate in the middle of the floor, where furniture rarely sits.
        var plate = new Rect2(rect.GetCenter().X - textWidth / 2 - 6, rect.GetCenter().Y - size / 2f - 5, textWidth + 12, size + 8);
        DrawRect(plate, new Color(0.08f, 0.11f, 0.15f, 0.72f));
        DrawString(_font, new Vector2(plate.Position.X + 6, plate.Position.Y + size + 2), name, HorizontalAlignment.Center, textWidth, size, Colors.White);
        if (room.Status == RoomStatus.Operational) return;

        string status = RoomOperationalSystem.StatusText(room.Status);
        var badge = room.Status == RoomStatus.UnderConstruction ? new Color("#b7791f") : new Color("#c53030");
        float width = Math.Min(rect.Size.X - 4, _font.GetStringSize(status, HorizontalAlignment.Left, -1, 11).X + 12);
        var box = new Rect2(rect.GetCenter().X - width / 2, plate.End.Y + 2, width, 17);
        DrawRect(box, badge);
        DrawString(_font, new Vector2(box.Position.X, box.Position.Y + 13), status, HorizontalAlignment.Center, width, 11, Colors.White);
    }
}
