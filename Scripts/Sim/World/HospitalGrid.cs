using System.Collections.Generic;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;

namespace BlueprintHospital.Sim.World;

/// <summary>
/// Fast per-tile lookups derived from the room, door and furniture lists. Never saved; rebuilt whenever the
/// layout changes. Walls are not stored at all: an edge has a wall when the tiles either side belong to
/// different spaces, which keeps walls consistent with rooms by construction.
/// </summary>
public sealed class HospitalGrid
{
    public const byte KindGrass = 0, KindRoom = 1, KindCorridor = 2, KindOutdoor = 3;

    public int Width { get; }
    public int Height { get; }
    public int[] RoomAt { get; }
    public int[] FurnitureAt { get; }
    public bool[] Blocked { get; }
    public byte[] KindAt { get; }
    /// <summary>True where a concrete slab has been laid.</summary>
    public bool[] FoundationAt { get; }
    public int Version { get; private set; }

    private readonly HashSet<EdgePos> _doors = new();

    public HospitalGrid(int width, int height)
    {
        Width = width;
        Height = height;
        RoomAt = new int[width * height];
        FurnitureAt = new int[width * height];
        Blocked = new bool[width * height];
        KindAt = new byte[width * height];
        FoundationAt = new bool[width * height];
    }

    public int Index(int x, int y) => y * Width + x;
    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    public void Rebuild(HospitalState state, GameDatabase db)
    {
        System.Array.Clear(RoomAt);
        System.Array.Clear(FurnitureAt);
        System.Array.Clear(Blocked);
        System.Array.Clear(KindAt);
        System.Array.Clear(FoundationAt);
        _doors.Clear();

        foreach (var slab in state.Foundations)
            for (int y = slab.Y; y < slab.Y + slab.H; y++)
                for (int x = slab.X; x < slab.X + slab.W; x++)
                    if (InBounds(x, y)) FoundationAt[Index(x, y)] = true;

        foreach (var room in state.Rooms)
        {
            var def = db.Rooms[room.DefId];
            byte kind = def.IsCorridor ? KindCorridor : def.IsOutdoor ? KindOutdoor : KindRoom;
            for (int y = room.Y; y < room.Y + room.H; y++)
                for (int x = room.X; x < room.X + room.W; x++)
                {
                    if (!InBounds(x, y)) continue;
                    RoomAt[Index(x, y)] = room.Id;
                    KindAt[Index(x, y)] = kind;
                }
        }

        foreach (var f in state.Furniture)
        {
            var def = db.Furniture[f.DefId];
            foreach (var t in FurnitureGeometry.Footprint(def, f.X, f.Y, f.Rotation))
            {
                if (!InBounds(t.X, t.Y)) continue;
                FurnitureAt[Index(t.X, t.Y)] = f.Id;
                if (def.Blocking) Blocked[Index(t.X, t.Y)] = true;
            }
        }

        // A door left where there is no longer a wall (an old corridor entrance, say) is dropped.
        state.Doors.RemoveAll(d => !HasWall(d.Edge));
        foreach (var d in state.Doors) _doors.Add(d.Edge);
        Version++;
    }

    public int RoomIdAt(int x, int y) => InBounds(x, y) ? RoomAt[Index(x, y)] : 0;
    public bool HasDoor(EdgePos edge) => _doors.Contains(edge);

    /// <summary>True when the edge separates two different spaces that should be walled off from each other.</summary>
    public bool HasWall(EdgePos edge)
    {
        var a = edge.SideA;
        var b = edge.SideB;
        bool aIn = InBounds(a.X, a.Y), bIn = InBounds(b.X, b.Y);
        if (!aIn && !bIn) return false;
        int roomA = aIn ? RoomAt[Index(a.X, a.Y)] : 0;
        int roomB = bIn ? RoomAt[Index(b.X, b.Y)] : 0;
        if (roomA == roomB) return false;
        byte kindA = aIn ? KindAt[Index(a.X, a.Y)] : KindGrass;
        byte kindB = bIn ? KindAt[Index(b.X, b.Y)] : KindGrass;
        bool openA = kindA == KindGrass || kindA == KindOutdoor;
        bool openB = kindB == KindGrass || kindB == KindOutdoor;
        if (openA && openB) return false;
        if (kindA == KindCorridor && kindB == KindCorridor) return false;
        // Corridors are plain floor: open to the outside, with no walls, windows or doors of their own.
        // The wall between a corridor and a room belongs to the room.
        if ((kindA == KindCorridor && openB) || (kindB == KindCorridor && openA)) return false;
        return true;
    }

    /// <summary>Number of tiles in the rectangle that have no slab yet.</summary>
    public int UncoveredTiles(TileRect rect)
    {
        int n = 0;
        foreach (var t in rect.Tiles())
            if (InBounds(t.X, t.Y) && !FoundationAt[Index(t.X, t.Y)]) n++;
        return n;
    }

    public bool IsWalkable(int x, int y) => InBounds(x, y) && !Blocked[Index(x, y)];

    /// <summary>Can an agent on (x, y) step one tile in direction (dx, dy)? Only the destination must be free, so agents can step off beds.</summary>
    public bool CanStep(int x, int y, int dx, int dy)
    {
        int nx = x + dx, ny = y + dy;
        if (!InBounds(nx, ny) || Blocked[Index(nx, ny)]) return false;
        var edge = EdgePos.Between(new TilePos(x, y), new TilePos(nx, ny));
        return !HasWall(edge) || _doors.Contains(edge);
    }

    /// <summary>True when the tile sits directly inside or outside a door, so must be kept clear.</summary>
    public bool IsDoorClearance(int x, int y)
    {
        return _doors.Contains(new EdgePos(x, y, EdgeDir.Horizontal))
            || _doors.Contains(new EdgePos(x, y + 1, EdgeDir.Horizontal))
            || _doors.Contains(new EdgePos(x, y, EdgeDir.Vertical))
            || _doors.Contains(new EdgePos(x + 1, y, EdgeDir.Vertical));
    }

    public IEnumerable<EdgePos> Doors => _doors;
}
