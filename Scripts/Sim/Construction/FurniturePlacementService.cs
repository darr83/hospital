using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Construction;

public readonly record struct PlacementCheck(bool Ok, string Reason, int RoomId);

/// <summary>Manual furnishing: place, move, rotate, remove and upgrade, with footprint, access and walkway validation.</summary>
public sealed class FurniturePlacementService
{
    private readonly Simulation _sim;

    public FurniturePlacementService(Simulation sim) => _sim = sim;

    public PlacementCheck Validate(string defId, int x, int y, int rotation, int ignoreFurnitureId = 0)
    {
        if (!_sim.Db.Furniture.TryGetValue(defId, out var def)) return new PlacementCheck(false, "Unknown item", 0);
        var grid = _sim.Grid;
        int roomId = -1;
        var footprint = new List<TilePos>();
        foreach (var t in FurnitureGeometry.Footprint(def, x, y, rotation))
        {
            if (!grid.InBounds(t.X, t.Y)) return new PlacementCheck(false, "Outside the plot", 0);
            int idx = grid.Index(t.X, t.Y);
            int rid = grid.RoomAt[idx];
            if (rid == 0) return new PlacementCheck(false, "Furniture must be placed inside a room", 0);
            if (roomId == -1) roomId = rid;
            else if (roomId != rid) return new PlacementCheck(false, "Furniture cannot straddle two rooms", 0);
            int other = grid.FurnitureAt[idx];
            if (other != 0 && other != ignoreFurnitureId) return new PlacementCheck(false, "Overlaps another item", roomId);
            if (grid.IsDoorClearance(t.X, t.Y)) return new PlacementCheck(false, "Blocks a doorway", roomId);
            footprint.Add(t);
        }

        var room = _sim.RoomById(roomId)!;
        var roomDef = _sim.Db.Rooms[room.DefId];
        if (def.AllowedRooms.Count > 0)
        {
            if (!def.AllowedRooms.Contains(roomDef.Id))
                return new PlacementCheck(false, $"{def.Name} cannot go in a {roomDef.Name}", roomId);
        }
        else if (roomDef.Kind != "room" && !def.Tags.Contains("corridor_ok"))
        {
            return new PlacementCheck(false, $"{def.Name} must go inside a room", roomId);
        }

        var rect = room.Rect;
        var newAccess = FurnitureGeometry.AccessTiles(def, x, y, rotation).Select(a => a.Tile).ToList();
        foreach (var t in newAccess)
        {
            if (!rect.Contains(t.X, t.Y)) return new PlacementCheck(false, "Needs clear space beside it inside the room", roomId);
            int other = grid.FurnitureAt[grid.Index(t.X, t.Y)];
            if (other != 0 && other != ignoreFurnitureId) return new PlacementCheck(false, "The space needed to use it is taken", roomId);
            if (footprint.Contains(t)) return new PlacementCheck(false, "Invalid access position", roomId);
        }

        // Do not sit on the tile somebody needs to stand on to use another item.
        var keyTiles = new HashSet<TilePos>(newAccess);
        foreach (var other in _sim.FurnitureIn(roomId))
        {
            if (other.Id == ignoreFurnitureId) continue;
            var odef = _sim.Db.Furniture[other.DefId];
            foreach (var (tile, _) in FurnitureGeometry.AccessTiles(odef, other.X, other.Y, other.Rotation))
            {
                if (footprint.Contains(tile)) return new PlacementCheck(false, $"Blocks access to the {odef.Name}", roomId);
                keyTiles.Add(tile);
            }
            if (!odef.Blocking)
                foreach (var t in FurnitureGeometry.Footprint(odef, other.X, other.Y, other.Rotation)) keyTiles.Add(t);
        }
        if (!def.Blocking) foreach (var t in footprint) keyTiles.Add(t);
        foreach (var t in _sim.Construction.DoorInsideTiles(room)) keyTiles.Add(t);

        if (def.Blocking && !StaysConnected(rect, footprint, keyTiles, ignoreFurnitureId))
            return new PlacementCheck(false, "Blocks the walkway for patients and staff", roomId);

        return new PlacementCheck(true, "", roomId);
    }

    /// <summary>Every door, seat and access tile in the room must still be reachable from every other after the item goes in.</summary>
    private bool StaysConnected(TileRect rect, List<TilePos> newFootprint, HashSet<TilePos> keyTiles, int ignoreFurnitureId)
    {
        if (keyTiles.Count <= 1) return true;
        var grid = _sim.Grid;
        bool IsBlocked(TilePos t)
        {
            if (newFootprint.Contains(t)) return true;
            int idx = grid.Index(t.X, t.Y);
            return grid.Blocked[idx] && grid.FurnitureAt[idx] != ignoreFurnitureId;
        }

        var start = keyTiles.First();
        var seen = new HashSet<TilePos> { start };
        var queue = new Queue<TilePos>();
        queue.Enqueue(start);
        int found = 1;
        while (queue.Count > 0 && found < keyTiles.Count)
        {
            var c = queue.Dequeue();
            Span<TilePos> next = stackalloc TilePos[4]
            {
                new TilePos(c.X + 1, c.Y), new TilePos(c.X - 1, c.Y), new TilePos(c.X, c.Y + 1), new TilePos(c.X, c.Y - 1)
            };
            foreach (var n in next)
            {
                if (!rect.Contains(n.X, n.Y) || seen.Contains(n) || IsBlocked(n)) continue;
                seen.Add(n);
                if (keyTiles.Contains(n)) found++;
                queue.Enqueue(n);
            }
        }
        return found >= keyTiles.Count;
    }

    public (FurnitureInstance? Item, string Message) Place(string defId, int x, int y, int rotation, string qualityId, bool rebuild = true)
    {
        var check = Validate(defId, x, y, rotation);
        if (!check.Ok) return (null, check.Reason);
        var def = _sim.Db.Furniture[defId];
        double cost = ConstructionCostCalculator.FurnitureCost(_sim.Db, def, qualityId);
        if (!_sim.Finance.CanAfford(cost)) return (null, $"Not enough money: {def.Name} costs £{cost:N0}");

        var item = new FurnitureInstance
        {
            Id = _sim.State.AllocateId(), DefId = defId, X = x, Y = y, Rotation = rotation & 3,
            RoomId = check.RoomId, Quality = _sim.Db.QualityOrDefault(qualityId).Id
        };
        _sim.State.Furniture.Add(item);
        _sim.Finance.Spend(FinanceCategory.Equipment, cost);
        _sim.RebuildLayout(publish: rebuild);
        return (item, $"{def.Name} placed for £{cost:N0}");
    }

    public (bool Ok, string Message) Move(int furnitureId, int x, int y, int rotation)
    {
        var item = _sim.FurnitureById(furnitureId);
        if (item == null) return (false, "Item no longer exists");
        if (item.OccupantId != 0) return (false, "A patient is using this item");
        var check = Validate(item.DefId, x, y, rotation, furnitureId);
        if (!check.Ok) return (false, check.Reason);
        item.X = x; item.Y = y; item.Rotation = rotation & 3; item.RoomId = check.RoomId;
        _sim.RebuildLayout();
        return (true, "Item moved");
    }

    public (bool Ok, string Message) Remove(int furnitureId, bool rebuild = true)
    {
        var item = _sim.FurnitureById(furnitureId);
        if (item == null) return (false, "Item no longer exists");
        var def = _sim.Db.Furniture[item.DefId];
        double refund = ConstructionCostCalculator.FurnitureCost(_sim.Db, def, item.Quality) * _sim.Db.Settings.RefundFraction;
        _sim.State.Furniture.Remove(item);
        _sim.Finance.Earn(FinanceCategory.Refunds, refund);
        if (rebuild) _sim.RebuildLayout();
        else _sim.RebuildLayout(publish: false);
        return (true, $"{def.Name} removed, £{refund:N0} recovered");
    }

    /// <summary>Changes an item's quality level (upgrade or downgrade). Upgrades cost the difference.</summary>
    public (bool Ok, string Message) SetQuality(int furnitureId, string qualityId)
    {
        var item = _sim.FurnitureById(furnitureId);
        if (item == null) return (false, "Item no longer exists");
        var def = _sim.Db.Furniture[item.DefId];
        double diff = ConstructionCostCalculator.FurnitureCost(_sim.Db, def, qualityId)
                      - ConstructionCostCalculator.FurnitureCost(_sim.Db, def, item.Quality);
        if (diff > 0 && !_sim.Finance.CanAfford(diff)) return (false, $"Not enough money: the upgrade costs £{diff:N0}");
        if (diff > 0) _sim.Finance.Spend(FinanceCategory.Equipment, diff);
        item.Quality = _sim.Db.QualityOrDefault(qualityId).Id;
        _sim.Events.Publish(new GridChangedEvent());
        return (true, $"{def.Name} is now {_sim.Db.QualityOrDefault(qualityId).Name}");
    }

    /// <summary>Swaps an item for a different catalogue item in the same spot, if it fits.</summary>
    public (bool Ok, string Message) Replace(int furnitureId, string newDefId)
    {
        var item = _sim.FurnitureById(furnitureId);
        if (item == null) return (false, "Item no longer exists");
        if (item.OccupantId != 0) return (false, "A patient is using this item");
        var check = Validate(newDefId, item.X, item.Y, item.Rotation, furnitureId);
        if (!check.Ok) return (false, check.Reason);
        var newDef = _sim.Db.Furniture[newDefId];
        double cost = ConstructionCostCalculator.FurnitureCost(_sim.Db, newDef, item.Quality);
        double refund = ConstructionCostCalculator.FurnitureCost(_sim.Db, _sim.Db.Furniture[item.DefId], item.Quality) * _sim.Db.Settings.RefundFraction;
        if (!_sim.Finance.CanAfford(cost - refund)) return (false, "Not enough money for the replacement");
        _sim.Finance.Earn(FinanceCategory.Refunds, refund);
        _sim.Finance.Spend(FinanceCategory.Equipment, cost);
        item.DefId = newDefId;
        _sim.RebuildLayout();
        return (true, $"Replaced with {newDef.Name}");
    }
}
