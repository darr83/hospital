using System;
using System.Collections.Generic;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>
/// Draws in metres on a canvas item, with a transform stack like the approved art mockups' canvas code:
/// rounded rectangles with soft shadows, ellipses, circles, lines and text. One metre is one tile.
/// </summary>
public sealed class Painter
{
    /// <summary>
    /// Everything is laid out at twice the world's pixel density, then scaled down, so edges, outlines, corner
    /// radii and lettering stay crisp when the camera zooms in or the window is larger than the design size.
    /// </summary>
    private const float Fine = 2f;
    public const float M = GameRoot.Tile * Fine;
    private static readonly Transform2D Base = new(0, new Vector2(1 / Fine, 1 / Fine), 0, Vector2.Zero);
    private static readonly Color ShadowColour = new(0, 0, 0, 0.26f);
    private readonly CanvasItem _ci;
    private readonly Stack<Transform2D> _stack = new();
    private readonly Dictionary<(Color, int, int, bool), StyleBoxFlat> _boxes = new();
    private readonly Dictionary<(int, int, int), StyleBoxFlat> _shadows = new();
    private Transform2D _m = Base;

    public Painter(CanvasItem ci) => _ci = ci;

    /// <summary>
    /// Draws from the shared stamp texture instead of outlining every shape. It is used for whatever is redrawn
    /// every frame (people, dirt), where it is many times quicker; the look is the same at normal sizes.
    /// </summary>
    public bool Fast { get; set; }

    public Font Font { get; set; } = ThemeDB.FallbackFont;
    public Font Bold { get; set; } = ThemeDB.FallbackFont;

    public void Reset()
    {
        _stack.Clear();
        _m = Base;
        _ci.DrawSetTransformMatrix(Transform2D.Identity);
    }

    /// <summary>Runs the drawing with the origin moved to (x, y) metres and rotated by deg degrees (clockwise).</summary>
    public void At(float x, float y, float deg, Action draw)
    {
        _stack.Push(_m);
        _m *= new Transform2D(Mathf.DegToRad(deg), new Vector2(x * M, y * M));
        try { draw(); }
        finally { _m = _stack.Pop(); Done(); }
    }

    /// <summary>As At, but drawn smaller or larger (children are drawn at about three quarters size).</summary>
    public void At(float x, float y, float deg, float scale, Action draw)
    {
        _stack.Push(_m);
        _m *= new Transform2D(Mathf.DegToRad(deg), new Vector2(scale, scale), 0, new Vector2(x * M, y * M));
        try { draw(); }
        finally { _m = _stack.Pop(); Done(); }
    }

    private void Apply() => _ci.DrawSetTransformMatrix(_m);

    /// <summary>Once the outermost drawing is finished the canvas goes back to plain world pixels for the caller's own drawing.</summary>
    private void Done()
    {
        if (_stack.Count == 0) _ci.DrawSetTransformMatrix(Transform2D.Identity);
    }

    /// <summary>The light comes from the top left of the screen, so shadows fall the same way however an item is turned.</summary>
    private Vector2 ShadowOffset(float scale = 1f)
    {
        var v = _m.BasisXformInv(new Vector2(1.4f, 2.1f) * scale);
        float len = _m.X.LengthSquared();
        return len > 0.0001f ? v / len : v;
    }

    private StyleBoxFlat Box(Color c, float radius, bool stroke)
    {
        var key = (c, (int)Math.Round(radius * M), 0, stroke);
        if (_boxes.TryGetValue(key, out var box)) return box;
        box = new StyleBoxFlat { BgColor = c, AntiAliasing = true, AntiAliasingSize = 0.7f };
        box.SetCornerRadiusAll(key.Item2);
        if (stroke)
        {
            box.SetBorderWidthAll(1);
            box.BorderColor = new Color(c.Darkened(0.45f), Math.Min(1f, c.A) * 0.55f);
            box.BorderBlend = false;
        }
        _boxes[key] = box;
        return box;
    }

    /// <summary>Rounded rectangle. blur &gt; 0 adds a soft drop shadow of that many pixels.</summary>
    public void R(float x, float y, float w, float h, float r, Color c, float blur = 0, bool stroke = true)
    {
        if (w < 0) { x += w; w = -w; }
        if (h < 0) { y += h; h = -h; }
        if (blur > 0) Shadow(x, y, w, h, r, blur);
        Apply();
        if (Fast)
        {
            FastBox(new Rect2(x * M, y * M, w * M, h * M), Math.Min(r, Math.Min(w, h) / 2) * M, c, stroke, 0);
            Done();
            return;
        }
        Box(c, Math.Min(r, Math.Min(w, h) / 2), stroke).Draw(_ci.GetCanvasItem(), new Rect2(x * M, y * M, w * M, h * M));
        Done();
    }

    private static Color Edge(Color c) => new(c.Lerp(c.Darkened(0.45f), 0.55f), c.A);

    private void Stamp(Rect2 source, Rect2 target, Color c) => _ci.DrawTextureRectRegion(Stamps.Atlas, target, source, c);

    private void Patch(Rect2 rect, float radius, Color c, int kind)
    {
        if (rect.Size.X <= 0 || rect.Size.Y <= 0) return;
        int want = (int)Math.Round(Math.Min(radius, Math.Min(rect.Size.X, rect.Size.Y) / 2));
        if (want < 1 && kind == 0) { Stamp(Stamps.Solid, rect, c); return; }
        var (source, margin) = Stamps.Rounded(Math.Max(1, want), kind);
        var m = new Vector2(margin, margin);
        RenderingServer.CanvasItemAddNinePatch(_ci.GetCanvasItem(), rect, source, Stamps.Atlas.GetRid(), m, m,
            RenderingServer.NinePatchAxisMode.Stretch, RenderingServer.NinePatchAxisMode.Stretch, true, c);
    }

    /// <summary>A rounded box from stamps: a darker rim, the fill, and for shaded boxes a second colour fading across it.</summary>
    private void FastBox(Rect2 rect, float radius, Color c, bool stroke, int fade, Color? fadeTo = null)
    {
        var fill = fadeTo ?? c;
        if (stroke && rect.Size.X > 3 && rect.Size.Y > 3)
        {
            Patch(rect, radius, Edge(fill.Lerp(c, 0.5f)), 0);
            rect = rect.Grow(-1);
            radius = Math.Max(0, radius - 1);
        }
        Patch(rect, radius, fill, 0);
        if (fade != 0) Patch(rect, radius, c, fade);
    }

    public void E(float x, float y, float rx, float ry, Color c, bool shadow = false, bool stroke = true)
    {
        Apply();
        if (Fast)
        {
            Vector2 centre = new(x * M, y * M), half = new(rx * M, ry * M);
            if (shadow) Stamp(Stamps.Disc, new Rect2(centre + ShadowOffset() - half, half * 2), ShadowColour);
            if (stroke) Stamp(Stamps.Disc, new Rect2(centre - half - new Vector2(0.5f, 0.5f), half * 2 + Vector2.One), Edge(c));
            Stamp(Stamps.Disc, new Rect2(centre - half, half * 2), c);
            Done();
            return;
        }
        var pts = Ellipse(x * M, y * M, rx * M, ry * M);
        if (shadow)
        {
            var off = new Vector2[pts.Length];
            var so = ShadowOffset();
            for (int i = 0; i < pts.Length; i++) off[i] = pts[i] + so;
            _ci.DrawColoredPolygon(off, ShadowColour);
        }
        _ci.DrawColoredPolygon(pts, c);
        if (stroke)
        {
            var loop = new Vector2[pts.Length + 1];
            pts.CopyTo(loop, 0);
            loop[^1] = pts[0];
            _ci.DrawPolyline(loop, new Color(c.Darkened(0.45f), 0.5f), 1, true);
        }
        Done();
    }

    public void C(float x, float y, float r, Color c, bool shadow = false, bool stroke = true)
    {
        if (Fast)
        {
            E(x, y, r, r, c, shadow, stroke && r * M > 2.5f);
            return;
        }
        Apply();
        if (shadow) _ci.DrawCircle(new Vector2(x * M, y * M) + ShadowOffset(), r * M + 0.5f, ShadowColour, true, -1, true);
        _ci.DrawCircle(new Vector2(x * M, y * M), r * M, c, true, -1, true);
        if (stroke && r * M > 2.5f) _ci.DrawArc(new Vector2(x * M, y * M), r * M, 0, Mathf.Tau, 20, new Color(c.Darkened(0.45f), 0.5f), 1, true);
        Done();
    }

    public void L(float x1, float y1, float x2, float y2, Color c, float w = 0.03f)
    {
        if (Fast)
        {
            Vector2 a = new(x1 * M, y1 * M), b = new(x2 * M, y2 * M);
            float width = Math.Max(1, w * M);
            _ci.DrawSetTransformMatrix(_m * new Transform2D((b - a).Angle(), a));
            Stamp(Stamps.Solid, new Rect2(0, -width / 2, a.DistanceTo(b), width), c);
            Done();
            return;
        }
        Apply();
        _ci.DrawLine(new Vector2(x1 * M, y1 * M), new Vector2(x2 * M, y2 * M), c, Math.Max(1, w * M), true);
        Done();
    }

    /// <summary>
    /// Rounded rectangle shaded from one colour to another (top to bottom, or left to right when across is set),
    /// which is what makes metal, cushions and glass look rounded rather than flat.
    /// </summary>
    public void G(float x, float y, float w, float h, float r, Color from, Color to, bool across = false, float blur = 0, bool stroke = true)
    {
        if (w < 0) { x += w; w = -w; }
        if (h < 0) { y += h; h = -h; }
        if (w <= 0 || h <= 0) return;
        if (blur > 0) Shadow(x, y, w, h, r, blur);
        Apply();
        r = Math.Min(r, Math.Min(w, h) / 2);
        if (Fast)
        {
            FastBox(new Rect2(x * M, y * M, w * M, h * M), r * M, from, stroke, across ? 2 : 1, to);
            Done();
            return;
        }
        float px = x * M, py = y * M, pw = w * M, ph = h * M, pr = r * M;
        int steps = pr < 1.5f ? 1 : pr < 5 ? 3 : 5;
        var pts = new List<Vector2>(4 * (steps + 1));
        void Corner(float cx, float cy, float start)
        {
            if (steps == 1) { pts.Add(new Vector2(cx + (Mathf.Cos(start) + Mathf.Cos(start + Mathf.Pi / 2)) * pr, cy + (Mathf.Sin(start) + Mathf.Sin(start + Mathf.Pi / 2)) * pr)); return; }
            for (int i = 0; i <= steps; i++)
            {
                float a = start + i * Mathf.Pi / 2 / steps;
                pts.Add(new Vector2(cx + Mathf.Cos(a) * pr, cy + Mathf.Sin(a) * pr));
            }
        }
        Corner(px + pw - pr, py + pr, -Mathf.Pi / 2);
        Corner(px + pw - pr, py + ph - pr, 0);
        Corner(px + pr, py + ph - pr, Mathf.Pi / 2);
        Corner(px + pr, py + pr, Mathf.Pi);
        var arr = pts.ToArray();
        var cols = new Color[arr.Length];
        for (int i = 0; i < arr.Length; i++)
            cols[i] = from.Lerp(to, Math.Clamp(across ? (arr[i].X - px) / pw : (arr[i].Y - py) / ph, 0, 1));
        _ci.DrawPolygon(arr, cols);
        var loop = new Vector2[arr.Length + 1];
        arr.CopyTo(loop, 0);
        loop[^1] = arr[0];
        var mid = from.Lerp(to, 0.5f);
        _ci.DrawPolyline(loop, stroke ? new Color(mid.Darkened(0.45f), Math.Min(1f, mid.A) * 0.6f) : mid, 1, true);
        Done();
    }

    /// <summary>
    /// A soft shadow on its own, for things that stand clear of the floor. blur is how far the shadow spreads, in
    /// world pixels; it is solid under the object and fades out across that distance.
    /// </summary>
    public void Shadow(float x, float y, float w, float h, float r, float blur, float alpha = 0.24f)
    {
        Apply();
        if (Fast)
        {
            var so = ShadowOffset(blur > 7 ? 1.6f : 1f);
            Patch(new Rect2(x * M + so.X, y * M + so.Y, w * M, h * M), Math.Min(r, Math.Min(w, h) / 2) * M, new Color(0, 0, 0, alpha * 0.8f), 0);
            Done();
            return;
        }
        int spread = Math.Max(1, (int)Math.Round(blur * Fine * 0.75f));
        int radius = (int)Math.Round(Math.Min(r, Math.Min(w, h) / 2) * M);
        var key = (radius, spread, (int)(alpha * 100));
        if (!_shadows.TryGetValue(key, out var box))
        {
            var colour = new Color(0, 0, 0, alpha);
            box = new StyleBoxFlat { BgColor = colour, ShadowColor = colour, ShadowSize = spread, AntiAliasing = false };
            box.SetCornerRadiusAll(radius);
            _shadows[key] = box;
        }
        // The solid part is pulled in a little so the soft edge straddles the outline of the object.
        float inset = spread * 0.45f;
        var off = ShadowOffset(blur > 7 ? 1.6f : 1f);
        var rect = new Rect2(x * M + off.X + inset, y * M + off.Y + inset, w * M - inset * 2, h * M - inset * 2);
        if (rect.Size.X > 1 && rect.Size.Y > 1) box.Draw(_ci.GetCanvasItem(), rect);
        Done();
    }

    /// <summary>Part of a circle's outline, in degrees clockwise from the +x axis.</summary>
    public void Arc(float x, float y, float r, float fromDeg, float toDeg, Color c, float w = 0.03f)
    {
        Apply();
        _ci.DrawArc(new Vector2(x * M, y * M), r * M, Mathf.DegToRad(fromDeg), Mathf.DegToRad(toDeg),
            Math.Max(6, (int)(Math.Abs(toDeg - fromDeg) / 12)), c, Math.Max(1, w * M), true);
        Done();
    }

    /// <summary>A circle shaded from a bright spot at the top left, for domes, knobs and bottles.</summary>
    public void Ball(float x, float y, float r, Color c, bool shadow = false)
    {
        C(x, y, r, c, shadow);
        C(x - r * 0.28f, y - r * 0.3f, r * 0.45f, new Color(1, 1, 1, 0.28f), false, false);
    }

    /// <summary>A ring or a dot given in world pixels (not metres), for markers around people.</summary>
    public void RingPx(Vector2 centre, float radius, Color c)
    {
        _ci.DrawSetTransformMatrix(Transform2D.Identity);
        Stamp(Stamps.Ring, new Rect2(centre - Vector2.One * radius, Vector2.One * radius * 2), c);
    }

    public void DotPx(Vector2 centre, float radius, Color c)
    {
        _ci.DrawSetTransformMatrix(Transform2D.Identity);
        Stamp(Stamps.Disc, new Rect2(centre - Vector2.One * radius, Vector2.One * radius * 2), c);
    }

    public void Poly(Vector2[] metres, Color c)
    {
        Apply();
        var pts = new Vector2[metres.Length];
        for (int i = 0; i < pts.Length; i++) pts[i] = metres[i] * M;
        _ci.DrawColoredPolygon(pts, c);
        Done();
    }

    /// <summary>Text centred on (x, y) metres, size in metres.</summary>
    public void Text(string text, float x, float y, float size, Color c, bool bold = true)
    {
        Apply();
        var font = bold ? Bold : Font;
        int px = Math.Max(6, (int)Math.Round(size * M));
        var dim = font.GetStringSize(text, HorizontalAlignment.Left, -1, px);
        _ci.DrawString(font, new Vector2(x * M - dim.X / 2, y * M + font.GetAscent(px) - dim.Y / 2), text, HorizontalAlignment.Left, -1, px, c);
        Done();
    }

    public float TextWidth(string text, float size, bool bold = true) =>
        (bold ? Bold : Font).GetStringSize(text, HorizontalAlignment.Left, -1, Math.Max(6, (int)Math.Round(size * M))).X / M;

    private static Vector2[] Ellipse(float cx, float cy, float rx, float ry)
    {
        int n = Math.Clamp((int)(Math.Max(rx, ry) * 1.2f) + 10, 12, 40);
        var pts = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.Tau / n;
            pts[i] = new Vector2(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry);
        }
        return pts;
    }

    public static Color Hex(string hex) => new(hex);
    public static Color Lt(Color c, float t) => c.Lerp(Colors.White, t);
    public static Color Dk(Color c, float t) => c.Lerp(Colors.Black, t);
}
