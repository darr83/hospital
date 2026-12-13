using System;
using System.Collections.Generic;
using BlueprintHospital.Sim.Construction;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>
/// The moving part of every doorway. Inside doors are a timber leaf with a vision panel that swings into the
/// room when someone walks up; outside doors are automatic glass sliders that part. Doors close behind people.
/// </summary>
public partial class DoorLayer : Node2D
{
    private const int T = GameRoot.Tile;

    private sealed class Leaf
    {
        public EdgePos Edge;
        public bool Exterior;
        public Vector2 Into;     // direction the leaf swings (into the room, away from the corridor)
        public Color Accent;
        public float Open;       // 0 closed .. 1 fully open
        public bool Wanted;
    }

    private readonly Simulation _sim;
    private readonly MapRenderer _map;
    private readonly Dictionary<EdgePos, Leaf> _leaves = new();
    private bool _stale = true;

    public DoorLayer(Simulation sim, MapRenderer map)
    {
        _sim = sim;
        _map = map;
        ZIndex = 3;
    }

    public override void _Ready() => _sim.Events.Subscribe<GridChangedEvent>(_ => _stale = true);

    private void Rebuild()
    {
        var old = new Dictionary<EdgePos, Leaf>(_leaves);
        _leaves.Clear();
        foreach (var d in _sim.State.Doors)
        {
            var e = d.Edge;
            var (a, b) = MapRenderer.Sides(e);
            var grid = _sim.Grid;
            var ra = _sim.RoomById(grid.RoomIdAt(a.X, a.Y));
            var rb = _sim.RoomById(grid.RoomIdAt(b.X, b.Y));
            // Swing away from the corridor (or from outside) so leaves never block the route past the door.
            bool intoA = rb == null || (ra != null && _sim.Db.Rooms[rb.DefId].IsCorridor && !_sim.Db.Rooms[ra.DefId].IsCorridor);
            var unit = e.Dir == EdgeDir.Horizontal ? new Vector2(0, 1) : new Vector2(1, 0);
            _leaves[e] = new Leaf
            {
                Edge = e, Exterior = ra == null || rb == null, Into = intoA ? -unit : unit,
                Accent = _map.DoorAccent(e) ?? new Color("#8e98a3"),
                Open = old.TryGetValue(e, out var was) ? was.Open : 0
            };
        }
        _stale = false;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_stale) Rebuild();
        foreach (var leaf in _leaves.Values) leaf.Wanted = false;
        foreach (var p in _sim.State.Patients) Sense(p);
        foreach (var s in _sim.State.Staff) if (s.OnSite) Sense(s);
        bool changed = false;
        float step = (float)delta;
        foreach (var leaf in _leaves.Values)
        {
            float target = leaf.Wanted ? 1 : 0;
            if (Mathf.IsEqualApprox(leaf.Open, target)) continue;
            if (leaf.Wanted && leaf.Open <= 0.001f) Audio.SoundManager.I?.DoorOpened(DoorCentre(leaf.Edge), leaf.Exterior);
            leaf.Open = Mathf.MoveToward(leaf.Open, target, step * (leaf.Wanted ? 5f : 2.2f));
            changed = true;
        }
        if (changed) QueueRedraw();
    }

    private static Vector2 DoorCentre(EdgePos e) => e.Dir == EdgeDir.Horizontal ? new Vector2(e.X + 0.5f, e.Y) : new Vector2(e.X, e.Y + 0.5f);

    /// <summary>Someone on the move opens any door on the edge of the tile they are standing in, once they are close.</summary>
    private void Sense(Agent agent)
    {
        if (!agent.HasTarget) return;
        int tx = (int)MathF.Floor(agent.X), ty = (int)MathF.Floor(agent.Y);
        Check(new EdgePos(tx, ty, EdgeDir.Horizontal), agent);
        Check(new EdgePos(tx, ty + 1, EdgeDir.Horizontal), agent);
        Check(new EdgePos(tx, ty, EdgeDir.Vertical), agent);
        Check(new EdgePos(tx + 1, ty, EdgeDir.Vertical), agent);
    }

    private void Check(EdgePos e, Agent agent)
    {
        if (!_leaves.TryGetValue(e, out var leaf)) return;
        var centre = e.Dir == EdgeDir.Horizontal ? new Vector2(e.X + 0.5f, e.Y) : new Vector2(e.X, e.Y + 0.5f);
        if (centre.DistanceSquaredTo(new Vector2(agent.X, agent.Y)) < 0.85f * 0.85f) leaf.Wanted = true;
    }

    public override void _Draw()
    {
        foreach (var leaf in _leaves.Values)
        {
            if (MapRenderer.WallStyle != 0 && leaf.Exterior) DrawStyledSliding(leaf);
            else if (MapRenderer.WallStyle != 0) DrawStyledSwing(leaf);
            else if (leaf.Exterior) DrawSliding(leaf);
            else DrawSwing(leaf);
        }
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    /// <summary>The door leaf for the new wall styles: a thicker leaf the full width of the opening, with the arc it swings through.</summary>
    private void DrawStyledSwing(Leaf leaf)
    {
        var k = MapRenderer.Look;
        var (a, b) = MapRenderer.EdgeLine(leaf.Edge);
        var dir = (b - a).Normalized();
        var hinge = a + dir * 0.1f * T;
        float length = 0.8f * T, thick = 0.14f * T;
        float eased = 1 - (1 - leaf.Open) * (1 - leaf.Open);
        float sign = dir.Cross(leaf.Into) > 0 ? 1 : -1;
        float closed = dir.Angle(), angle = closed + sign * eased * Mathf.DegToRad(84);
        // The floor marking of the door's swing, as on a plan.
        DrawSetTransformMatrix(Transform2D.Identity);
        float from = Math.Min(closed, closed + sign * Mathf.Pi / 2), to = Math.Max(closed, closed + sign * Mathf.Pi / 2);
        DrawArc(hinge, length, from, to, 14, new Color(0.2f, 0.25f, 0.3f, 0.16f), 1);
        DrawSetTransformMatrix(new Transform2D(angle, hinge));
        DrawRect(new Rect2(1.5f, -thick / 2 + 2.2f, length, thick), new Color(0, 0, 0, 0.14f + 0.08f * leaf.Open));
        var face = MapRenderer.WallStyle == 3 ? leaf.Accent.Lerp(Colors.White, 0.15f) : k.Timber;
        var body = new Rect2(0, -thick / 2, length, thick);
        DrawRect(body.Grow(0.9f), face.Darkened(0.55f));
        DrawRect(body, face);
        DrawRect(new Rect2(0, -thick / 2, length, thick * 0.35f), new Color(1, 1, 1, 0.25f));
        DrawRect(new Rect2(length * 0.46f, -thick / 2 + 0.5f, length * 0.3f, thick - 1f), new Color("#a9d8ee"));
        DrawRect(new Rect2(length * 0.46f, -thick / 2 + 0.5f, length * 0.3f, 0.8f), new Color(1, 1, 1, 0.7f));
        if (MapRenderer.WallStyle != 3) DrawRect(new Rect2(0, -thick / 2, 2f, thick), leaf.Accent);
        foreach (float side in new[] { -1f, 1f })
            DrawRect(new Rect2(length * 0.84f, side > 0 ? thick / 2 : -thick / 2 - 1.8f, 0.12f * T, 1.8f), new Color("#c3c9cf"));
    }

    private void DrawStyledSliding(Leaf leaf)
    {
        var k = MapRenderer.Look;
        var (a, b) = MapRenderer.EdgeLine(leaf.Edge);
        var dir = (b - a).Normalized();
        var n = new Vector2(-dir.Y, dir.X);
        var mid = (a + b) / 2;
        float panel = 0.39f * T, slide = leaf.Open * 0.33f * T, thick = 0.1f * T;
        DrawSetTransformMatrix(Transform2D.Identity);
        foreach (float side in new[] { -1f, 1f })
        {
            var from = mid + dir * side * (0.01f * T + slide) + n * side * 1.1f;
            var to = from + dir * side * panel;
            DrawLine(from + new Vector2(1, 1.6f), to + new Vector2(1, 1.6f), new Color(0, 0, 0, 0.16f), thick);
            DrawLine(from, to, k.Frame.Darkened(0.5f), thick + 1.6f);
            DrawLine(from, to, k.Glass, thick);
            DrawLine(from - n * thick * 0.2f, to - n * thick * 0.2f, k.GlassLight, thick * 0.3f);
        }
    }

    private void DrawSwing(Leaf leaf)
    {
        var (a, b) = MapRenderer.EdgeLine(leaf.Edge);
        var dir = (b - a).Normalized();
        var hinge = a + dir * 0.1f * T;
        float length = 0.8f * T, thick = 0.055f * T;
        // The leaf turns about its hinge towards the room; eased so it slows as it reaches fully open.
        float eased = 1 - (1 - leaf.Open) * (1 - leaf.Open);
        float sign = dir.Cross(leaf.Into) > 0 ? 1 : -1;
        float angle = dir.Angle() + sign * eased * Mathf.DegToRad(82);
        DrawSetTransformMatrix(new Transform2D(angle, hinge));
        if (leaf.Open > 0.02f)
        {
            // Shadow of the open leaf on the floor.
            DrawRect(new Rect2(1.5f, -thick / 2 + 2f, length, thick), new Color(0, 0, 0, 0.16f * leaf.Open));
        }
        var wood = new Color("#c8a676");
        var body = new Rect2(0, -thick / 2, length, thick);
        DrawRect(body.Grow(0.8f), new Color("#5d4a33"));
        DrawRect(body, wood);
        DrawRect(new Rect2(0, -thick / 2, length, thick * 0.4f), new Color(1, 1, 1, 0.22f));
        // Vision panel, kick-plate ends and lever handles either side.
        DrawRect(new Rect2(length * 0.5f, -thick / 2 + 0.3f, length * 0.26f, thick - 0.6f), new Color("#a9d4e8"));
        DrawRect(new Rect2(length * 0.5f, -thick / 2 + 0.3f, length * 0.26f, 0.7f), new Color(1, 1, 1, 0.7f));
        DrawRect(new Rect2(0, -thick / 2, 1.5f, thick), leaf.Accent);
        DrawRect(new Rect2(length - 1.5f, -thick / 2, 1.5f, thick), new Color("#9aa3ad"));
        foreach (float side in new[] { -1f, 1f })
            DrawRect(new Rect2(length * 0.84f, side > 0 ? thick / 2 : -thick / 2 - 1.6f, 0.11f * T, 1.6f), new Color("#b9c0c7"));
        DrawCircle(Vector2.Zero, 1.3f, new Color("#6d747c"));
    }

    private void DrawSliding(Leaf leaf)
    {
        var (a, b) = MapRenderer.EdgeLine(leaf.Edge);
        var dir = (b - a).Normalized();
        var n = new Vector2(-dir.Y, dir.X);
        var mid = (a + b) / 2;
        float panel = 0.4f * T, slide = leaf.Open * 0.34f * T, thick = 0.06f * T;
        DrawSetTransformMatrix(Transform2D.Identity);
        foreach (float side in new[] { -1f, 1f })
        {
            var from = mid + dir * side * (0.01f * T + slide) + n * side * 0.7f;
            var to = from + dir * side * panel;
            DrawLine(from + new Vector2(1, 1.5f), to + new Vector2(1, 1.5f), new Color(0, 0, 0, 0.15f), thick);
            DrawLine(from, to, new Color("#4f5a64"), thick + 1.4f);
            DrawLine(from, to, new Color("#9fd0e6"), thick);
            DrawLine(from - n * 0.5f, to - n * 0.5f, new Color(1, 1, 1, 0.65f), 0.8f);
            DrawLine(from + dir * side * panel * 0.45f - n * thick, from + dir * side * panel * 0.45f + n * thick, new Color("#e9eef2"), 1.2f);
        }
    }
}
