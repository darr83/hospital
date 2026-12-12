using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Construction;

public sealed class FurnishReport
{
    public int Placed { get; set; }
    public double Cost { get; set; }
    public List<string> CouldNotPlace { get; } = new();
}

/// <summary>
/// Auto furnish: works through the room type's template, trying positions in order of preference and taking
/// the first that passes the same validation as manual placement, so auto layouts never block doors or walkways.
/// Beds marked "bay" are laid out as curtained bed spaces (bed head to the wall, locker and chair beside it) along
/// the walls away from the door, leaving a clear entrance area; seats marked "rows" go in rows of back-to-back seats.
/// </summary>
public sealed class RoomFurnishingSystem
{
    private readonly Simulation _sim;

    public RoomFurnishingSystem(Simulation sim) => _sim = sim;

    /// <summary>What auto furnish would cost for a new room of this size, for the build preview.</summary>
    public double EstimateCost(RoomDefinition def, int area, string qualityId)
    {
        double total = 0;
        foreach (var item in def.FurnishTemplate)
        {
            // A bed space takes roughly 3 x 3 tiles of a room that also needs an aisle and an entrance area.
            int n = item.Place == "bay" ? Math.Clamp(area / 16, item.Count, item.Max) : TargetCount(item, area);
            total += n * ConstructionCostCalculator.FurnitureCost(_sim.Db, _sim.Db.Furniture[item.FurnitureId], qualityId);
            foreach (var c in item.Companions)
                total += n * ConstructionCostCalculator.FurnitureCost(_sim.Db, _sim.Db.Furniture[c.FurnitureId], qualityId);
        }
        return total;
    }

    private static int TargetCount(FurnishTemplateItem item, int area)
    {
        int count = item.Count + (item.PerTiles > 0 ? area / item.PerTiles : 0);
        return Math.Min(count, item.Max);
    }

    public FurnishReport AutoFurnish(Room room, string qualityId)
    {
        var report = new FurnishReport();
        var def = _sim.Db.Rooms[room.DefId];
        var doorTiles = _sim.Construction.DoorInsideTiles(room).ToList();

        foreach (var item in def.FurnishTemplate)
        {
            var fdef = _sim.Db.Furniture[item.FurnitureId];
            int existing = _sim.FurnitureIn(room.Id).Count(f => f.DefId == item.FurnitureId);
            int wanted = TargetCount(item, room.W * room.H) - existing;
            if (item.Place == "bay")
            {
                wanted = item.Max - existing;
                int placed = FurnishBay(room, item, fdef, qualityId, doorTiles, wanted, report);
                // A room too small for proper bed spaces still gets the beds it needs to open.
                wanted = Math.Max(0, item.Count - existing - placed);
                if (wanted == 0) continue;
            }
            else if (item.Place == "rows")
            {
                int placed = FurnishRows(room, item, fdef, qualityId, doorTiles, wanted, report);
                wanted = Math.Max(0, item.Count - existing - placed);
                if (wanted == 0) continue;
            }
            for (int n = 0; n < wanted; n++)
            {
                double cost = ConstructionCostCalculator.FurnitureCost(_sim.Db, fdef, qualityId);
                if (!_sim.Finance.CanAfford(cost))
                {
                    report.CouldNotPlace.Add($"{fdef.Name} (not enough money)");
                    break;
                }
                string place = item.Place is "bay" or "rows" ? "wall" : item.Place;
                var spot = FindSpot(room, fdef, place, doorTiles);
                if (spot == null)
                {
                    report.CouldNotPlace.Add($"{fdef.Name} (no space)");
                    break;
                }
                if (!TryPlace(fdef, spot.Value.X, spot.Value.Y, spot.Value.Rot, qualityId, report)) break;
            }
        }
        _sim.RebuildLayout();
        return report;
    }

    private bool TryPlace(FurnitureDefinition fdef, int x, int y, int rot, string qualityId, FurnishReport report)
    {
        double cost = ConstructionCostCalculator.FurnitureCost(_sim.Db, fdef, qualityId);
        if (!_sim.Finance.CanAfford(cost)) return false;
        var (placed, _) = _sim.FurniturePlacement.Place(fdef.Id, x, y, rot, qualityId, rebuild: false);
        if (placed == null) return false;
        report.Placed++;
        report.Cost += cost;
        return true;
    }

    /// <summary>A bed space: the bed head tile against a wall, and the bed's rotation (head towards that wall).</summary>
    public readonly record struct BaySpace(TilePos Head, int Rotation);

    /// <summary>
    /// Plans bed spaces 3 tiles wide and 2 deep along the walls. The strip along each wall with a door is kept as the
    /// entrance area (nurses' station, sink, trolleys), each space keeps the tile row in front of it clear, and the
    /// longest walls are filled first, starting from the end furthest from the door.
    /// </summary>
    /// <remarks>
    /// With <paramref name="single"/> (a one-bed cubicle such as Majors or Resus) there is no entrance strip and no
    /// long-room rule: only the door tiles and the tile inside each door stay clear, and the wall facing the door is
    /// tried first so the bed faces whoever walks in.
    /// </remarks>
    public List<BaySpace> PlanBay(Room room, List<TilePos> doorTiles, string bedId, bool single = false)
    {
        var rect = room.Rect;
        var grid = _sim.Grid;
        // Walls: 0 = north (top), 1 = east, 2 = south, 3 = west. Bed rotation equals the wall index.
        var doorWalls = new HashSet<int>();
        bool DoorTo(TilePos d, int dx, int dy) => grid.HasDoor(EdgePos.Between(d, new TilePos(d.X + dx, d.Y + dy)));
        foreach (var d in doorTiles)
        {
            // A door in a corner tile only opens through one of the two walls.
            if (d.Y == rect.Y && DoorTo(d, 0, -1)) doorWalls.Add(0);
            if (d.X == rect.Right - 1 && DoorTo(d, 1, 0)) doorWalls.Add(1);
            if (d.Y == rect.Bottom - 1 && DoorTo(d, 0, 1)) doorWalls.Add(2);
            if (d.X == rect.X && DoorTo(d, -1, 0)) doorWalls.Add(3);
        }
        int Depth(int wall) => wall % 2 == 0 ? rect.H : rect.W;
        int Length(int wall) => wall % 2 == 0 ? rect.W : rect.H;
        TilePos At(int wall, int along, int depth) => wall switch
        {
            0 => new TilePos(rect.X + along, rect.Y + depth),
            1 => new TilePos(rect.Right - 1 - depth, rect.Y + along),
            2 => new TilePos(rect.X + along, rect.Bottom - 1 - depth),
            _ => new TilePos(rect.X + depth, rect.Y + along)
        };
        var reserved = new HashSet<TilePos>();
        if (single)
        {
            foreach (var d in doorTiles)
            {
                reserved.Add(d);
                if (d.Y == rect.Y) reserved.Add(new TilePos(d.X, d.Y + 1));
                if (d.Y == rect.Bottom - 1) reserved.Add(new TilePos(d.X, d.Y - 1));
                if (d.X == rect.X) reserved.Add(new TilePos(d.X + 1, d.Y));
                if (d.X == rect.Right - 1) reserved.Add(new TilePos(d.X - 1, d.Y));
            }
        }
        else foreach (int wall in doorWalls)
        {
            int band = Depth(wall) >= 10 ? 3 : 2;
            for (int a = 0; a < Length(wall); a++)
                for (int d = 0; d < band; d++) reserved.Add(At(wall, a, d));
        }
        if (!single)
            foreach (var d in doorTiles)
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++) reserved.Add(new TilePos(d.X + dx, d.Y + dy));

        var used = new HashSet<TilePos>();   // bed space floor
        var clear = new HashSet<TilePos>();  // the row in front of each space
        // Beds already in the room keep their bed spaces, so furnishing again only adds whole new spaces.
        var bedDef = _sim.Db.Furniture[bedId];
        foreach (var f in _sim.FurnitureIn(room.Id).Where(f => f.DefId == bedId))
            for (int lx = -1; lx <= 1; lx++)
            {
                for (int ly = 0; ly < bedDef.Height; ly++) used.Add(FurnitureGeometry.Transform(bedDef, f.X, f.Y, f.Rotation, lx, ly));
                clear.Add(FurnitureGeometry.Transform(bedDef, f.X, f.Y, f.Rotation, lx, bedDef.Height));
            }
        var spaces = new List<BaySpace>();
        var walls = single
            ? Enumerable.Range(0, 4).Where(w => !doorWalls.Contains(w)).OrderBy(w => doorWalls.Contains((w + 2) % 4) ? 0 : 1).ThenByDescending(Length).ToList()
            : Enumerable.Range(0, 4).OrderByDescending(Length).ThenBy(w => doorWalls.Contains((w + 2) % 4) ? 0 : 1).ToList();
        foreach (int wall in walls)
        {
            if (Depth(wall) < (single ? 3 : 4)) continue;
            // In a long room the beds go down both long walls and the far end stays open, as in a classic bay.
            if (!single && Length(wall) * 1.3 < Math.Max(rect.W, rect.H)) continue;
            int len = Length(wall);
            // Start from whichever end of this wall is further from the door.
            double doorAlong = doorTiles.Count == 0 ? 0 : doorTiles.Average(d => wall % 2 == 0 ? d.X - rect.X : d.Y - rect.Y);
            bool fromHigh = doorAlong < len / 2.0;
            for (int i = 0; i + 3 <= len;)
            {
                int start = fromHigh ? len - 3 - i : i;
                var tiles = new List<TilePos>();
                var front = new List<TilePos>();
                for (int a = start; a < start + 3; a++)
                {
                    tiles.Add(At(wall, a, 0));
                    tiles.Add(At(wall, a, 1));
                    front.Add(At(wall, a, 2));
                }
                bool ok = tiles.All(t => !reserved.Contains(t) && !used.Contains(t) && !clear.Contains(t)
                                         && grid.FurnitureAt[grid.Index(t.X, t.Y)] == 0)
                          && front.All(t => !used.Contains(t));
                if (!ok) { i++; continue; }
                foreach (var t in tiles) used.Add(t);
                foreach (var t in front) clear.Add(t);
                spaces.Add(new BaySpace(At(wall, start + 1, 0), wall));
                i += 3;
            }
        }
        return spaces;
    }

    private int FurnishBay(Room room, FurnishTemplateItem item, FurnitureDefinition bed, string qualityId, List<TilePos> doorTiles, int wanted, FurnishReport report)
    {
        int placed = 0;
        foreach (var space in PlanBay(room, doorTiles, bed.Id, single: item.Max == 1))
        {
            if (placed >= wanted) break;
            // Bed origin so that its head (local 0,0) lands on the head tile.
            var o = FurnitureGeometry.Transform(bed, 0, 0, space.Rotation, 0, 0);
            int bx = space.Head.X - o.X, by = space.Head.Y - o.Y;
            if (!_sim.FurniturePlacement.Validate(bed.Id, bx, by, space.Rotation).Ok) continue;
            if (!TryPlace(bed, bx, by, space.Rotation, qualityId, report))
            {
                report.CouldNotPlace.Add($"{bed.Name} (not enough money)");
                break;
            }
            placed++;
            foreach (var c in item.Companions)
            {
                var cdef = _sim.Db.Furniture[c.FurnitureId];
                var (lx, ly) = FurnitureGeometry.BedSlot(c.Slot);
                var tile = FurnitureGeometry.Transform(bed, bx, by, space.Rotation, lx, ly);
                int rot = (space.Rotation + c.Turn) & 3;
                if (_sim.FurniturePlacement.Validate(cdef.Id, tile.X, tile.Y, rot).Ok)
                    TryPlace(cdef, tile.X, tile.Y, rot, qualityId, report);
            }
        }
        return placed;
    }

    /// <summary>
    /// Waiting-room seating: a row along the wall opposite the door facing into the room, then islands of
    /// back-to-back rows with an aisle between each, a gap in line with the door, and the door end left clear.
    /// </summary>
    private int FurnishRows(Room room, FurnishTemplateItem item, FurnitureDefinition seat, string qualityId, List<TilePos> doorTiles, int wanted, FurnishReport report)
    {
        var rect = room.Rect;
        var door = doorTiles.Count > 0 ? doorTiles[0] : new TilePos(rect.X + rect.W / 2, rect.Bottom - 1);
        // The back wall is opposite the door's wall.
        int back = door.Y == rect.Bottom - 1 ? 0 : door.Y == rect.Y ? 2 : door.X == rect.X ? 1 : 3;
        int len = back % 2 == 0 ? rect.W : rect.H, depth = back % 2 == 0 ? rect.H : rect.W;
        int doorAlong = back % 2 == 0 ? door.X - rect.X : door.Y - rect.Y;
        TilePos At(int a, int d) => back switch
        {
            0 => new TilePos(rect.X + a, rect.Y + d),
            1 => new TilePos(rect.Right - 1 - d, rect.Y + a),
            2 => new TilePos(rect.X + a, rect.Bottom - 1 - d),
            _ => new TilePos(rect.X + d, rect.Y + a)
        };
        // A chair at rotation 0 faces down the screen; facing away from the back wall means facing the door.
        int faceDoor = back switch { 0 => 0, 1 => 1, 2 => 2, _ => 3 };
        int faceBack = (faceDoor + 2) & 3;
        var spots = new List<(TilePos T, int Rot)>();
        for (int a = 0; a < len; a++) spots.Add((At(a, 0), faceDoor));
        for (int d = 2; d + 1 <= depth - 3; d += 3)
            for (int a = 1; a < len - 1; a++)
            {
                if (a == doorAlong) continue;
                spots.Add((At(a, d), faceBack));
                spots.Add((At(a, d + 1), faceDoor));
            }
        int placed = 0;
        foreach (var (t, rot) in spots)
        {
            if (placed >= wanted) break;
            if (!_sim.FurniturePlacement.Validate(seat.Id, t.X, t.Y, rot).Ok) continue;
            if (!TryPlace(seat, t.X, t.Y, rot, qualityId, report)) break;
            placed++;
        }
        return placed;
    }

    private (int X, int Y, int Rot)? FindSpot(Room room, FurnitureDefinition fdef, string place, List<TilePos> doorTiles)
    {
        var rect = room.Rect;
        // "beside:tag": next to an item with that tag that has nothing of this kind next to it yet (a cot by each bed).
        List<FurnitureInstance>? partners = null;
        if (place.StartsWith("beside:"))
        {
            string tag = place[7..];
            var inRoom = _sim.FurnitureIn(room.Id);
            var mine = inRoom.Where(f => f.DefId == fdef.Id).ToList();
            partners = inRoom.Where(f => _sim.Db.Furniture[f.DefId].Tags.Contains(tag)
                                         && !mine.Any(m => Gap(_sim.Db, f, m) <= 1)).ToList();
            if (partners.Count == 0) partners = null;
        }
        var candidates = new List<(double Score, int X, int Y, int Rot)>();
        int rotations = fdef.Width == fdef.Height && fdef.AccessOffsets.Count == 0 ? 1 : 4;
        float cx = rect.X + rect.W / 2f, cy = rect.Y + rect.H / 2f;

        for (int rot = 0; rot < rotations; rot++)
        {
            var (w, h) = FurnitureGeometry.Size(fdef, rot);
            for (int y = rect.Y; y + h <= rect.Bottom; y++)
                for (int x = rect.X; x + w <= rect.Right; x++)
                {
                    int wallTouch = (x == rect.X ? h : 0) + (x + w == rect.Right ? h : 0) + (y == rect.Y ? w : 0) + (y + h == rect.Bottom ? w : 0);
                    double doorDist = 0;
                    if (doorTiles.Count > 0)
                    {
                        doorDist = double.MaxValue;
                        foreach (var d in doorTiles)
                            doorDist = Math.Min(doorDist, Math.Abs(d.X - (x + w / 2.0)) + Math.Abs(d.Y - (y + h / 2.0)));
                    }
                    double centreDist = Math.Abs(x + w / 2.0 - cx) + Math.Abs(y + h / 2.0 - cy);
                    double score = place switch
                    {
                        "door_near" => -doorDist + wallTouch * 0.5,
                        "door_far" => doorDist + wallTouch * 0.5,
                        "center" => -centreDist,
                        _ when partners != null => -partners.Min(f => Gap(_sim.Db, f, x, y, w, h)) * 20 + wallTouch * 0.5,
                        _ => wallTouch * 10 + doorDist * 0.1
                    };
                    candidates.Add((score, x, y, rot));
                }
        }

        candidates.Sort((a, b) =>
        {
            int c = b.Score.CompareTo(a.Score);
            if (c != 0) return c;
            c = a.Y.CompareTo(b.Y);
            if (c != 0) return c;
            c = a.X.CompareTo(b.X);
            return c != 0 ? c : a.Rot.CompareTo(b.Rot);
        });

        foreach (var c in candidates)
            if (_sim.FurniturePlacement.Validate(fdef.Id, c.X, c.Y, c.Rot).Ok)
                return (c.X, c.Y, c.Rot);
        return null;
    }

    /// <summary>Tiles of floor between two items (0 when touching).</summary>
    private static int Gap(GameDatabase db, FurnitureInstance a, FurnitureInstance b)
    {
        var (w, h) = FurnitureGeometry.Size(db.Furniture[b.DefId], b.Rotation);
        return Gap(db, a, b.X, b.Y, w, h);
    }

    private static int Gap(GameDatabase db, FurnitureInstance a, int x, int y, int w, int h)
    {
        var (aw, ah) = FurnitureGeometry.Size(db.Furniture[a.DefId], a.Rotation);
        int gx = Math.Max(0, Math.Max(a.X - (x + w), x - (a.X + aw)));
        int gy = Math.Max(0, Math.Max(a.Y - (y + h), y - (a.Y + ah)));
        return gx + gy;
    }
}
