using System;
using System.Collections.Generic;

namespace BlueprintHospital.Sim.World;

/// <summary>
/// A* over the tile grid, respecting walls, doors and blocking furniture. Agents only ask for a path when
/// their destination changes or the layout changes, so the cost is per decision, not per frame.
/// </summary>
public sealed class Pathfinder
{
    private readonly HospitalGrid _grid;
    private readonly int[] _cost;
    private readonly int[] _from;
    private readonly int[] _stamp;
    private int _search;
    private readonly PriorityQueue<int, int> _open = new();

    private static readonly int[] Dx = { 1, -1, 0, 0 };
    private static readonly int[] Dy = { 0, 0, 1, -1 };

    public Pathfinder(HospitalGrid grid)
    {
        _grid = grid;
        int n = grid.Width * grid.Height;
        _cost = new int[n];
        _from = new int[n];
        _stamp = new int[n];
    }

    /// <summary>Returns the tiles to walk through after the start tile, ending on the goal; empty if already there; null if unreachable.</summary>
    public List<TilePos>? FindPath(TilePos start, TilePos goal)
    {
        if (!_grid.InBounds(start.X, start.Y) || !_grid.InBounds(goal.X, goal.Y)) return null;
        if (start == goal) return new List<TilePos>();
        if (!_grid.IsWalkable(goal.X, goal.Y)) return null;

        _search++;
        _open.Clear();
        int startIdx = _grid.Index(start.X, start.Y);
        int goalIdx = _grid.Index(goal.X, goal.Y);
        _cost[startIdx] = 0;
        _from[startIdx] = -1;
        _stamp[startIdx] = _search;
        _open.Enqueue(startIdx, 0);

        while (_open.Count > 0)
        {
            int current = _open.Dequeue();
            if (current == goalIdx) return Reconstruct(goalIdx);
            int cx = current % _grid.Width, cy = current / _grid.Width;
            int baseCost = _cost[current];
            for (int d = 0; d < 4; d++)
            {
                if (!_grid.CanStep(cx, cy, Dx[d], Dy[d])) continue;
                int nx = cx + Dx[d], ny = cy + Dy[d];
                int next = _grid.Index(nx, ny);
                // Walking across open grass costs a little more so people prefer corridors and paths indoors.
                int step = _grid.KindAt[next] == HospitalGrid.KindGrass && !_grid.FoundationAt[next] ? 12 : 10;
                int cost = baseCost + step;
                if (_stamp[next] == _search && _cost[next] <= cost) continue;
                _stamp[next] = _search;
                _cost[next] = cost;
                _from[next] = current;
                int h = (Math.Abs(nx - goal.X) + Math.Abs(ny - goal.Y)) * 10;
                _open.Enqueue(next, cost + h);
            }
        }
        return null;
    }

    private List<TilePos> Reconstruct(int goalIdx)
    {
        var path = new List<TilePos>();
        for (int i = goalIdx; _from[i] != -1; i = _from[i])
            path.Add(new TilePos(i % _grid.Width, i / _grid.Width));
        path.Reverse();
        return path;
    }

    /// <summary>Flood fill of every tile reachable from a start tile. Used for "can patients get here" checks.</summary>
    public bool[] Reachable(TilePos start)
    {
        var seen = new bool[_grid.Width * _grid.Height];
        if (!_grid.InBounds(start.X, start.Y)) return seen;
        var queue = new Queue<int>();
        int s = _grid.Index(start.X, start.Y);
        seen[s] = true;
        queue.Enqueue(s);
        while (queue.Count > 0)
        {
            int current = queue.Dequeue();
            int cx = current % _grid.Width, cy = current / _grid.Width;
            for (int d = 0; d < 4; d++)
            {
                if (!_grid.CanStep(cx, cy, Dx[d], Dy[d])) continue;
                int next = _grid.Index(cx + Dx[d], cy + Dy[d]);
                if (seen[next]) continue;
                seen[next] = true;
                queue.Enqueue(next);
            }
        }
        return seen;
    }
}
