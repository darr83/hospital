using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace BlueprintHospital.Sim.World;

public enum RoomStatus
{
    NotBuilt,
    UnderConstruction,
    AwaitingEquipment,
    AwaitingStaff,
    AwaitingUtilities,
    Operational,
    TemporarilyClosed
}

public sealed class Room
{
    /// <summary>0 to 100, for rooms that track it. Use makes rooms dirty; cleaners restore them.</summary>
    public double Cleanliness { get; set; } = 100;
    public int UsesToday { get; set; }
    public int UsesYesterday { get; set; }
    public int Id { get; set; }
    public string DefId { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }
    public string Quality { get; set; } = "standard";
    public long ConstructionEndsAt { get; set; }
    public bool ClosedByPlayer { get; set; }
    public RoomStatus Status { get; set; } = RoomStatus.UnderConstruction;

    [JsonIgnore] public TileRect Rect => new(X, Y, W, H);
}

public sealed class Foundation
{
    public int Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }

    [JsonIgnore] public TileRect Rect => new(X, Y, W, H);
}

public sealed class Door
{
    public int Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public EdgeDir Dir { get; set; }

    [JsonIgnore] public EdgePos Edge => new(X, Y, Dir);
}

public sealed class FurnitureInstance
{
    public int Id { get; set; }
    public string DefId { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>Quarter turns clockwise, 0 to 3.</summary>
    public int Rotation { get; set; }
    public int RoomId { get; set; }
    public string Quality { get; set; } = "standard";
    /// <summary>Patient using this item (seat, bed, chair), or 0.</summary>
    public int OccupantId { get; set; }
}

/// <summary>Anything that walks: staff and patients. Positions are in tile units, tile centres at +0.5.</summary>
public abstract class Agent
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public bool HasTarget { get; set; }
    public int TargetX { get; set; }
    public int TargetY { get; set; }
    public List<TilePos> Path { get; set; } = new();
    public int PathIndex { get; set; }
    /// <summary>Set when no route to the target exists; retried each minute.</summary>
    public bool Stuck { get; set; }

    [JsonIgnore] public TilePos Tile => new((int)X, (int)Y);
    [JsonIgnore] public TilePos Target => new(TargetX, TargetY);
    [JsonIgnore] public bool IsMoving => HasTarget;
}
