using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Construction;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>
/// The parts the map is made of. Ground, Grid and Canopy are drawn straight to the screen (they are cheap).
/// Floor, Furniture and Walls are drawn off screen, one block of the plot at a time, into a picture which is
/// then shown; TreeSheet paints the handful of tree pictures that every tree on the plot is stamped from.
/// </summary>
public enum MapLayer { Root, Ground, Grid, Floor, Furniture, Walls, Canopy, Vehicles, TreeSheet }

public partial class MapRenderer
{
    private const int ChunkTiles = 16;
    /// <summary>Picture pixels per tile: twice the world's, so the map stays sharp when zoomed in.</summary>
    private const int BakeDensity = 64;
    /// <summary>How far beyond its walls a room can show (light), and the most tiles an item and its surroundings cover.</summary>
    private const int RoomMargin = 3, ItemMargin = 8;
    private const float K = Surfaces.Density / (float)T;
    private const int Around = 40;
    private static readonly Color WallTop = new("#e9ebed");
    private static readonly Color WallLine = new("#39404a");
    private static readonly Color BrickA = new("#c39a72");
    private static readonly Color BrickB = new("#b4865e");

    private readonly MapLayer _layer;
    private readonly Vector2I _chunk;
    private bool _showGrid = true;

    // Root only.
    private readonly Dictionary<Vector2I, ulong> _signatures = new();
    private readonly Dictionary<Vector2I, BakedChunk> _chunks = new();
    private Baker _baker = null!;
    private MapRenderer _grid = null!, _canopy = null!, _vehicles = null!;
    private bool _stale = true;
    private bool _far;

    /// <summary>True while parts of the map are still being painted (straight after loading or a big change).</summary>
    public bool Busy => _stale || _baker.Busy;

    /// <summary>Whether the faint one-metre grid is drawn over the ground and floors.</summary>
    public bool ShowGrid
    {
        get => _showGrid;
        set
        {
            _showGrid = value;
            _grid.Visible = value;
            _stale = true;
        }
    }

    private MapRenderer(Simulation sim, MapLayer layer, Vector2I chunk) : this(sim)
    {
        _layer = layer;
        _chunk = chunk;
        ZIndex = layer is MapLayer.Canopy or MapLayer.Vehicles ? 6 : 0;
        if (layer == MapLayer.Canopy)
        {
            // The tree pictures were painted off screen, so their colours are already multiplied by their transparency.
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha };
        }
    }

    private void BuildParts()
    {
        AddChild(new MapRenderer(_sim, MapLayer.Ground, Vector2I.Zero) { Name = "Ground" });
        _grid = new MapRenderer(_sim, MapLayer.Grid, Vector2I.Zero) { Name = "Grid" };
        AddChild(_grid);
        _canopy = new MapRenderer(_sim, MapLayer.Canopy, Vector2I.Zero) { Name = "Canopy" };
        AddChild(_canopy);
        _vehicles = new MapRenderer(_sim, MapLayer.Vehicles, Vector2I.Zero) { Name = "Vehicles" };
        AddChild(_vehicles);
        AddChild(new DoorLayer(_sim, this));
        _baker = new Baker { Name = "Baker" };
        AddChild(_baker);
        if (_treeAtlas == null)
            _baker.Request("trees", new Vector2I(TreeCell * 4, TreeCell * 4), new Transform2D(0, Vector2.One * TreeScale, 0, Vector2.Zero),
                () => new Node2D[] { new MapRenderer(_sim, MapLayer.TreeSheet, Vector2I.Zero) },
                texture => { _treeAtlas = texture; _canopy.QueueRedraw(); }, () => -1f);
    }

    public override void _Process(double delta)
    {
        if (_layer != MapLayer.Root) return;
        bool far = GameRoot.I.Camera.Zoom.X < 0.8f;
        if (far != _far)
        {
            _far = far;
            foreach (var chunk in _chunks.Values) chunk.Distant(far);
        }
        if (!_stale) return;
        _stale = false;
        _canopy.QueueRedraw();
        _vehicles.QueueRedraw();
        Rescan();
    }

    // ---------------------------------------------------------------- blocks of the map kept as pictures

    private static ulong Mix(ulong h, long v) => (h ^ (ulong)v) * 1099511628211UL;

    /// <summary>
    /// Works out, for every block of the plot, a fingerprint of everything its picture shows. Blocks whose
    /// fingerprint has changed are painted again; the rest keep the picture they have.
    /// </summary>
    private void Rescan()
    {
        var grid = _sim.Grid;
        var labels = SignLabels();
        var doors = new Dictionary<int, long>();
        foreach (var room in _sim.State.Rooms)
            doors[room.Id] = SignDoor(room) is { } d ? d.Edge.X * 4096L + d.Edge.Y * 2 + (d.Edge.Dir == EdgeDir.Horizontal ? 1 : 0) : -1;

        for (int cy = 0; cy * ChunkTiles < grid.Height; cy++)
        for (int cx = 0; cx * ChunkTiles < grid.Width; cx++)
        {
            var c = new Vector2I(cx, cy);
            int x0 = cx * ChunkTiles, y0 = cy * ChunkTiles;
            ulong h = 1469598103934665603UL;
            bool content = false;
            for (int y = Math.Max(0, y0 - RoomMargin); y <= Math.Min(grid.Height, y0 + ChunkTiles + RoomMargin); y++)
            for (int x = Math.Max(0, x0 - RoomMargin); x <= Math.Min(grid.Width, x0 + ChunkTiles + RoomMargin); x++)
            {
                int id = grid.RoomIdAt(x, y);
                bool slab = grid.InBounds(x, y) && grid.FoundationAt[grid.Index(x, y)];
                var across = new EdgePos(x, y, EdgeDir.Horizontal);
                var down = new EdgePos(x, y, EdgeDir.Vertical);
                int bits = (slab ? 1 : 0) | (grid.HasWall(across) ? 2 : 0) | (grid.HasDoor(across) ? 4 : 0) | (grid.HasWall(down) ? 8 : 0) | (grid.HasDoor(down) ? 16 : 0);
                h = Mix(h, id * 32L + bits);
                if ((id != 0 || slab) && x >= x0 - 1 && x <= x0 + ChunkTiles && y >= y0 - 1 && y <= y0 + ChunkTiles) content = true;
            }
            foreach (var room in _sim.State.Rooms)
            {
                if (!Near(c, room.X, room.Y, room.W, room.H, RoomMargin)) continue;
                h = Mix(h, room.Id);
                h = Mix(h, room.X * 1000003L + room.Y * 10007L + room.W * 101L + room.H);
                h = Mix(h, (int)room.Status);
                h = Mix(h, room.DefId.GetHashCode());
                h = Mix(h, labels.GetValueOrDefault(room.Id, "").GetHashCode());
                h = Mix(h, doors.GetValueOrDefault(room.Id, -1));
            }
            foreach (var f in _sim.State.Furniture)
            {
                if (!Near(c, f.X - 2, f.Y - 2, ItemMargin, ItemMargin, 0)) continue;
                h = Mix(h, f.Id);
                h = Mix(h, f.X * 100003L + f.Y * 8L + (f.Rotation & 3));
                h = Mix(h, f.DefId.GetHashCode());
            }
            h = Mix(h, (_showGrid ? 1 : 0) + WallStyle * 2);
            if (!content) h = 0;
            if (_signatures.GetValueOrDefault(c) == h) continue;
            _signatures[c] = h;
            if (!content)
            {
                _baker.Cancel(c);
                if (_chunks.Remove(c, out var old)) old.QueueFree();
                continue;
            }
            float scale = BakeDensity / (float)T;
            var view = new Transform2D(0, Vector2.One * scale, 0, -new Vector2(x0, y0) * T * scale);
            var centre = new Vector2(x0 + ChunkTiles / 2f, y0 + ChunkTiles / 2f) * T;
            _baker.Request(c, Vector2I.One * ChunkTiles * BakeDensity, view,
                () => new Node2D[]
                {
                    new MapRenderer(_sim, MapLayer.Floor, c) { _showGrid = _showGrid },
                    new MapRenderer(_sim, MapLayer.Furniture, c),
                    new MapRenderer(_sim, MapLayer.Walls, c)
                },
                texture => ShowChunk(c, texture),
                () => centre.DistanceSquaredTo(GameRoot.I.Camera.Position));
        }
    }

    private void ShowChunk(Vector2I c, ImageTexture texture)
    {
        if (_signatures.GetValueOrDefault(c) == 0) return;
        if (!_chunks.TryGetValue(c, out var node))
        {
            node = new BakedChunk(new Rect2(c.X * ChunkTiles * T, c.Y * ChunkTiles * T, ChunkTiles * T, ChunkTiles * T)) { Name = $"Block_{c.X}_{c.Y}" };
            _chunks[c] = node;
            AddChild(node);
            node.Distant(_far);
        }
        node.Show(texture);
    }

    /// <summary>Whether a rectangle of tiles comes within margin tiles of the given block.</summary>
    private static bool Near(Vector2I chunk, int x, int y, int w, int h, int margin)
    {
        int x0 = chunk.X * ChunkTiles - margin, y0 = chunk.Y * ChunkTiles - margin;
        int x1 = (chunk.X + 1) * ChunkTiles + margin, y1 = (chunk.Y + 1) * ChunkTiles + margin;
        return x < x1 && x + w > x0 && y < y1 && y + h > y0;
    }

    /// <summary>Whether this block's picture includes the item whose top-left tile is (x, y).</summary>
    private bool Owns(int x, int y) => Near(_chunk, x - 2, y - 2, ItemMargin, ItemMargin, 0);

    /// <summary>Whether this block's picture includes any of the room (or what it casts margin tiles beyond its walls).</summary>
    private bool OwnsRoom(Room room, int margin) => Near(_chunk, room.X, room.Y, room.W, room.H, margin);

    /// <summary>Fills a rectangle with a surface texture, aligned to the world so neighbouring areas join up.</summary>
    private void Tiled(string kind, Color colour, Rect2 rect) =>
        DrawTextureRectRegion(Surfaces.Get(kind, colour), rect, new Rect2(rect.Position * K, rect.Size * K));

    /// <summary>A four-cornered patch that fades from one colour at its first edge to another at the far edge.</summary>
    private void Fade(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color near, Color far) =>
        DrawPolygon(new[] { a, b, c, d }, new[] { near, near, far, far });

    // ---------------------------------------------------------------- ground

    private void DrawGround()
    {
        var s = _sim.Db.Settings;
        int w = s.MapWidth, h = s.MapHeight;
        var all = new Rect2(-T * Around, -T * Around, (w + 2 * Around) * T, (h + 2 * Around) * T);
        Tiled("grass", new Color("#7fa463"), all);
        DrawRoad(all, w, h, s.RoadRows);
        var area = _sim.Validation.BuildableArea;
        DrawRect(new Rect2(area.X * T, area.Y * T, area.W * T, area.H * T), new Color(1, 1, 1, 0.22f), false, 2);
        DrawEntranceSign(h - s.RoadRows);
    }

    /// <summary>One block's foundations, floors, lighting and daylight, in that order so light falls across every floor.</summary>
    private void DrawFloors()
    {
        DrawFoundations();
        foreach (var room in _sim.State.Rooms) if (OwnsRoom(room, RoomMargin)) DrawFloor(room);
        foreach (var room in _sim.State.Rooms) if (OwnsRoom(room, RoomMargin)) DrawLights(room);
        foreach (var room in _sim.State.Rooms) if (OwnsRoom(room, RoomMargin)) DrawDaylight(room);
        int x0 = _chunk.X * ChunkTiles, y0 = _chunk.Y * ChunkTiles;
        if (_showGrid) DrawGridLines(x0, y0, Math.Min(_sim.Grid.Width, x0 + ChunkTiles), Math.Min(_sim.Grid.Height, y0 + ChunkTiles));
    }

    private void DrawGridLines(int x0, int y0, int x1, int y1)
    {
        var line = new Color(0, 0, 0, 0.04f);
        for (int x = x0; x <= x1; x++) DrawLine(new Vector2(x * T, y0 * T), new Vector2(x * T, y1 * T), line, 1);
        for (int y = y0; y <= y1; y++) DrawLine(new Vector2(x0 * T, y * T), new Vector2(x1 * T, y * T), line, 1);
    }

    /// <summary>The public road along the bottom of the plot, where patients, staff and ambulances arrive.</summary>
    private void DrawRoad(Rect2 all, int w, int h, int rows)
    {
        float left = all.Position.X, width = all.Size.X, top = (h - rows) * T, bottom = h * T;
        var kerb = new Color("#c2beb6");
        var yellow = new Color("#e3bd1e");
        // A soft shade where the verge drops to the road, then the carriageway.
        Fade(new Vector2(left, top - 0.5f * T), new Vector2(left + width, top - 0.5f * T), new Vector2(left + width, top), new Vector2(left, top), new Color(0, 0, 0, 0), new Color(0, 0, 0, 0.14f));
        Tiled("tarmac", new Color("#55585e"), new Rect2(left, top, width, rows * T));
        // Far pavement and the grass verge beyond it.
        Tiled("paving", new Color("#bdb8ae"), new Rect2(left, bottom, width, 1.4f * T));
        DrawRect(new Rect2(left, bottom + 1.4f * T, width, 2), new Color(0, 0, 0, 0.18f));
        foreach (float y in new[] { top, bottom - 0.14f * T })
        {
            DrawRect(new Rect2(left, y, width, 0.14f * T), kerb);
            DrawRect(new Rect2(left, y, width, 1), new Color(1, 1, 1, 0.5f));
            DrawRect(new Rect2(left, y + 0.14f * T - 1, width, 1), new Color(0, 0, 0, 0.25f));
        }
        // Double yellow lines along both kerbs, and the dashed centre line.
        foreach (float y in new[] { top + 0.24f * T, top + 0.36f * T, bottom - 0.3f * T, bottom - 0.42f * T })
            DrawRect(new Rect2(left, y, width, 0.06f * T), new Color(yellow, 0.9f));
        float mid = (top + bottom) / 2;
        for (int x = -Around; x < w + Around; x += 3)
            DrawRect(new Rect2(x * T + 8, mid - 1.5f, 1.4f * T, 3), new Color(1, 1, 1, 0.7f));

        // The way in: a dropped kerb with buff tactile paving, and a yellow box keeping the junction clear.
        var entrance = _sim.SiteEntrance;
        var gap = new Rect2((entrance.X - 1) * T, top - 0.45f * T, 3 * T, 0.45f * T + 0.14f * T);
        DrawRect(gap, new Color("#d6b673"));
        DrawRect(gap, new Color("#8d7440"), false, 1);
        for (float bx = gap.Position.X + 5; bx < gap.End.X - 3; bx += 6.4f)
        for (float by = gap.Position.Y + 4; by < gap.End.Y - 2; by += 6.4f)
            DrawCircle(new Vector2(bx, by), 1.5f, new Color("#b8964f"));
        var box = new Rect2((entrance.X - 1) * T, top + 0.5f * T, 3 * T, rows * T - T);
        DrawRect(box, new Color(yellow, 0.85f), false, 2);
        for (float d = 0; d < box.Size.X + box.Size.Y; d += 12)
        {
            var from = new Vector2(box.Position.X + Math.Min(d, box.Size.X), box.Position.Y + Math.Max(0, d - box.Size.X));
            var to = new Vector2(box.Position.X + Math.Max(0, d - box.Size.Y), box.Position.Y + Math.Min(d, box.Size.Y));
            DrawLine(from, to, new Color(yellow, 0.6f), 1.2f);
        }
    }

    /// <summary>An NHS-blue board on two posts beside the way in, with the hospital's name.</summary>
    private void DrawEntranceSign(int roadY)
    {
        var entrance = _sim.SiteEntrance;
        string name = _sim.State.HospitalName;
        float tw = Math.Max(4.2f, _p.TextWidth(name, 0.34f) + 0.7f);
        float x = entrance.X - 2.2f - tw, y = roadY - 2.1f;
        _p.Reset();
        _p.R(x + 0.25f, y + 0.5f, 0.12f, 0.9f, 0.02f, new Color("#7d8791"), 3);
        _p.R(x + tw - 0.37f, y + 0.5f, 0.12f, 0.9f, 0.02f, new Color("#7d8791"), 3);
        _p.G(x, y, tw, 1.05f, 0.06f, new Color("#0a6fd0"), new Color("#00529f"), false, 8);
        _p.R(x + 0.08f, y + 0.08f, tw - 0.16f, 0.89f, 0.04f, new Color(1, 1, 1, 0.0f));
        _p.Text(name, x + tw / 2, y + 0.33f, 0.34f, Colors.White);
        _p.R(x + 0.2f, y + 0.6f, 0.9f, 0.3f, 0.03f, new Color("#da291c"), 0, false);
        _p.Text("A&E", x + 0.65f, y + 0.75f, 0.2f, Colors.White);
        _p.Text("Main entrance", x + 2.25f, y + 0.75f, 0.2f, Colors.White, false);
        _p.Poly(new[] { new Vector2(x + tw - 0.7f, y + 0.66f), new Vector2(x + tw - 0.4f, y + 0.75f), new Vector2(x + tw - 0.7f, y + 0.84f) }, Colors.White);
        _p.L(x + tw - 1.0f, y + 0.75f, x + tw - 0.65f, y + 0.75f, Colors.White, 0.05f);
        _p.Reset();
    }

    /// <summary>Concrete slabs not yet built on: paving with a raised kerb where the slab meets the grass.</summary>
    private void DrawFoundations()
    {
        var grid = _sim.Grid;
        var paving = new Color("#cbc6bd");
        int fx0 = Math.Max(0, _chunk.X * ChunkTiles - 1), fy0 = Math.Max(0, _chunk.Y * ChunkTiles - 1);
        int fx1 = Math.Min(grid.Width, (_chunk.X + 1) * ChunkTiles + 1), fy1 = Math.Min(grid.Height, (_chunk.Y + 1) * ChunkTiles + 1);
        for (int y = fy0; y < fy1; y++)
        {
            int runStart = -1;
            for (int x = fx0; x <= fx1; x++)
            {
                bool on = x < fx1 && grid.FoundationAt[grid.Index(x, y)];
                if (on && runStart < 0) runStart = x;
                if (!on && runStart >= 0)
                {
                    Tiled("paving", paving, new Rect2(runStart * T, y * T, (x - runStart) * T, T));
                    runStart = -1;
                }
            }
        }
        var kerb = new Color("#b4afa6");
        var lip = new Color(1, 1, 1, 0.45f);
        var shade = new Color(0, 0, 0, 0.16f);
        var clear = new Color(0, 0, 0, 0);
        for (int y = fy0; y < fy1; y++)
        for (int x = fx0; x < fx1; x++)
        {
            if (!grid.FoundationAt[grid.Index(x, y)]) continue;
            bool Bare(int nx, int ny) => !grid.InBounds(nx, ny) || !grid.FoundationAt[grid.Index(nx, ny)];
            float px = x * T, py = y * T;
            if (Bare(x, y - 1)) { DrawRect(new Rect2(px, py, T, 4), kerb); DrawRect(new Rect2(px, py, T, 1), lip); }
            if (Bare(x - 1, y)) { DrawRect(new Rect2(px, py, 4, T), kerb); DrawRect(new Rect2(px, py, 1, T), lip); }
            if (Bare(x, y + 1))
            {
                DrawRect(new Rect2(px, py + T - 4, T, 4), kerb);
                Fade(new Vector2(px, py + T), new Vector2(px + T, py + T), new Vector2(px + T + 3, py + T + 7), new Vector2(px + 3, py + T + 7), shade, clear);
            }
            if (Bare(x + 1, y))
            {
                DrawRect(new Rect2(px + T - 4, py, 4, T), kerb);
                Fade(new Vector2(px + T, py), new Vector2(px + T, py + T), new Vector2(px + T + 6, py + T + 3), new Vector2(px + T + 6, py + 3), shade, clear);
            }
        }
    }

    private void DrawFloor(Room room)
    {
        var def = _sim.Db.Rooms[room.DefId];
        var rect = new Rect2(room.X * T, room.Y * T, room.W * T, room.H * T);
        if (room.Status == RoomStatus.UnderConstruction)
        {
            DrawBuildingSite(room, rect);
            return;
        }
        string kind = def.Floor switch { "lobby" or "corridor" or "vinyl" => "vinyl", var k => k };
        Tiled(kind, new Color(def.FloorColor), rect);
        // Corridors and outdoor areas are plain floor with nothing round the edge.
        if (def.IsOutdoor || def.IsCorridor) return;

        // Soft shade where the floor runs under the walls, so rooms read as enclosed spaces.
        float d = 0.55f * T;
        var dark = new Color(0.08f, 0.1f, 0.16f, def.IsCorridor ? 0.10f : 0.15f);
        var clear = new Color(dark, 0);
        Vector2 tl = rect.Position, tr = new(rect.End.X, rect.Position.Y), br = rect.End, bl = new(rect.Position.X, rect.End.Y);
        Fade(tl, tr, tr + new Vector2(-d, d), tl + new Vector2(d, d), dark, clear);
        Fade(br, bl, bl + new Vector2(d, -d), br + new Vector2(-d, -d), dark, clear);
        Fade(bl, tl, tl + new Vector2(d, d), bl + new Vector2(d, -d), dark, clear);
        Fade(tr, br, br + new Vector2(-d, -d), tr + new Vector2(-d, d), dark, clear);

        // Coved skirting, then the department colour band set into the floor.
        DrawRect(rect.Grow(-0.045f * T), new Color(0, 0, 0, 0.13f), false, 0.09f * T);
        if (def.Accent != "")
        {
            var accent = new Color(def.Accent);
            DrawRect(rect.Grow(-0.17f * T), new Color(accent, 0.8f), false, 0.09f * T);
            DrawRect(rect.Grow(-0.225f * T), new Color(accent.Darkened(0.3f), 0.35f), false, 1);
        }
    }

    /// <summary>A room still being built: bare concrete, hazard stripes round the edge and the builders' materials.</summary>
    private void DrawBuildingSite(Room room, Rect2 rect)
    {
        Tiled("concrete", new Color("#b4b1a9"), rect);
        for (float d = -rect.Size.Y; d < rect.Size.X; d += 26)
        {
            var a = new Vector2(rect.Position.X + Math.Max(d, 0), rect.Position.Y + Math.Max(-d, 0));
            float len = Math.Min(rect.Size.X - Math.Max(d, 0), rect.Size.Y - Math.Max(-d, 0));
            if (len > 0) DrawLine(a, a + new Vector2(len, len), new Color(1f, 0.78f, 0.1f, 0.3f), 3);
        }
        DrawRect(rect.Grow(-2), new Color(0.95f, 0.72f, 0.05f, 0.85f), false, 3);
        if (room.W < 3 || room.H < 3) return;
        _p.Reset();
        // A pallet of blocks, a stack of plasterboard and a couple of cones.
        float x = room.X + 0.5f, y = room.Y + 0.5f;
        _p.R(x, y, 1.1f, 0.9f, 0.02f, new Color("#a8814f"), 5);
        for (int i = 0; i < 3; i++)
        for (int j = 0; j < 2; j++)
            _p.R(x + 0.06f + i * 0.34f, y + 0.07f + j * 0.4f, 0.3f, 0.34f, 0.02f, (i + j) % 2 == 0 ? new Color("#b9bcc0") : new Color("#a9adb2"));
        float bx = room.X + room.W - 1.9f, by = room.Y + room.H - 1.1f;
        _p.R(bx, by, 1.4f, 0.7f, 0.01f, new Color("#e6e3da"), 5);
        _p.R(bx + 0.05f, by - 0.05f, 1.4f, 0.7f, 0.01f, new Color("#efede6"), 2);
        _p.L(bx + 0.05f, by + 0.2f, bx + 1.45f, by + 0.2f, new Color("#3f7fbf"), 0.03f);
        foreach (var (cx, cy) in new[] { (room.X + room.W - 0.6f, room.Y + 0.6f), (room.X + 0.6f, room.Y + room.H - 0.6f) })
        {
            _p.R(cx - 0.17f, cy - 0.17f, 0.34f, 0.34f, 0.03f, new Color("#e8590c"), 3);
            _p.C(cx, cy, 0.12f, new Color("#ff7a1a"));
            _p.C(cx, cy, 0.075f, Colors.White, false, false);
            _p.C(cx, cy, 0.04f, new Color("#ff7a1a"), false, false);
        }
        _p.Reset();
    }

    /// <summary>Daylight falling across the floor from each outside window.</summary>
    private void DrawDaylight(Room room)
    {
        var def = _sim.Db.Rooms[room.DefId];
        if (def.IsOutdoor || room.Status == RoomStatus.UnderConstruction) return;
        var grid = _sim.Grid;
        var sun = new Color(1f, 0.97f, 0.86f, 0.26f);
        var clear = new Color(sun, 0);
        float reach = Math.Min(2.2f, Math.Min(room.W, room.H) * 0.6f) * T, splay = 0.35f * T;
        void Beam(EdgePos e, Vector2 into)
        {
            if (!grid.HasWall(e) || grid.HasDoor(e) || !IsExterior(e) || !WantsWindow(e)) return;
            var (a, b) = EdgeLine(e);
            var along = (b - a).Normalized();
            a += into * 0.13f * T;
            b += into * 0.13f * T;
            Fade(a, b, b + into * reach + along * splay, a + into * reach - along * splay, sun, clear);
        }
        for (int x = room.X; x < room.X + room.W; x++)
        {
            Beam(new EdgePos(x, room.Y, EdgeDir.Horizontal), Vector2.Down);
            Beam(new EdgePos(x, room.Y + room.H, EdgeDir.Horizontal), Vector2.Up);
        }
        for (int y = room.Y; y < room.Y + room.H; y++)
        {
            Beam(new EdgePos(room.X, y, EdgeDir.Vertical), Vector2.Right);
            Beam(new EdgePos(room.X + room.W, y, EdgeDir.Vertical), Vector2.Left);
        }
    }

    // ---------------------------------------------------------------- trees

    private static uint Hash(int x, int y, int salt)
    {
        uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(salt * 83492791);
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        return h;
    }

    private static float Rand(int x, int y, int salt) => (Hash(x, y, salt) & 0xffff) / 65535f;

    /// <summary>
    /// Trees and shrubs on the open grass and around the site boundary. They stand clear of anything built, so
    /// laying foundations nearby clears them, and their canopies are drawn above people walking beneath.
    /// </summary>
    private void DrawCanopy()
    {
        var s = _sim.Db.Settings;
        var grid = _sim.Grid;
        int w = s.MapWidth, h = s.MapHeight, roadY = h - s.RoadRows;
        var entrance = _sim.SiteEntrance;
        const int cell = 6, ring = 16;
        _p.Reset();
        for (int gy = -ring; gy < h + ring; gy += cell)
        for (int gx = -ring; gx < w + ring; gx += cell)
        {
            bool inside = gx >= 0 && gy >= 0 && gx + cell <= w && gy + cell <= h;
            if (Rand(gx, gy, 1) > (inside ? 0.5f : 0.85f)) continue;
            float x = gx + 0.8f + Rand(gx, gy, 2) * (cell - 1.6f), y = gy + 0.8f + Rand(gx, gy, 3) * (cell - 1.6f);
            bool shrub = Rand(gx, gy, 4) < 0.28f;
            float r = shrub ? 0.5f + Rand(gx, gy, 5) * 0.35f : 1.25f + Rand(gx, gy, 5) * 1.0f;
            if (y + r > roadY - 1.2f && y - r < h + 2.2f) continue;
            if (Math.Abs(x - entrance.X) < 4 + r && y > roadY - 30) continue;
            if (!ClearOfBuildings(grid, x, y, r + (shrub ? 1.5f : 3f))) continue;
            if (_treeAtlas == null) continue;
            // Every tree is stamped from one of a few painted pictures, sized to suit.
            int kind = (int)(Hash(gx, gy, 6) % 10);
            int row = shrub ? 0 : kind == 0 ? 1 : kind < 4 ? 2 : 3, col = (int)(Hash(gx, gy, 15) % 4);
            DrawTextureRectRegion(_treeAtlas, new Rect2((x - TreeLead * r) * T, (y - TreeLead * r) * T, TreeSpan * r * T, TreeSpan * r * T),
                new Rect2(col * TreeCell, row * TreeCell, TreeCell, TreeCell));
        }
    }

    /// <summary>An ambulance stands in each bay, drawn over the people getting in and out of it.</summary>
    private void DrawVehicles()
    {
        _p.Reset();
        foreach (var f in _sim.State.Furniture)
            if (f.DefId == "ambulance_parking") FurnitureRenderer.Ambulance(_p, _sim.Db.Furniture[f.DefId], f);
        _p.Reset();
    }

    // Tree pictures: four kinds (shrub, copper beech, lime, oak) by four shapes, each painted for a tree of
    // radius TreeRadius tiles. A picture spans TreeSpan radii, starting TreeLead radii up and left of the trunk,
    // which leaves room for the shadow that falls down and to the right.
    private const int TreeCell = 512;
    private const float TreeRadius = 1.6f, TreeSpan = 3.2f, TreeLead = 1.27f;
    private const float TreeScale = TreeCell / (TreeSpan * TreeRadius * T);
    private static ImageTexture? _treeAtlas;

    private void DrawTreeSheet()
    {
        _p.Reset();
        for (int row = 0; row < 4; row++)
        for (int col = 0; col < 4; col++)
        {
            float x = (col * TreeSpan + TreeLead) * TreeRadius, y = (row * TreeSpan + TreeLead) * TreeRadius;
            int kind = row == 1 ? 0 : row == 2 ? 2 : 6;
            DrawTree(x, y, TreeRadius, kind, 37 + row * 11 + col * 5, row == 0);
        }
        _p.Reset();
    }

    private static bool ClearOfBuildings(HospitalGrid grid, float x, float y, float reach)
    {
        for (int ty = (int)MathF.Floor(y - reach); ty <= (int)MathF.Floor(y + reach); ty++)
        for (int tx = (int)MathF.Floor(x - reach); tx <= (int)MathF.Floor(x + reach); tx++)
            if (grid.InBounds(tx, ty) && (grid.FoundationAt[grid.Index(tx, ty)] || grid.RoomIdAt(tx, ty) != 0)) return false;
        return true;
    }

    private void DrawTree(float x, float y, float r, int kind, int seed, bool shrub)
    {
        // Oak, lime, the occasional copper beech; shrubs are a darker evergreen.
        Color deep, mid, light;
        if (shrub) (deep, mid, light) = (new Color("#2f5f33"), new Color("#3f7a40"), new Color("#5a9a52"));
        else if (kind == 0) (deep, mid, light) = (new Color("#5a3327"), new Color("#7d4634"), new Color("#a0604a"));
        else if (kind < 4) (deep, mid, light) = (new Color("#3f7436"), new Color("#5b9647"), new Color("#84bb62"));
        else (deep, mid, light) = (new Color("#2f6233"), new Color("#44833f"), new Color("#69a857"));
        var shade = Surfaces.RoundShade;
        DrawSetTransformMatrix(Transform2D.Identity);
        float sr = r * 1.45f * T;
        DrawTextureRect(shade, new Rect2((x + r * 0.28f) * T - sr, (y + r * 0.4f) * T - sr, sr * 2, sr * 2), false);
        int blobs = shrub ? 6 : 9;
        for (int i = 0; i < blobs; i++)
        {
            float a = i * Mathf.Tau / blobs + Rand(seed, i, 7) * 0.6f, d = r * (0.42f + Rand(seed, i, 8) * 0.16f);
            _p.C(x + Mathf.Cos(a) * d, y + Mathf.Sin(a) * d, r * 0.5f, deep, false, false);
        }
        _p.C(x, y, r * 0.72f, deep, false, false);
        for (int i = 0; i < blobs; i++)
        {
            float a = i * Mathf.Tau / blobs + 0.4f + Rand(seed, i, 9) * 0.7f, d = r * (0.18f + Rand(seed, i, 10) * 0.34f);
            _p.C(x + Mathf.Cos(a) * d - r * 0.06f, y + Mathf.Sin(a) * d - r * 0.08f, r * (0.3f + Rand(seed, i, 11) * 0.12f), mid, false, false);
        }
        for (int i = 0; i < blobs - 2; i++)
        {
            float a = i * Mathf.Tau / (blobs - 2) + 1.1f + Rand(seed, i, 12), d = r * (0.1f + Rand(seed, i, 13) * 0.3f);
            _p.C(x + Mathf.Cos(a) * d - r * 0.2f, y + Mathf.Sin(a) * d - r * 0.24f, r * (0.14f + Rand(seed, i, 14) * 0.1f), new Color(light, 0.85f), false, false);
        }
    }

    // ---------------------------------------------------------------- walls, windows and door frames

    private readonly record struct WallRun(Vector2 A, Vector2 B, bool Ext, Vector2 Out, float PadA, float PadB);

    /// <summary>Whether an edge carries a solid wall, whether that wall is an outside one, and which way is out.</summary>
    private bool Solid(EdgePos e, out bool ext, out int outward)
    {
        ext = false;
        outward = -1;
        var grid = _sim.Grid;
        if (!grid.HasWall(e) || grid.HasDoor(e)) return false;
        var (a, b) = Sides(e);
        bool aOut = grid.RoomIdAt(a.X, a.Y) == 0, bOut = grid.RoomIdAt(b.X, b.Y) == 0;
        ext = aOut || bOut;
        outward = aOut ? -1 : 1;
        return true;
    }

    private void DrawWallsAndDoors()
    {
        if (_layer != MapLayer.Walls) return;
        var grid = _sim.Grid;
        // One tile beyond the block each way, so walls, shadows and door frames on its border are whole.
        int x0 = Math.Max(0, _chunk.X * ChunkTiles - 1), y0 = Math.Max(0, _chunk.Y * ChunkTiles - 1);
        int x1 = Math.Min(grid.Width + 1, (_chunk.X + 1) * ChunkTiles + 1);
        int y1 = Math.Min(grid.Height + 1, (_chunk.Y + 1) * ChunkTiles + 1);
        var runs = new List<WallRun>();
        var windows = new List<(EdgePos Edge, int Out)>();
        var doors = new List<EdgePos>();

        float Corner(bool ext, bool towardOut, bool towardIn) => !ext ? 0 : towardOut ? -1 : towardIn ? 1 : 0;

        // Straight stretches of wall are joined up and drawn as one piece.
        for (int y = y0; y < y1; y++)
        {
            int start = -1; bool runExt = false; int runOut = 0;
            for (int x = x0; x <= x1; x++)
            {
                var e = new EdgePos(x, y, EdgeDir.Horizontal);
                bool ee = false; int oo = 0;
                bool on = x < x1 && x < grid.Width && Solid(e, out ee, out oo);
                if (x < x1 && x < grid.Width && grid.HasDoor(e)) doors.Add(e);
                if (on && ee && WantsWindow(e)) windows.Add((e, oo));
                if (start >= 0 && (!on || ee != runExt || oo != runOut))
                {
                    runs.Add(HorizontalRun(start, x, y, runExt, runOut));
                    start = -1;
                }
                if (on && start < 0) { start = x; runExt = ee; runOut = oo; }
            }
        }
        for (int x = x0; x < x1; x++)
        {
            int start = -1; bool runExt = false; int runOut = 0;
            for (int y = y0; y <= y1; y++)
            {
                var e = new EdgePos(x, y, EdgeDir.Vertical);
                bool ee = false; int oo = 0;
                bool on = y < y1 && y < grid.Height && Solid(e, out ee, out oo);
                if (y < y1 && y < grid.Height && grid.HasDoor(e)) doors.Add(e);
                if (on && ee && WantsWindow(e)) windows.Add((e, oo));
                if (start >= 0 && (!on || ee != runExt || oo != runOut))
                {
                    runs.Add(VerticalRun(start, y, x, runExt, runOut));
                    start = -1;
                }
                if (on && start < 0) { start = y; runExt = ee; runOut = oo; }
            }
        }

        WallRun HorizontalRun(int from, int to, int y, bool ext, int o)
        {
            float End(int x)
            {
                bool up = grid.HasWall(new EdgePos(x, y - 1, EdgeDir.Vertical)), down = grid.HasWall(new EdgePos(x, y, EdgeDir.Vertical));
                return Corner(ext, o < 0 ? up : down, o < 0 ? down : up);
            }
            return new WallRun(new Vector2(from, y) * T, new Vector2(to, y) * T, ext, new Vector2(0, o), End(from), End(to));
        }

        WallRun VerticalRun(int from, int to, int x, bool ext, int o)
        {
            float End(int y)
            {
                bool left = grid.HasWall(new EdgePos(x - 1, y, EdgeDir.Horizontal)), right = grid.HasWall(new EdgePos(x, y, EdgeDir.Horizontal));
                return Corner(ext, o < 0 ? left : right, o < 0 ? right : left);
            }
            return new WallRun(new Vector2(x, from) * T, new Vector2(x, to) * T, ext, new Vector2(o, 0), End(from), End(to));
        }

        if (WallStyle != 0)
        {
            DrawStyledWalls(runs, windows, doors);
            return;
        }

        float Thick(bool ext) => (ext ? 0.30f : 0.16f) * T;
        void Line(WallRun r, float width, Color colour, Vector2 offset, float padA, float padB)
        {
            var dir = (r.B - r.A).Normalized();
            DrawLine(r.A - dir * padA + offset, r.B + dir * padB + offset, colour, width);
        }

        // Painted in passes: the shadow cast on the floor, a dark outline, the pale wall top, then its lit edge.
        foreach (var r in runs) Line(r, Thick(r.Ext) + 5, new Color(0, 0, 0, 0.09f), new Vector2(2.2f, 3.4f), Thick(r.Ext) / 2, Thick(r.Ext) / 2);
        foreach (var r in runs) Line(r, Thick(r.Ext) + 2, new Color(0, 0, 0, 0.13f), new Vector2(1.2f, 1.9f), Thick(r.Ext) / 2, Thick(r.Ext) / 2);
        foreach (var r in runs) Line(r, Thick(r.Ext) + 1.6f, WallLine, Vector2.Zero, Thick(r.Ext) / 2 + 0.8f, Thick(r.Ext) / 2 + 0.8f);
        foreach (var r in runs) Line(r, Thick(r.Ext), WallTop, Vector2.Zero, Thick(r.Ext) / 2, Thick(r.Ext) / 2);
        foreach (var r in runs)
        {
            if (!r.Ext) continue;
            // The outer leaf of an outside wall is brick; its ends are trimmed or extended to turn corners cleanly.
            const float brick = 0.115f * T;
            float half = Thick(true) / 2;
            float PadFor(float corner) => corner > 0 ? half : corner < 0 ? -(half - brick) : 0;
            var off = r.Out * (half - brick / 2);
            var dir = (r.B - r.A).Normalized();
            Vector2 a = r.A - dir * PadFor(r.PadA) + off, b = r.B + dir * PadFor(r.PadB) + off;
            DrawLine(a, b, BrickA, brick);
            DrawDashedLine(a, b, BrickB, brick, 0.215f * T, false);
            DrawLine(a - r.Out * (brick / 2), b - r.Out * (brick / 2), new Color(0.25f, 0.2f, 0.16f, 0.55f), 1);
        }
        foreach (var r in runs)
        {
            // Light catches the top-left edge of every wall.
            var dir = (r.B - r.A).Normalized();
            var side = Math.Abs(dir.X) > 0.5f ? new Vector2(0, -1) : new Vector2(-1, 0);
            float inset = Thick(r.Ext) / 2 - 1;
            if (r.Ext && r.Out == side) continue;
            DrawLine(r.A + side * inset, r.B + side * inset, new Color(1, 1, 1, 0.75f), 1);
        }
        foreach (var (e, o) in windows) DrawWindow(e, o);
        foreach (var e in doors) DrawDoorFrame(e);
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

    /// <summary>A double-glazed window set in an outside wall: stone sill, white frame, glass with a glint.</summary>
    private void DrawWindow(EdgePos e, int outward)
    {
        var (a, b) = EdgeLine(e);
        var dir = (b - a).Normalized();
        var n = (e.Dir == EdgeDir.Horizontal ? new Vector2(0, 1) : new Vector2(1, 0)) * outward;
        int k = e.Dir == EdgeDir.Horizontal ? e.X : e.Y;
        bool first = k % 4 == 1;
        float half = 0.15f * T;
        // Sill, projecting a little beyond the brickwork.
        var sill = n * (half + 0.05f * T);
        DrawLine(a + sill + new Vector2(1, 1.6f), b + sill + new Vector2(1, 1.6f), new Color(0, 0, 0, 0.2f), 0.12f * T);
        DrawLine(a + sill, b + sill, new Color("#d9d5cc"), 0.12f * T);
        DrawLine(a + sill - n * 1.6f, b + sill - n * 1.6f, new Color(1, 1, 1, 0.6f), 1);
        // Frame and glass.
        DrawLine(a, b, new Color("#5b6670"), 0.30f * T);
        DrawLine(a, b, new Color("#f6f8f9"), 0.30f * T - 2);
        DrawLine(a, b, new Color("#7fb2cc"), 0.15f * T);
        DrawLine(a - n * 0.6f, b - n * 0.6f, new Color("#b9deee"), 0.07f * T);
        DrawLine(a + dir * 0.2f * T - n * 1.4f, a + dir * 0.45f * T - n * 1.4f, new Color(1, 1, 1, 0.85f), 1.2f);
        DrawLine(a + dir * 0.55f * T - n * 1.4f, a + dir * 0.62f * T - n * 1.4f, new Color(1, 1, 1, 0.7f), 1.2f);
        // Jambs at the ends of the pair, a slim mullion between the two panes.
        var across = n * (half - 0.5f);
        var jamb = first ? a : b;
        DrawLine(jamb - across, jamb + across, new Color("#5b6670"), 2);
        var mullion = first ? b : a;
        DrawLine(mullion - across * 0.75f, mullion + across * 0.75f, new Color("#aab4bc"), 1.5f);
    }

    /// <summary>The fixed parts of a doorway: frame posts in the department colour, a metal threshold and, outside, a mat.</summary>
    private void DrawDoorFrame(EdgePos e)
    {
        var (a, b) = EdgeLine(e);
        var dir = (b - a).Normalized();
        var n = new Vector2(-dir.Y, dir.X);
        bool ext = IsExterior(e);
        float half = (ext ? 0.30f : 0.16f) * T / 2 + 1.2f;
        var frame = DoorAccent(e) ?? new Color("#8e98a3");
        if (ext)
        {
            // Entrance matting on the outside of the door.
            var (sa, sb) = Sides(e);
            bool aOut = _sim.Grid.RoomIdAt(sa.X, sa.Y) == 0;
            var o = (e.Dir == EdgeDir.Horizontal ? new Vector2(0, 1) : new Vector2(1, 0)) * (aOut ? -1 : 1);
            var c = (a + b) / 2 + o * 0.5f * T;
            var size = e.Dir == EdgeDir.Horizontal ? new Vector2(0.86f, 0.62f) * T : new Vector2(0.62f, 0.86f) * T;
            var mat = new Rect2(c - size / 2, size);
            DrawRect(mat, new Color("#3d434b"));
            DrawRect(mat, new Color("#22262b"), false, 1);
            for (float t = 3; t < (e.Dir == EdgeDir.Horizontal ? size.Y : size.X) - 2; t += 3)
            {
                if (e.Dir == EdgeDir.Horizontal) DrawLine(mat.Position + new Vector2(2, t), mat.Position + new Vector2(size.X - 2, t), new Color(1, 1, 1, 0.1f), 1);
                else DrawLine(mat.Position + new Vector2(t, 2), mat.Position + new Vector2(t, size.Y - 2), new Color(1, 1, 1, 0.1f), 1);
            }
        }
        // Threshold strip between the posts.
        DrawLine(a, b, new Color("#8d949c"), 0.11f * T);
        DrawLine(a, b, new Color("#c9ced4"), 0.07f * T);
        DrawLine(a - n * 0.6f, b - n * 0.6f, new Color(1, 1, 1, 0.6f), 1);
        foreach (var post in new[] { a + dir * 0.045f * T, b - dir * 0.045f * T })
        {
            var size = new Vector2(Math.Abs(dir.X) * 0.09f * T + Math.Abs(n.X) * half * 2, Math.Abs(dir.Y) * 0.09f * T + Math.Abs(n.Y) * half * 2);
            var rect = new Rect2(post - size / 2, size);
            DrawRect(new Rect2(rect.Position + new Vector2(1, 1.5f), rect.Size), new Color(0, 0, 0, 0.2f));
            DrawRect(rect, frame);
            DrawRect(rect, frame.Darkened(0.45f), false, 1);
            DrawLine(rect.Position + new Vector2(1, 1), rect.Position + (Math.Abs(dir.X) > 0.5f ? new Vector2(1, size.Y - 1) : new Vector2(size.X - 1, 1)), new Color(1, 1, 1, 0.45f), 1);
        }
    }
}
