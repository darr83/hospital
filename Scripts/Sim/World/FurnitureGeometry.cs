using System.Collections.Generic;
using BlueprintHospital.Sim.Data;

namespace BlueprintHospital.Sim.World;

/// <summary>Footprint and access-tile maths for furniture at any of the four rotations.</summary>
public static class FurnitureGeometry
{
    public static (int W, int H) Size(FurnitureDefinition def, int rotation) =>
        (rotation & 1) == 0 ? (def.Width, def.Height) : (def.Height, def.Width);

    /// <summary>Maps a local offset (which may lie outside the footprint) to a world tile.</summary>
    public static TilePos Transform(FurnitureDefinition def, int x, int y, int rotation, int lx, int ly)
    {
        int w = def.Width, h = def.Height;
        return (rotation & 3) switch
        {
            0 => new TilePos(x + lx, y + ly),
            1 => new TilePos(x + h - 1 - ly, y + lx),
            2 => new TilePos(x + w - 1 - lx, y + h - 1 - ly),
            _ => new TilePos(x + ly, y + w - 1 - lx)
        };
    }

    public static IEnumerable<TilePos> Footprint(FurnitureDefinition def, int x, int y, int rotation)
    {
        var (w, h) = Size(def, rotation);
        for (int dy = 0; dy < h; dy++)
            for (int dx = 0; dx < w; dx++)
                yield return new TilePos(x + dx, y + dy);
    }

    public static IEnumerable<(TilePos Tile, string Role)> AccessTiles(FurnitureDefinition def, int x, int y, int rotation)
    {
        foreach (var a in def.AccessOffsets)
            yield return (Transform(def, x, y, rotation, a.Dx, a.Dy), a.Role);
    }

    public static TilePos? AccessTile(FurnitureDefinition def, FurnitureInstance f, string role)
    {
        foreach (var (tile, r) in AccessTiles(def, f.X, f.Y, f.Rotation))
            if (r == role) return tile;
        return null;
    }
}
