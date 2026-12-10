using System;
using System.Collections.Generic;
using BlueprintHospital.Sim.Core;

namespace BlueprintHospital.Sim.World;

/// <summary>Moves every walking agent along its path each simulation step. No teleporting: all travel is tile by tile.</summary>
public sealed class MovementSystem
{
    private readonly Simulation _sim;

    public MovementSystem(Simulation sim) => _sim = sim;

    /// <summary>Asks an agent to walk to a tile. Returns false when there is no route right now; the agent keeps the goal and retries.</summary>
    public bool MoveTo(Agent agent, TilePos goal)
    {
        agent.HasTarget = true;
        agent.TargetX = goal.X;
        agent.TargetY = goal.Y;
        return Repath(agent);
    }

    public void Stop(Agent agent)
    {
        agent.HasTarget = false;
        agent.Stuck = false;
        agent.Path.Clear();
        agent.PathIndex = 0;
    }

    /// <summary>Places an agent directly on a tile centre. Only used for the short hop between a bed and the tile beside it, and for spawning.</summary>
    public void Place(Agent agent, TilePos tile)
    {
        agent.X = tile.X + 0.5f;
        agent.Y = tile.Y + 0.5f;
    }

    private bool Repath(Agent agent)
    {
        var path = _sim.Paths.FindPath(agent.Tile, agent.Target);
        agent.PathIndex = 0;
        if (path == null)
        {
            agent.Path.Clear();
            agent.Stuck = true;
            return false;
        }
        agent.Path = path;
        agent.Stuck = false;
        if (path.Count == 0) SnapAndFinish(agent);
        return true;
    }

    private static void SnapAndFinish(Agent agent)
    {
        agent.X = agent.TargetX + 0.5f;
        agent.Y = agent.TargetY + 0.5f;
        agent.HasTarget = false;
        agent.Path.Clear();
        agent.PathIndex = 0;
    }

    public void RepathAll()
    {
        foreach (var a in AllAgents())
            if (a.HasTarget) Repath(a);
    }

    public void RetryStuck()
    {
        foreach (var a in AllAgents())
            if (a.HasTarget && a.Stuck) Repath(a);
    }

    private IEnumerable<Agent> AllAgents()
    {
        foreach (var s in _sim.State.Staff) yield return s;
        foreach (var p in _sim.State.Patients) yield return p;
    }

    public void Step()
    {
        float distance = (float)(_sim.Db.Settings.WalkSpeedTilesPerMinute / SimulationClock.StepsPerMinute);
        foreach (var s in _sim.State.Staff) Advance(s, distance);
        foreach (var p in _sim.State.Patients) Advance(p, distance);
    }

    private static void Advance(Agent agent, float budget)
    {
        if (!agent.HasTarget || agent.Stuck) return;
        while (budget > 0 && agent.PathIndex < agent.Path.Count)
        {
            var next = agent.Path[agent.PathIndex];
            float tx = next.X + 0.5f, ty = next.Y + 0.5f;
            float dx = tx - agent.X, dy = ty - agent.Y;
            float dist = MathF.Sqrt(dx * dx + dy * dy);
            if (dist <= budget)
            {
                agent.X = tx;
                agent.Y = ty;
                budget -= dist;
                agent.PathIndex++;
            }
            else
            {
                agent.X += dx / dist * budget;
                agent.Y += dy / dist * budget;
                budget = 0;
            }
        }
        if (agent.PathIndex >= agent.Path.Count) SnapAndFinish(agent);
    }
}
