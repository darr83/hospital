using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Construction;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>
/// Draws the plot in the approved "Realistic Detailed" style: textured floors with department colours,
/// lighting, shadowed walls, coloured door frames, windows, furniture and room names painted on the
/// corridor floor. It only redraws when the layout changes.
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
    private Painter _p = null!;

    public bool ShowGrid { get; set; } = true;

    public MapRenderer(Simulation sim)
    {
        _sim = sim;
        ZIndex = 0;
    }

    public override void _Ready()
    {
        _font = ThemeDB.FallbackFont;
        TextureRepeat = TextureRepeatEnum.Enabled;
        TextureFilter = TextureFilterEnum.Linear;
        _p = new Painter(this)
        {
            Font = _font,
            Bold = new FontVariation { BaseFont = _font, VariationEmbolden = 0.9f, SpacingGlyph = 1 }
        };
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
        _p.Reset();
        var s = _sim.Db.Settings;
        int w = s.MapWidth, h = s.MapHeight;
        var all = new Rect2(-T * 4, -T * 4, (w + 8) * T, (h + 8) * T);
        Tiled("grass", new Color("#7fa463"), all);

        // The public road along the bottom of the plot, where patients, staff and ambulances arrive.
        int roadY = h - s.RoadRows;
        Tiled("tarmac", new Color("#55585e"), new Rect2(-T * 4, roadY * T, (w + 8) * T, s.RoadRows * T));
        DrawRect(new Rect2(-T * 4, roadY * T - 3, (w + 8) * T, 3), new Color("#a9a59d"));
        for (int x = 0; x < w; x += 2)
            DrawRect(new Rect2(x * T + 8, (roadY + s.RoadRows / 2f) * T - 2, T - 6, 4), new Color(1, 1, 1, 0.55f));
        var entrance = _sim.SiteEntrance;
        DrawRect(new Rect2((entrance.X - 1) * T, (roadY - 0.35f) * T, 3 * T, 0.35f * T), new Color("#d9c27a"));
        DrawString(_font, new Vector2((entrance.X - 4) * T, (roadY - 0.55f) * T), "SITE ENTRANCE", HorizontalAlignment.Center, 9 * T, 14, new Color(1, 1, 1, 0.85f));

        DrawFoundations();
        foreach (var room in _sim.State.Rooms) DrawFloor(room);
        foreach (var room in _sim.State.Rooms) DrawLights(room);

        if (ShowGrid)
        {
            var line = new Color(0, 0, 0, 0.045f);
            for (int x = 0; x <= w; x++) DrawLine(new Vector2(x * T, 0), new Vector2(x * T, h * T), line, 1);
            for (int y = 0; y <= h; y++) DrawLine(new Vector2(0, y * T), new Vector2(w * T, y * T), line, 1);
        }
        var area = _sim.Validation.BuildableArea;
        DrawRect(new Rect2(area.X * T, area.Y * T, area.W * T, area.H * T), new Color(1, 1, 1, 0.25f), false, 2);

        foreach (var f in _sim.State.Furniture) DrawFurniture(f);
        _p.Reset();
        DrawWallsAndDoors();
        DrawBedSpaces();
        DrawFloorSigns();
        _p.Reset();
        foreach (var room in _sim.State.Rooms) DrawRoomStatus(room);
    }

    /// <summary>Fills a rectangle with a surface texture, aligned to the world so neighbouring areas join up.</summary>
    private void Tiled(string kind, Color colour, Rect2 rect) =>
        DrawTextureRectRegion(Surfaces.Get(kind, colour), rect, rect);

    /// <summary>Concrete slabs not yet built on: paving with a kerb where the slab meets the grass.</summary>
    private void DrawFoundations()
    {
        var grid = _sim.Grid;
        var paving = new Color("#cbc6bd");
        var kerb = new Color("#a9a59d");
        for (int y = 0; y < grid.Height; y++)
        {
            int runStart = -1;
            for (int x = 0; x <= grid.Width; x++)
            {
                bool on = x < grid.Width && grid.FoundationAt[grid.Index(x, y)];
                if (on && runStart < 0) runStart = x;
                if (!on && runStart >= 0)
                {
                    Tiled("paving", paving, new Rect2(runStart * T, y * T, (x - runStart) * T, T));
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
        if (room.Status == RoomStatus.UnderConstruction)
        {
            Tiled("tarmac", new Color("#a7a49d"), rect);
            // Builder's hazard stripes while the room is under construction.
            for (float d = -rect.Size.Y; d < rect.Size.X; d += 24)
            {
                var a = new Vector2(rect.Position.X + Math.Max(d, 0), rect.Position.Y + Math.Max(-d, 0));
                float len = Math.Min(rect.Size.X - Math.Max(d, 0), rect.Size.Y - Math.Max(-d, 0));
                if (len > 0) DrawLine(a, a + new Vector2(len, len), new Color(1f, 0.8f, 0.1f, 0.35f), 3);
            }
            return;
        }
        string kind = def.Floor switch { "lobby" or "corridor" or "vinyl" => "vinyl", var k => k };
        Tiled(kind, new Color(def.FloorColor), rect);
        if (def.IsOutdoor) return;
        // Vinyl coving: a soft shade where the floor meets the walls, then the department colour band.
        DrawRect(rect.Grow(-0.08f * T), new Color(0, 0, 0, 0.10f), false, 0.16f * T);
        if (def.Accent != "")
            DrawRect(rect.Grow(-0.17f * T), new Color(new Color(def.Accent), 0.75f), false, 0.1f * T);
    }

    /// <summary>Pools of ceiling light every few metres, which give the floors their depth.</summary>
    private void DrawLights(Room room)
    {
        var def = _sim.Db.Rooms[room.DefId];
        if (def.IsOutdoor || room.Status == RoomStatus.UnderConstruction) return;
        var tex = Surfaces.Light;
        float step = def.IsCorridor ? 5 : 4;
        int nx = Math.Max(1, (int)Math.Round(room.W / step)), ny = Math.Max(1, (int)Math.Round(room.H / step));
        for (int i = 0; i < nx; i++)
        for (int j = 0; j < ny; j++)
        {
            var c = new Vector2(room.X + room.W * (i + 0.5f) / nx, room.Y + room.H * (j + 0.5f) / ny) * T;
            DrawTextureRect(tex, new Rect2(c - Vector2.One * 2.6f * T, Vector2.One * 5.2f * T), false);
        }
    }

    /// <summary>Curtains and wall-mounted bed-head fittings, drawn over the walls they hang on.</summary>
    private void DrawBedSpaces()
    {
        _p.Reset();
        foreach (var group in _sim.State.Furniture.GroupBy(f => f.RoomId))
        {
            var room = _sim.RoomById(group.Key);
            if (room == null) continue;
            int beds = group.Count(f => _sim.Db.Furniture[f.DefId].Category == "Beds");
            foreach (var f in group) FurnitureArt.DrawBedSpace(_p, _sim.Db.Furniture[f.DefId], f, room.Rect, beds);
        }
        _p.Reset();
    }

    private void DrawFurniture(FurnitureInstance f)
    {
        var def = _sim.Db.Furniture[f.DefId];
        if (!def.Blocking && def.Category == "Outdoor")
        {
            _p.Reset();
            var (fw, fh) = FurnitureGeometry.Size(def, f.Rotation);
            var rect = new Rect2(f.X * T, f.Y * T, fw * T, fh * T);
            // Floor markings (for example an ambulance parking space) are painted lines people can walk over.
            var yellow = new Color("#f2c41c");
            DrawRect(rect.Grow(-4), yellow, false, 0.12f * T);
            DrawLabel(def.Label, rect, yellow, 15);
            return;
        }
        FurnitureArt.Draw(_p, def, f);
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

    private bool IsExterior(EdgePos e)
    {
        var grid = _sim.Grid;
        var (a, b) = Sides(e);
        return grid.RoomIdAt(a.X, a.Y) == 0 || grid.RoomIdAt(b.X, b.Y) == 0;
    }

    /// <summary>The tiles either side of an edge: above/below for horizontal edges, left/right for vertical ones.</summary>
    private static (TilePos A, TilePos B) Sides(EdgePos e) =>
        e.Dir == EdgeDir.Horizontal ? (new TilePos(e.X, e.Y - 1), new TilePos(e.X, e.Y)) : (new TilePos(e.X - 1, e.Y), new TilePos(e.X, e.Y));

    private void DrawWallsAndDoors()
    {
        var grid = _sim.Grid;
        var walls = new List<(EdgePos Edge, bool Door, bool Ext)>();
        for (int y = 0; y <= grid.Height; y++)
        for (int x = 0; x <= grid.Width; x++)
        {
            var top = new EdgePos(x, y, EdgeDir.Horizontal);
            if (x < grid.Width && grid.HasWall(top)) walls.Add((top, grid.HasDoor(top), IsExterior(top)));
            var left = new EdgePos(x, y, EdgeDir.Vertical);
            if (y < grid.Height && grid.HasWall(left)) walls.Add((left, grid.HasDoor(left), IsExterior(left)));
        }
        // Painted in passes like the mockups: a soft shadow, a dark outline, the pale wall top, a highlight.
        float Thick(bool ext) => (ext ? 0.26f : 0.14f) * T;
        foreach (var (e, door, ext) in walls)
            if (!door) Segment(e, Thick(ext) + 4, new Color(0, 0, 0, 0.16f), new Vector2(1.5f, 2.5f));
        foreach (var (e, door, ext) in walls)
            if (!door) Segment(e, Thick(ext) + 1.6f, new Color("#3b414a"), Vector2.Zero);
        foreach (var (e, door, ext) in walls)
            if (!door) Segment(e, Thick(ext), new Color("#e4e6e8"), Vector2.Zero);
        foreach (var (e, door, ext) in walls)
            if (!door) Segment(e, (ext ? 0.07f : 0.04f) * T, new Color(1, 1, 1, 0.6f), Vector2.Zero, square: false);
        foreach (var (e, door, ext) in walls)
        {
            if (door) DrawDoor(e);
            else if (ext && WantsWindow(e)) DrawWindow(e);
        }
    }

    private void Segment(EdgePos e, float width, Color colour, Vector2 offset, bool square = true)
    {
        var (a, b) = EdgeLine(e);
        var dir = (b - a).Normalized();
        var pad = square ? dir * width / 2 : Vector2.Zero;
        DrawLine(a - pad + offset, b + pad + offset, colour, width);
    }

    private bool WantsWindow(EdgePos e)
    {
        var (a, b) = Sides(e);
        int id = _sim.Grid.RoomIdAt(a.X, a.Y);
        if (id == 0) id = _sim.Grid.RoomIdAt(b.X, b.Y);
        var room = _sim.RoomById(id);
        if (room == null) return false;
        var def = _sim.Db.Rooms[room.DefId];
        if (def.IsOutdoor || def.Function is "lab" or "blood") return false;
        int k = e.Dir == EdgeDir.Horizontal ? e.X : e.Y;
        return k % 4 is 1 or 2;
    }

    private void DrawWindow(EdgePos e)
    {
        var (a, b) = EdgeLine(e);
        var dir = (b - a).Normalized();
        var n = new Vector2(-dir.Y, dir.X);
        DrawLine(a, b, new Color("#9fc4d6"), 0.2f * T);
        var frame = new Color("#5d7f93");
        DrawLine(a + n * 2, b + n * 2, frame, 1);
        DrawLine(a - n * 2, b - n * 2, frame, 1);
        DrawLine(a - n * 4, a + n * 4, frame, 2);
        DrawLine(b - n * 4, b + n * 4, frame, 2);
    }

    /// <summary>The department colour of whichever room the door leads into (not the corridor side).</summary>
    private Color? DoorAccent(EdgePos e)
    {
        var (a, b) = Sides(e);
        foreach (var t in new[] { a, b })
        {
            var room = _sim.RoomById(_sim.Grid.RoomIdAt(t.X, t.Y));
            if (room != null && _sim.Db.Rooms[room.DefId].Accent is { Length: > 0 } accent) return new Color(accent);
        }
        return null;
    }

    private void DrawDoor(EdgePos e)
    {
        var (a, b) = EdgeLine(e);
        var dir = (b - a).Normalized();
        var n = new Vector2(-dir.Y, dir.X);
        var frame = DoorAccent(e) ?? new Color("#8e98a3");
        // Frame posts in the department colour.
        foreach (var post in new[] { a + dir * 2, b - dir * 2 })
        {
            DrawRect(new Rect2(post - new Vector2(Math.Abs(dir.X) * 2 + Math.Abs(n.X) * 3.5f, Math.Abs(dir.Y) * 2 + Math.Abs(n.Y) * 3.5f),
                new Vector2(Math.Abs(dir.X) * 4 + Math.Abs(n.X) * 7, Math.Abs(dir.Y) * 4 + Math.Abs(n.Y) * 7)), frame);
        }
        // Two closed leaves of pale wood, each with a vision panel.
        var mid = (a + b) / 2;
        var leaf = new Color("#c9b391");
        foreach (var (from, to) in new[] { (a + dir * 4, mid - dir * 0.5f), (mid + dir * 0.5f, b - dir * 4) })
        {
            DrawLine(from, to, new Color("#7a6a52"), 3.4f);
            DrawLine(from, to, leaf, 2.4f);
            var len = (to - from).Length();
            DrawLine(from + dir * len * 0.3f, from + dir * len * 0.7f, new Color(0.59f, 0.78f, 0.88f, 0.95f), 1.4f);
        }
    }

    /// <summary>
    /// Room names painted on the corridor floor outside each room's door, parallel to the door, with the top
    /// of the lettering towards the room and a chevron pointing in.
    /// </summary>
    private void DrawFloorSigns()
    {
        var counts = new Dictionary<string, int>();
        var seen = new Dictionary<string, int>();
        foreach (var r in _sim.State.Rooms) counts[r.DefId] = counts.GetValueOrDefault(r.DefId) + 1;
        foreach (var room in _sim.State.Rooms.OrderBy(r => r.Y).ThenBy(r => r.X))
        {
            var def = _sim.Db.Rooms[room.DefId];
            if (def.IsCorridor || def.IsOutdoor || room.Status == RoomStatus.UnderConstruction) continue;
            seen[room.DefId] = seen.GetValueOrDefault(room.DefId) + 1;
            string name = (def.SignName != "" ? def.SignName : def.Name).ToUpperInvariant() + (counts[room.DefId] > 1 ? $" {seen[room.DefId]}" : "");
            var colour = def.Accent != "" ? new Color(def.Accent) : new Color("#5b6b80");
            var door = SignDoor(room);
            if (door == null)
            {
                var (ifs, itw) = Fit(name, room.W - 0.4f);
                Sign(name, colour, room.X + room.W / 2f, room.Y + room.H / 2f, 0, ifs, itw);
                continue;
            }
            var (e, towardRoom) = door.Value;
            var (pa, pb) = EdgeLine(e);
            var mid = (pa + pb) / 2 / T;
            var at = mid - towardRoom * 0.52f;
            float deg = Mathf.RadToDeg(Mathf.Atan2(towardRoom.Y, towardRoom.X)) + 90;
            // The sign fits within the room's frontage so neighbouring signs never overlap; the chevron stays at the door.
            bool horizontal = e.Dir == EdgeDir.Horizontal;
            float start = horizontal ? room.X : room.Y, length = horizontal ? room.W : room.H;
            var (fs, tw) = Fit(name, length - 0.3f);
            float along = Math.Clamp(horizontal ? at.X : at.Y, start + 0.15f + tw / 2, start + length - 0.15f - tw / 2);
            var centre = horizontal ? new Vector2(along, at.Y) : new Vector2(at.X, along);
            Sign(name, colour, centre.X, centre.Y, deg, fs, tw);
            _p.At(at.X, at.Y, deg, () =>
                _p.Poly(new[] { new Vector2(-0.15f, -0.3f), new Vector2(0, -0.43f), new Vector2(0.15f, -0.3f) }, colour));
        }
    }

    private (float Size, float Width) Fit(string text, float maxWidth)
    {
        float fs = 0.32f;
        while (fs > 0.17f && _p.TextWidth(text, fs) + 0.34f > maxWidth) fs -= 0.01f;
        return (fs, Math.Min(maxWidth, _p.TextWidth(text, fs) + 0.34f));
    }

    /// <summary>The room's door to use for its sign, preferring one onto a corridor, and the direction into the room.</summary>
    private (EdgePos Edge, Vector2 TowardRoom)? SignDoor(Room room)
    {
        (EdgePos, Vector2)? fallback = null;
        foreach (var d in _sim.State.Doors)
        {
            var e = new EdgePos(d.X, d.Y, d.Dir);
            var (a, b) = Sides(e);
            int ra = _sim.Grid.RoomIdAt(a.X, a.Y), rb = _sim.Grid.RoomIdAt(b.X, b.Y);
            if (ra != room.Id && rb != room.Id) continue;
            var outside = ra == room.Id ? b : a;
            var toward = e.Dir == EdgeDir.Horizontal ? new Vector2(0, ra == room.Id ? -1 : 1) : new Vector2(ra == room.Id ? -1 : 1, 0);
            var other = _sim.RoomById(_sim.Grid.RoomIdAt(outside.X, outside.Y));
            if (other != null && _sim.Db.Rooms[other.DefId].IsCorridor) return (e, toward);
            fallback ??= (e, toward);
        }
        return fallback;
    }

    private void Sign(string text, Color colour, float x, float y, float deg, float fs, float tw)
    {
        _p.At(x, y, deg, () =>
        {
            _p.R(-tw / 2, -0.25f, tw, 0.5f, 0.05f, new Color(colour, 0.92f), 0, false);
            var edge = new Color(1, 1, 1, 0.85f);
            _p.L(-tw / 2 + 0.05f, -0.2f, tw / 2 - 0.05f, -0.2f, edge, 0.025f);
            _p.L(-tw / 2 + 0.05f, 0.2f, tw / 2 - 0.05f, 0.2f, edge, 0.025f);
            _p.L(-tw / 2 + 0.05f, -0.2f, -tw / 2 + 0.05f, 0.2f, edge, 0.025f);
            _p.L(tw / 2 - 0.05f, -0.2f, tw / 2 - 0.05f, 0.2f, edge, 0.025f);
            _p.Text(text, 0, 0.01f, fs, Colors.White);
        });
    }

    private void DrawRoomStatus(Room room)
    {
        if (room.Status == RoomStatus.Operational) return;
        var def = _sim.Db.Rooms[room.DefId];
        if (def.IsCorridor && room.Status != RoomStatus.UnderConstruction) return;
        var rect = new Rect2(room.X * T, room.Y * T, room.W * T, room.H * T);
        string status = RoomOperationalSystem.StatusText(room.Status);
        var badge = room.Status == RoomStatus.UnderConstruction ? new Color("#b7791f") : new Color("#c53030");
        float width = Math.Min(rect.Size.X - 4, _font.GetStringSize(status, HorizontalAlignment.Left, -1, 11).X + 12);
        var box = new Rect2(rect.GetCenter().X - width / 2, rect.GetCenter().Y - 8, width, 17);
        DrawRect(box, badge);
        DrawString(_font, new Vector2(box.Position.X, box.Position.Y + 13), status, HorizontalAlignment.Center, width, 11, Colors.White);
    }

    public static (Vector2 A, Vector2 B) EdgeLine(EdgePos e)
    {
        var a = new Vector2(e.X * T, e.Y * T);
        return (a, e.Dir == EdgeDir.Horizontal ? a + new Vector2(T, 0) : a + new Vector2(0, T));
    }
}
