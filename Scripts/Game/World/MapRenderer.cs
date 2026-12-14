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


    public MapRenderer(Simulation sim)
    {
        _sim = sim;
        ZIndex = 0;
    }

    public override void _Ready()
    {
        _font = ThemeDB.FallbackFont;
        TextureRepeat = TextureRepeatEnum.Enabled;
        TextureFilter = _layer == MapLayer.Canopy ? TextureFilterEnum.LinearWithMipmaps : TextureFilterEnum.Linear;
        _p = new Painter(this)
        {
            Font = _font,
            Bold = new FontVariation { BaseFont = _font, VariationEmbolden = 0.9f, SpacingGlyph = 1 }
        };
        if (_layer != MapLayer.Root) return;
        _sim.Events.Subscribe<GridChangedEvent>(_ => _stale = true);
        _sim.Events.Subscribe<RoomStatusChangedEvent>(_ => _stale = true);
        BuildParts();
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
        if (_layer == MapLayer.Ground) DrawGround();
        if (_layer == MapLayer.Grid) DrawGridLines(0, 0, _sim.Db.Settings.MapWidth, _sim.Db.Settings.MapHeight);
        if (_layer == MapLayer.Floor) DrawFloors();
        if (_layer == MapLayer.Canopy) DrawCanopy();
        if (_layer == MapLayer.Vehicles) DrawVehicles();
        if (_layer == MapLayer.TreeSheet) DrawTreeSheet();
        if (_layer is not (MapLayer.Furniture or MapLayer.Walls)) return;

        foreach (var f in _sim.State.Furniture) DrawFurniture(f);
        _p.Reset();
        DrawWallsAndDoors();
        DrawBedSpaces();
        DrawFloorSigns();
        _p.Reset();
        foreach (var room in _sim.State.Rooms) DrawRoomStatus(room);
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
        if (_layer != MapLayer.Walls) return;
        _p.Reset();
        foreach (var group in _sim.State.Furniture.GroupBy(f => f.RoomId))
        {
            var room = _sim.RoomById(group.Key);
            if (room == null) continue;
            int beds = group.Count(f => _sim.Db.Furniture[f.DefId].Category == "Beds");
            foreach (var f in group.Where(f => Owns(f.X, f.Y))) FurnitureArt.DrawBedSpace(_p, _sim.Db.Furniture[f.DefId], f, room.Rect, beds);
        }
        _p.Reset();
    }

    private void DrawFurniture(FurnitureInstance f)
    {
        var def = _sim.Db.Furniture[f.DefId];
        if (_layer != MapLayer.Furniture || !Owns(f.X, f.Y)) return;
        FurnitureRenderer.Draw(_p, def, f);
    }

    internal bool IsExterior(EdgePos e)
    {
        var grid = _sim.Grid;
        var (a, b) = Sides(e);
        return grid.RoomIdAt(a.X, a.Y) == 0 || grid.RoomIdAt(b.X, b.Y) == 0;
    }

    /// <summary>The tiles either side of an edge: above/below for horizontal edges, left/right for vertical ones.</summary>
    internal static (TilePos A, TilePos B) Sides(EdgePos e) =>
        e.Dir == EdgeDir.Horizontal ? (new TilePos(e.X, e.Y - 1), new TilePos(e.X, e.Y)) : (new TilePos(e.X - 1, e.Y), new TilePos(e.X, e.Y));

    /// <summary>The department colour of whichever room the door leads into (not the corridor side).</summary>
    internal Color? DoorAccent(EdgePos e)
    {
        var (a, b) = Sides(e);
        foreach (var t in new[] { a, b })
        {
            var room = _sim.RoomById(_sim.Grid.RoomIdAt(t.X, t.Y));
            if (room != null && _sim.Db.Rooms[room.DefId].Accent is { Length: > 0 } accent) return new Color(accent);
        }
        return null;
    }

    /// <summary>
    /// Room names painted on the corridor floor outside each room's door, parallel to the door, with the top
    /// of the lettering towards the room and a chevron pointing in.
    /// </summary>
    private void DrawFloorSigns()
    {
        if (_layer != MapLayer.Walls) return;
        var labels = SignLabels();
        foreach (var room in _sim.State.Rooms)
        {
            if (!labels.TryGetValue(room.Id, out string? name) || !OwnsRoom(room, 2)) continue;
            var def = _sim.Db.Rooms[room.DefId];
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

    /// <summary>The name painted outside each finished room, numbered when there is more than one of a kind.</summary>
    private Dictionary<int, string> SignLabels()
    {
        var labels = new Dictionary<int, string>();
        var counts = new Dictionary<string, int>();
        var seen = new Dictionary<string, int>();
        foreach (var r in _sim.State.Rooms) counts[r.DefId] = counts.GetValueOrDefault(r.DefId) + 1;
        foreach (var room in _sim.State.Rooms.OrderBy(r => r.Y).ThenBy(r => r.X))
        {
            var def = _sim.Db.Rooms[room.DefId];
            if (def.IsCorridor || def.IsOutdoor || room.Status == RoomStatus.UnderConstruction) continue;
            seen[room.DefId] = seen.GetValueOrDefault(room.DefId) + 1;
            labels[room.Id] = (def.SignName != "" ? def.SignName : def.Name).ToUpperInvariant() + (counts[room.DefId] > 1 ? $" {seen[room.DefId]}" : "");
        }
        return labels;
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
        if (room.Status == RoomStatus.Operational || _layer != MapLayer.Walls || !OwnsRoom(room, 0)) return;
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
