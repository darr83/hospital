using System;
using System.Collections.Generic;

namespace BlueprintHospital.Sim.World;

public readonly record struct TilePos(int X, int Y)
{
    public int ManhattanTo(TilePos o) => Math.Abs(X - o.X) + Math.Abs(Y - o.Y);
}

public readonly record struct TileRect(int X, int Y, int W, int H)
{
    public int Right => X + W;
    public int Bottom => Y + H;
    public int Area => W * H;

    public bool Contains(int x, int y) => x >= X && y >= Y && x < Right && y < Bottom;
    public bool Intersects(TileRect o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom;

    public static TileRect FromCorners(TilePos a, TilePos b)
    {
        int x0 = Math.Min(a.X, b.X), y0 = Math.Min(a.Y, b.Y);
        int x1 = Math.Max(a.X, b.X), y1 = Math.Max(a.Y, b.Y);
        return new TileRect(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    public IEnumerable<TilePos> Tiles()
    {
        for (int y = Y; y < Bottom; y++)
            for (int x = X; x < Right; x++)
                yield return new TilePos(x, y);
    }
}

/// <summary>Walls and doors live on the edges between tiles, not on tiles.</summary>
public enum EdgeDir
{
    /// <summary>The edge along the top of tile (X, Y): between (X, Y-1) and (X, Y).</summary>
    Horizontal,
    /// <summary>The edge along the left of tile (X, Y): between (X-1, Y) and (X, Y).</summary>
    Vertical
}

public readonly record struct EdgePos(int X, int Y, EdgeDir Dir)
{
    public TilePos SideA => Dir == EdgeDir.Horizontal ? new TilePos(X, Y - 1) : new TilePos(X - 1, Y);
    public TilePos SideB => new(X, Y);

    public static EdgePos Between(TilePos a, TilePos b)
    {
        if (a.X == b.X) return new EdgePos(a.X, Math.Max(a.Y, b.Y), EdgeDir.Horizontal);
        return new EdgePos(Math.Max(a.X, b.X), a.Y, EdgeDir.Vertical);
    }
}
