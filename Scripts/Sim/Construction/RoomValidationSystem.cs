using System;
using System.Collections.Generic;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Construction;

public sealed class RoomValidationResult
{
    public bool Ok => Reasons.Count == 0;
    public List<string> Reasons { get; } = new();
    public double Cost { get; set; }
    /// <summary>The part of Cost that pays for new foundation slab.</summary>
    public double FoundationCost { get; set; }
    /// <summary>Furniture that would no longer fit after a resize. A warning to confirm, not an error.</summary>
    public List<FurnitureInstance> DisplacedFurniture { get; } = new();
    public string Summary => Ok ? "OK" : string.Join("; ", Reasons);
}

/// <summary>Every rule a room must pass before it is built or resized, each with a plain-English reason.</summary>
public sealed class RoomValidationSystem
{
    private readonly Simulation _sim;

    public RoomValidationSystem(Simulation sim) => _sim = sim;

    public TileRect BuildableArea
    {
        get
        {
            var s = _sim.Db.Settings;
            return new TileRect(s.BuildMargin, s.BuildMargin, s.MapWidth - 2 * s.BuildMargin, s.MapHeight - s.BuildMargin - s.RoadRows);
        }
    }

    public RoomValidationResult ValidateNew(string defId, TileRect rect, string qualityId)
    {
        var result = new RoomValidationResult();
        if (!_sim.Db.Rooms.TryGetValue(defId, out var def))
        {
            result.Reasons.Add("Unknown room type");
            return result;
        }
        result.FoundationCost = NeedsFoundation(def) ? FoundationCost(rect) : 0;
        result.Cost = ConstructionCostCalculator.RoomCost(_sim.Db, def, rect.Area, qualityId) + result.FoundationCost;
        CheckDepartment(def, result);
        CheckShape(def, rect, 0, result);
        if (!_sim.Finance.CanAfford(result.Cost))
            result.Reasons.Add($"Not enough money: costs £{result.Cost:N0}, you have £{Math.Max(0, _sim.Finance.Balance):N0}");
        return result;
    }

    public RoomValidationResult ValidateResize(Room room, TileRect rect)
    {
        var result = new RoomValidationResult();
        var def = _sim.Db.Rooms[room.DefId];
        double oldCost = ConstructionCostCalculator.RoomCost(_sim.Db, def, room.W * room.H, room.Quality);
        double newCost = ConstructionCostCalculator.RoomCost(_sim.Db, def, rect.Area, room.Quality);
        // Growing costs the difference; shrinking refunds a fraction of the difference.
        result.Cost = newCost >= oldCost ? newCost - oldCost : (newCost - oldCost) * _sim.Db.Settings.RefundFraction;
        // Any new ground the room spreads onto needs a slab first.
        result.FoundationCost = NeedsFoundation(def) ? FoundationCost(rect) : 0;
        result.Cost += result.FoundationCost;
        CheckShape(def, rect, room.Id, result);
        if (result.Cost > 0 && !_sim.Finance.CanAfford(result.Cost))
            result.Reasons.Add($"Not enough money: the extension costs £{result.Cost:N0}");

        foreach (var f in _sim.FurnitureIn(room.Id))
        {
            var fdef = _sim.Db.Furniture[f.DefId];
            bool fits = true;
            foreach (var t in FurnitureGeometry.Footprint(fdef, f.X, f.Y, f.Rotation))
                if (!rect.Contains(t.X, t.Y)) fits = false;
            foreach (var (t, _) in FurnitureGeometry.AccessTiles(fdef, f.X, f.Y, f.Rotation))
                if (!rect.Contains(t.X, t.Y)) fits = false;
            if (!fits) result.DisplacedFurniture.Add(f);
        }
        return result;
    }

    /// <summary>Indoor rooms and corridors stand on a slab; outdoor areas such as ambulance bays do not.</summary>
    public static bool NeedsFoundation(RoomDefinition def) => def.HasWalls;

    /// <summary>What it costs to lay slab on the tiles of the rectangle that do not have one yet.</summary>
    public double FoundationCost(TileRect rect) => _sim.Grid.UncoveredTiles(rect) * _sim.Db.Settings.FoundationCostPerTile;

    /// <summary>Checks a foundation slab: inside the plot, on some bare ground, and affordable.</summary>
    public RoomValidationResult ValidateFoundation(TileRect rect)
    {
        var result = new RoomValidationResult();
        var area = BuildableArea;
        if (rect.X < area.X || rect.Y < area.Y || rect.Right > area.Right || rect.Bottom > area.Bottom)
            result.Reasons.Add("Outside the building plot (the road along the bottom must stay clear)");
        int uncovered = _sim.Grid.UncoveredTiles(rect);
        result.Cost = result.FoundationCost = uncovered * _sim.Db.Settings.FoundationCostPerTile;
        if (uncovered == 0) result.Reasons.Add("This ground already has a foundation");
        foreach (var t in rect.Tiles())
        {
            if (!_sim.Grid.InBounds(t.X, t.Y)) continue;
            int id = _sim.Grid.RoomAt[_sim.Grid.Index(t.X, t.Y)];
            if (id != 0 && _sim.RoomById(id) is { } room && !NeedsFoundation(_sim.Db.Rooms[room.DefId]))
            {
                result.Reasons.Add($"Overlaps the {_sim.Db.Rooms[room.DefId].Name}, which is built on open ground");
                break;
            }
        }
        if (result.Cost > 0 && !_sim.Finance.CanAfford(result.Cost))
            result.Reasons.Add($"Not enough money: costs £{result.Cost:N0}, you have £{Math.Max(0, _sim.Finance.Balance):N0}");
        return result;
    }

    private void CheckDepartment(RoomDefinition def, RoomValidationResult result)
    {
        if (def.DepartmentId != "" && !_sim.State.UnlockedDepartments.Contains(def.DepartmentId))
            result.Reasons.Add($"The {_sim.Db.Departments[def.DepartmentId].Name} department is not unlocked yet");
    }

    private void CheckShape(RoomDefinition def, TileRect rect, int ignoreRoomId, RoomValidationResult result)
    {
        int minShort = Math.Min(def.MinWidth, def.MinHeight), minLong = Math.Max(def.MinWidth, def.MinHeight);
        int rectShort = Math.Min(rect.W, rect.H), rectLong = Math.Max(rect.W, rect.H);
        if (rectShort < minShort || rectLong < minLong)
            result.Reasons.Add($"Too small: {def.Name} needs at least {def.MinWidth} × {def.MinHeight} m");
        if (def.MaxArea > 0 && rect.Area > def.MaxArea)
            result.Reasons.Add($"Too large: {def.Name} can be at most {def.MaxArea} m²");

        var area = BuildableArea;
        if (rect.X < area.X || rect.Y < area.Y || rect.Right > area.Right || rect.Bottom > area.Bottom)
        {
            result.Reasons.Add("Outside the building plot (the road along the bottom must stay clear)");
            return;
        }

        var grid = _sim.Grid;
        bool overlap = false;
        foreach (var t in rect.Tiles())
        {
            int id = grid.RoomAt[grid.Index(t.X, t.Y)];
            if (id != 0 && id != ignoreRoomId) { overlap = true; break; }
        }
        if (overlap) result.Reasons.Add("Overlaps an existing room or corridor");

        if (def.Kind == "room" && !overlap && !HasPossibleDoorSide(rect, ignoreRoomId))
            result.Reasons.Add("No access: at least one side must face a corridor or the outside so a door can be fitted");
    }

    /// <summary>A door needs a neighbouring tile that is grass, outdoor space or corridor.</summary>
    private bool HasPossibleDoorSide(TileRect rect, int ignoreRoomId)
    {
        foreach (var (inside, outside) in ConstructionService.PerimeterPairs(rect))
        {
            if (!_sim.Grid.InBounds(outside.X, outside.Y)) continue;
            int idx = _sim.Grid.Index(outside.X, outside.Y);
            int id = _sim.Grid.RoomAt[idx];
            if (id == ignoreRoomId && id != 0) continue;
            byte kind = _sim.Grid.KindAt[idx];
            if (kind != HospitalGrid.KindRoom) return true;
        }
        return false;
    }
}

public static class ConstructionCostCalculator
{
    public static double RoomCost(GameDatabase db, RoomDefinition def, int area, string qualityId)
    {
        double multiplier = def.Kind == "room" ? db.QualityOrDefault(qualityId).CostMultiplier : 1.0;
        return Math.Round((def.BaseCost + def.CostPerTile * area) * multiplier);
    }

    public static double FurnitureCost(GameDatabase db, FurnitureDefinition def, string qualityId) =>
        Math.Round(def.Cost * db.QualityOrDefault(qualityId).CostMultiplier);

    public static int ConstructionMinutes(GameSettings s, int area) =>
        (int)Math.Clamp(area * s.ConstructionMinutesPerTile, s.ConstructionMinMinutes, s.ConstructionMaxMinutes);
}
