using System;
using System.Collections.Generic;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>
/// Alternative looks for walls, windows and doorways, chosen with WallStyle. 0 is the original look; the others
/// share one way of building a wall (shadow, outline, body, outer leaf, flush windows, proper door openings)
/// and differ in materials. Started for review with "-- --walls=N".
/// </summary>
public partial class MapRenderer
{
    /// <summary>0 original, 1 slate, 2 brick and plaster, 3 light modern (Darren's choice, the default).</summary>
    public static int WallStyle { get; set; } = 3;

    public readonly record struct WallLook(
        float Outer, float Inner, Color Body, Color BodyInner, Color Outline, Color Leaf, Color LeafAlt, float LeafShare,
        Color Frame, Color Glass, Color GlassLight, Color Jamb, bool AccentJambs, Color Timber);

    public static WallLook Look => WallStyle switch
    {
        1 => new(0.34f, 0.2f, new Color("#586472"), new Color("#667382"), new Color("#2c333c"), new Color("#586472"), new Color("#586472"), 0f,
            new Color("#e8edf2"), new Color("#8fd0ee"), new Color("#c9ecfa"), new Color("#e8edf2"), true, new Color("#c9a26b")),
        2 => new(0.4f, 0.18f, new Color("#f1efe9"), new Color("#f1efe9"), new Color("#5a5148"), new Color("#b5694a"), new Color("#9c563b"), 0.56f,
            new Color("#ffffff"), new Color("#86c3de"), new Color("#c4e6f3"), new Color("#ffffff"), false, new Color("#b98a55")),
        _ => new(0.32f, 0.16f, new Color("#f4f5f6"), new Color("#f4f5f6"), new Color("#8b96a1"), new Color("#cfd6dc"), new Color("#cfd6dc"), 0.34f,
            new Color("#39434d"), new Color("#7cc4e2"), new Color("#bfe6f5"), new Color("#39434d"), true, new Color("#d8dde2"))
    };

    private void DrawStyledWalls(List<WallRun> runs, List<(EdgePos Edge, int Out)> windows, List<EdgePos> doors)
    {
        var k = Look;
        float Th(WallRun r) => (r.Ext ? k.Outer : k.Inner) * T;
        void Band(WallRun r, float width, Color colour, Vector2 offset, float padA, float padB)
        {
            var dir = (r.B - r.A).Normalized();
            DrawLine(r.A - dir * padA + offset, r.B + dir * padB + offset, colour, width);
        }

        // Shadow on the floor, a dark outline, then the wall itself. Ends overlap so corners and junctions join cleanly.
        foreach (var r in runs) Band(r, Th(r) + 6, new Color(0, 0, 0, 0.08f), new Vector2(2.4f, 3.6f), Th(r) / 2, Th(r) / 2);
        foreach (var r in runs) Band(r, Th(r) + 2, new Color(0, 0, 0, 0.12f), new Vector2(1.2f, 2f), Th(r) / 2, Th(r) / 2);
        foreach (var r in runs) Band(r, Th(r) + 2f, k.Outline, Vector2.Zero, Th(r) / 2 + 1f, Th(r) / 2 + 1f);
        foreach (var r in runs) if (!r.Ext) Band(r, Th(r), k.BodyInner, Vector2.Zero, Th(r) / 2, Th(r) / 2);
        foreach (var r in runs) if (r.Ext) Band(r, Th(r), k.Body, Vector2.Zero, Th(r) / 2, Th(r) / 2);

        // The outer leaf of an outside wall (brick, or a stone coping), turning corners with the wall.
        if (k.LeafShare > 0)
            foreach (var r in runs)
            {
                if (!r.Ext) continue;
                float half = Th(r) / 2, leaf = Th(r) * k.LeafShare;
                float Pad(float corner) => corner > 0 ? half : corner < 0 ? -(half - leaf) : 0;
                var off = r.Out * (half - leaf / 2);
                var dir = (r.B - r.A).Normalized();
                Vector2 a = r.A - dir * Pad(r.PadA) + off, b = r.B + dir * Pad(r.PadB) + off;
                DrawLine(a, b, k.Leaf, leaf);
                if (k.Leaf != k.LeafAlt)
                {
                    // Two courses of brick, the joints staggered.
                    DrawDashedLine(a - r.Out * (leaf / 4), b - r.Out * (leaf / 4), k.LeafAlt, leaf / 2, 0.22f * T, false);
                    DrawDashedLine(a + dir * 0.11f * T + r.Out * (leaf / 4), b + r.Out * (leaf / 4), k.LeafAlt, leaf / 2, 0.22f * T, false);
                    DrawLine(a, b, new Color(0.95f, 0.9f, 0.84f, 0.35f), 0.6f);
                }
                DrawLine(a - r.Out * (leaf / 2), b - r.Out * (leaf / 2), new Color(0, 0, 0, 0.28f), 0.8f);
            }

        // Light along the top-left edge of every wall.
        foreach (var r in runs)
        {
            var dir = (r.B - r.A).Normalized();
            var side = Math.Abs(dir.X) > 0.5f ? new Vector2(0, -1) : new Vector2(-1, 0);
            if (r.Ext && r.Out == side && k.LeafShare > 0) continue;
            DrawLine(r.A + side * (Th(r) / 2 - 0.8f), r.B + side * (Th(r) / 2 - 0.8f), new Color(1, 1, 1, WallStyle == 1 ? 0.28f : 0.8f), 1);
        }

        foreach (var (e, o) in windows) DrawStyledWindow(e, o, k);
        foreach (var e in doors) DrawStyledDoorway(e, k);
    }

    /// <summary>A window set flush in the wall, the full thickness of it: frame, glass with a glint, jamb and mullion.</summary>
    private void DrawStyledWindow(EdgePos e, int outward, WallLook k)
    {
        var (a, b) = EdgeLine(e);
        var dir = (b - a).Normalized();
        var n = (e.Dir == EdgeDir.Horizontal ? new Vector2(0, 1) : new Vector2(1, 0)) * outward;
        int along = e.Dir == EdgeDir.Horizontal ? e.X : e.Y;
        bool first = along % 4 == 1;
        float th = k.Outer * T, frame = 0.05f * T;
        // The pair of panes sits a little in from each end of its two-metre opening.
        if (first) a += dir * 0.12f * T; else b -= dir * 0.12f * T;
        DrawLine(a, b, k.Outline, th + 2);
        DrawLine(a, b, k.Frame, th);
        DrawLine(a + dir * (first ? frame : 0), b - dir * (first ? 0 : frame), k.Glass, th - frame * 2);
        DrawLine(a + dir * frame - n * th * 0.16f, b - dir * frame - n * th * 0.16f, k.GlassLight, th * 0.22f);
        DrawLine(a + dir * 0.18f * T + n * th * 0.1f, a + dir * 0.4f * T + n * th * 0.1f, new Color(1, 1, 1, 0.75f), 1.2f);
        var across = n * (th / 2);
        var mullion = first ? b : a;
        DrawLine(mullion - across, mullion + across, k.Frame, frame);
        if (WallStyle == 2)
        {
            // Stone sill on the outside face.
            DrawLine(a + n * (th / 2 + 1.2f), b + n * (th / 2 + 1.2f), new Color("#d8d3c8"), 2.6f);
            DrawLine(a + n * (th / 2 + 2.6f), b + n * (th / 2 + 2.6f), new Color(0, 0, 0, 0.25f), 0.8f);
        }
    }

    /// <summary>The fixed parts of a doorway: a clear opening the full width of the tile, jambs, a threshold and, outside, a mat.</summary>
    private void DrawStyledDoorway(EdgePos e, WallLook k)
    {
        var (a, b) = EdgeLine(e);
        var dir = (b - a).Normalized();
        var n = new Vector2(-dir.Y, dir.X);
        bool ext = IsExterior(e);
        float th = (ext ? k.Outer : k.Inner) * T;
        var jamb = k.AccentJambs ? DoorAccent(e) ?? k.Jamb : k.Jamb;
        if (ext)
        {
            var (sa, _) = Sides(e);
            bool aOut = _sim.Grid.RoomIdAt(sa.X, sa.Y) == 0;
            var o = (e.Dir == EdgeDir.Horizontal ? new Vector2(0, 1) : new Vector2(1, 0)) * (aOut ? -1 : 1);
            var c = (a + b) / 2 + o * (th / 2 + 0.36f * T);
            var size = e.Dir == EdgeDir.Horizontal ? new Vector2(0.9f, 0.6f) * T : new Vector2(0.6f, 0.9f) * T;
            var mat = new Rect2(c - size / 2, size);
            DrawRect(mat, new Color("#3d434b"));
            DrawRect(mat, new Color("#22262b"), false, 1);
        }
        // Threshold: a strip of pale flooring through the wall, edged in metal.
        DrawLine(a, b, new Color("#aab1b8"), th);
        DrawLine(a, b, new Color("#dfe3e7"), th - 3);
        float post = 0.12f * T;
        foreach (var at in new[] { a + dir * post / 2, b - dir * post / 2 })
        {
            var half = dir * (post / 2) + n * (th / 2 + 1.5f);
            var rect = new Rect2(at - half.Abs(), half.Abs() * 2);
            DrawRect(new Rect2(rect.Position + new Vector2(1, 1.6f), rect.Size), new Color(0, 0, 0, 0.2f));
            DrawRect(rect, jamb);
            DrawRect(rect, jamb.Darkened(0.45f), false, 1);
        }
    }
}
