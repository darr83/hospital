using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Construction;

public sealed class BuildResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
    public Room? Room { get; init; }
    /// <summary>Set when a resize would remove furniture and the player has not confirmed yet.</summary>
    public bool NeedsConfirmation { get; init; }
    public List<FurnitureInstance> DisplacedFurniture { get; init; } = new();

    public static BuildResult Fail(string message) => new() { Ok = false, Message = message };
}

/// <summary>Builds, resizes and demolishes rooms and doors. Foundations, floors and walls all follow from the room rectangle.</summary>
public sealed class ConstructionService
{
    private readonly Simulation _sim;

    public ConstructionService(Simulation sim) => _sim = sim;

    public BuildResult BuildRoom(string defId, TileRect rect, string qualityId, bool autoFurnish)
    {
        var check = _sim.Validation.ValidateNew(defId, rect, qualityId);
        if (!check.Ok) return BuildResult.Fail(check.Summary);

        var def = _sim.Db.Rooms[defId];
        var s = _sim.Db.Settings;
        var room = new Room
        {
            Id = _sim.State.AllocateId(),
            DefId = defId,
            X = rect.X, Y = rect.Y, W = rect.W, H = rect.H,
            Quality = _sim.Db.QualityOrDefault(qualityId).Id,
            Status = RoomStatus.UnderConstruction,
            ConstructionEndsAt = _sim.State.TimeSeconds + 60L * ConstructionCostCalculator.ConstructionMinutes(s, rect.Area)
        };
        AddFoundationUnder(def, rect);
        _sim.State.Rooms.Add(room);
        _sim.Finance.Spend(FinanceCategory.Construction, check.Cost);
        _sim.RebuildLayout(publish: false);

        EnsureDoor(room);
        _sim.RebuildLayout(publish: false);
        if (autoFurnish) _sim.Furnishing.AutoFurnish(room, room.Quality);
        _sim.RebuildLayout();
        return new BuildResult { Ok = true, Room = room, Message = $"{def.Name} built for £{check.Cost:N0}" };
    }

    public BuildResult ResizeRoom(int roomId, TileRect rect, bool confirmRemoveFurniture)
    {
        var room = _sim.RoomById(roomId);
        if (room == null) return BuildResult.Fail("Room no longer exists");
        var check = _sim.Validation.ValidateResize(room, rect);
        if (!check.Ok) return BuildResult.Fail(check.Summary);
        if (check.DisplacedFurniture.Count > 0 && !confirmRemoveFurniture)
            return new BuildResult
            {
                Ok = false, NeedsConfirmation = true, DisplacedFurniture = check.DisplacedFurniture,
                Message = $"{check.DisplacedFurniture.Count} item(s) will no longer fit and will be removed"
            };

        foreach (var f in check.DisplacedFurniture) _sim.FurniturePlacement.Remove(f.Id, rebuild: false);
        if (check.Cost > 0) _sim.Finance.Spend(FinanceCategory.Construction, check.Cost);
        else _sim.Finance.Earn(FinanceCategory.Refunds, -check.Cost);

        AddFoundationUnder(_sim.Db.Rooms[room.DefId], rect);
        room.X = rect.X; room.Y = rect.Y; room.W = rect.W; room.H = rect.H;
        _sim.RebuildLayout(publish: false);
        PruneDoors();
        _sim.RebuildLayout(publish: false);
        EnsureDoor(room);
        _sim.RebuildLayout();
        return new BuildResult { Ok = true, Room = room, Message = $"{_sim.Db.Rooms[room.DefId].Name} resized to {rect.W} × {rect.H} m" };
    }

    public BuildResult DemolishRoom(int roomId)
    {
        var room = _sim.RoomById(roomId);
        if (room == null) return BuildResult.Fail("Room no longer exists");
        var def = _sim.Db.Rooms[room.DefId];
        foreach (var f in _sim.FurnitureIn(roomId).ToList()) _sim.FurniturePlacement.Remove(f.Id, rebuild: false);
        foreach (var staff in _sim.State.Staff.Where(x => x.RoomId == roomId))
        {
            staff.RoomId = 0;
            staff.StationFurnitureId = 0;
        }
        double refund = ConstructionCostCalculator.RoomCost(_sim.Db, def, room.W * room.H, room.Quality) * _sim.Db.Settings.RefundFraction;
        _sim.Finance.Earn(FinanceCategory.Refunds, refund);
        _sim.State.Rooms.Remove(room);
        _sim.RebuildLayout(publish: false);
        PruneDoors();
        _sim.RebuildLayout();
        _sim.Events.Publish(new StaffChangedEvent());
        return new BuildResult { Ok = true, Message = $"{def.Name} demolished, £{refund:N0} recovered" };
    }

    /// <summary>The foundation is laid automatically under any part of a new room that has none.</summary>
    private void AddFoundationUnder(RoomDefinition def, TileRect rect)
    {
        if (!RoomValidationSystem.NeedsFoundation(def) || _sim.Grid.UncoveredTiles(rect) == 0) return;
        _sim.State.Foundations.Add(new Foundation { Id = _sim.State.AllocateId(), X = rect.X, Y = rect.Y, W = rect.W, H = rect.H });
    }

    /// <summary>Lays a concrete slab ahead of building on it. Rooms built on it later do not pay for foundations again.</summary>
    public BuildResult BuildFoundation(TileRect rect)
    {
        var check = _sim.Validation.ValidateFoundation(rect);
        if (!check.Ok) return BuildResult.Fail(check.Summary);
        _sim.State.Foundations.Add(new Foundation { Id = _sim.State.AllocateId(), X = rect.X, Y = rect.Y, W = rect.W, H = rect.H });
        _sim.Finance.Spend(FinanceCategory.Construction, check.Cost);
        _sim.RebuildLayout();
        return new BuildResult { Ok = true, Message = $"Foundation laid: {rect.W} × {rect.H} m for £{check.Cost:N0}" };
    }

    /// <summary>The slabs under a tile, newest first.</summary>
    public List<Foundation> FoundationsAt(TilePos tile) =>
        _sim.State.Foundations.Where(f => f.Rect.Contains(tile.X, tile.Y)).Reverse().ToList();

    /// <summary>Breaks up a slab that has nothing built on it, refunding part of its cost.</summary>
    public BuildResult DemolishFoundation(int foundationId)
    {
        var slab = _sim.State.Foundations.FirstOrDefault(f => f.Id == foundationId);
        if (slab == null) return BuildResult.Fail("Foundation no longer exists");
        var others = _sim.State.Foundations.Where(f => f.Id != slab.Id).ToList();
        foreach (var t in slab.Rect.Tiles())
        {
            if (!_sim.Grid.InBounds(t.X, t.Y) || _sim.Grid.RoomAt[_sim.Grid.Index(t.X, t.Y)] == 0) continue;
            // Built-on tiles are fine only if another slab also covers them.
            if (!others.Any(o => o.Rect.Contains(t.X, t.Y)))
                return BuildResult.Fail("Demolish the rooms standing on this foundation first");
        }
        double refund = slab.W * slab.H * _sim.Db.Settings.FoundationCostPerTile * _sim.Db.Settings.RefundFraction;
        _sim.State.Foundations.Remove(slab);
        _sim.Finance.Earn(FinanceCategory.Refunds, refund);
        _sim.RebuildLayout();
        return new BuildResult { Ok = true, Message = $"Foundation removed, £{refund:N0} recovered" };
    }

    /// <summary>Adds a door on a wall edge, or removes the door already there.</summary>
    public BuildResult ToggleDoor(EdgePos edge)
    {
        var existing = _sim.State.Doors.FirstOrDefault(d => d.Edge == edge);
        if (existing != null)
        {
            _sim.State.Doors.Remove(existing);
            _sim.RebuildLayout();
            return new BuildResult { Ok = true, Message = "Door removed" };
        }
        string? problem = DoorProblem(edge);
        if (problem != null) return BuildResult.Fail(problem);
        if (!_sim.Finance.CanAfford(_sim.Db.Settings.DoorCost)) return BuildResult.Fail("Not enough money for a door");
        AddDoor(edge);
        _sim.Finance.Spend(FinanceCategory.Construction, _sim.Db.Settings.DoorCost);
        _sim.RebuildLayout();
        return new BuildResult { Ok = true, Message = "Door fitted" };
    }

    public string? DoorProblem(EdgePos edge)
    {
        var grid = _sim.Grid;
        if (!grid.HasWall(edge)) return "Doors can only be fitted in a wall";
        var a = edge.SideA;
        var b = edge.SideB;
        if (!grid.InBounds(a.X, a.Y) || !grid.InBounds(b.X, b.Y)) return "Doors cannot be fitted on the plot boundary";
        if (grid.FurnitureAt[grid.Index(a.X, a.Y)] != 0 || grid.FurnitureAt[grid.Index(b.X, b.Y)] != 0)
            return "Furniture is in the way of this doorway";
        return null;
    }

    private void AddDoor(EdgePos edge) =>
        _sim.State.Doors.Add(new Door { Id = _sim.State.AllocateId(), X = edge.X, Y = edge.Y, Dir = edge.Dir });

    /// <summary>Removes doors whose wall has gone (for example after a demolition or resize).</summary>
    private void PruneDoors() => _sim.State.Doors.RemoveAll(d => !_sim.Grid.HasWall(d.Edge));

    public bool RoomHasDoor(Room room)
    {
        foreach (var (inside, outside) in PerimeterPairs(room.Rect))
            if (_sim.Grid.HasDoor(EdgePos.Between(inside, outside))) return true;
        return false;
    }

    public IEnumerable<EdgePos> DoorsOf(Room room)
    {
        foreach (var (inside, outside) in PerimeterPairs(room.Rect))
        {
            var e = EdgePos.Between(inside, outside);
            if (_sim.Grid.HasDoor(e)) yield return e;
        }
    }

    /// <summary>Tiles just inside each of the room's doors.</summary>
    public IEnumerable<TilePos> DoorInsideTiles(Room room)
    {
        foreach (var (inside, outside) in PerimeterPairs(room.Rect))
            if (_sim.Grid.HasDoor(EdgePos.Between(inside, outside))) yield return inside;
    }

    /// <summary>
    /// Gives a new room a sensible door if it has none: facing a corridor where possible, otherwise facing
    /// outside, near the middle of the wall. Corridors get an entrance door only when they touch nothing else.
    /// </summary>
    public void EnsureDoor(Room room)
    {
        var def = _sim.Db.Rooms[room.DefId];
        if (def.IsOutdoor || RoomHasDoor(room)) return;
        var grid = _sim.Grid;
        var entrance = _sim.SiteEntrance;
        EdgePos? best = null;
        double bestScore = double.MinValue;
        float cx = room.X + room.W / 2f, cy = room.Y + room.H / 2f;

        foreach (var (inside, outside) in PerimeterPairs(room.Rect))
        {
            if (!grid.InBounds(outside.X, outside.Y)) continue;
            var edge = EdgePos.Between(inside, outside);
            if (DoorProblem(edge) != null) continue;
            byte kind = grid.KindAt[grid.Index(outside.X, outside.Y)];
            double score;
            if (def.IsCorridor)
            {
                if (kind == HospitalGrid.KindCorridor) return; // joined to another corridor: already open
                if (kind != HospitalGrid.KindGrass) continue;
                score = -outside.ManhattanTo(entrance);
            }
            else
            {
                if (kind == HospitalGrid.KindRoom) continue;
                score = kind == HospitalGrid.KindCorridor ? 1000 : 0;
                // Prefer the middle of a wall over a corner.
                bool horizontalEdge = edge.Dir == EdgeDir.Horizontal;
                double along = horizontalEdge ? Math.Abs(inside.X + 0.5 - cx) : Math.Abs(inside.Y + 0.5 - cy);
                score -= along * 2;
                score -= outside.ManhattanTo(entrance) * 0.01;
            }
            if (score > bestScore)
            {
                bestScore = score;
                best = edge;
            }
        }
        if (best.HasValue) AddDoor(best.Value);
    }

    /// <summary>Each (inside tile, neighbouring outside tile) pair around a rectangle.</summary>
    public static IEnumerable<(TilePos Inside, TilePos Outside)> PerimeterPairs(TileRect r)
    {
        for (int x = r.X; x < r.Right; x++)
        {
            yield return (new TilePos(x, r.Y), new TilePos(x, r.Y - 1));
            yield return (new TilePos(x, r.Bottom - 1), new TilePos(x, r.Bottom));
        }
        for (int y = r.Y; y < r.Bottom; y++)
        {
            yield return (new TilePos(r.X, y), new TilePos(r.X - 1, y));
            yield return (new TilePos(r.Right - 1, y), new TilePos(r.Right, y));
        }
    }
}
