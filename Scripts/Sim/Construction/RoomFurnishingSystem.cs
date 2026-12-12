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
            total += TargetCount(item, area) * ConstructionCostCalculator.FurnitureCost(_sim.Db, _sim.Db.Furniture[item.FurnitureId], qualityId);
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
            for (int n = 0; n < wanted; n++)
            {
                double cost = ConstructionCostCalculator.FurnitureCost(_sim.Db, fdef, qualityId);
                if (!_sim.Finance.CanAfford(cost))
                {
                    report.CouldNotPlace.Add($"{fdef.Name} (not enough money)");
                    break;
                }
                var spot = FindSpot(room, fdef, item.Place, doorTiles);
                if (spot == null)
                {
                    report.CouldNotPlace.Add($"{fdef.Name} (no space)");
                    break;
                }
                var (placed, _) = _sim.FurniturePlacement.Place(fdef.Id, spot.Value.X, spot.Value.Y, spot.Value.Rot, qualityId, rebuild: false);
                if (placed == null) break;
                report.Placed++;
                report.Cost += cost;
            }
        }
        _sim.RebuildLayout();
        return report;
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
