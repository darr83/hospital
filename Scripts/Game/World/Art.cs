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
    public const float M = GameRoot.Tile;
    private static readonly Color ShadowColour = new(0, 0, 0, 0.26f);
    private readonly CanvasItem _ci;
    private readonly Stack<Transform2D> _stack = new();
    private readonly Dictionary<(Color, int, int, bool), StyleBoxFlat> _boxes = new();
    private Transform2D _m = Transform2D.Identity;

    public Painter(CanvasItem ci) => _ci = ci;

    public Font Font { get; set; } = ThemeDB.FallbackFont;
    public Font Bold { get; set; } = ThemeDB.FallbackFont;

    public void Reset()
    {
        _stack.Clear();
        _m = Transform2D.Identity;
        _ci.DrawSetTransformMatrix(_m);
    }

    /// <summary>Runs the drawing with the origin moved to (x, y) metres and rotated by deg degrees (clockwise).</summary>
    public void At(float x, float y, float deg, Action draw)
    {
        _stack.Push(_m);
        _m *= new Transform2D(Mathf.DegToRad(deg), new Vector2(x * M, y * M));
        try { draw(); }
        finally { _m = _stack.Pop(); }
    }

    /// <summary>As At, but drawn smaller or larger (children are drawn at about three quarters size).</summary>
    public void At(float x, float y, float deg, float scale, Action draw)
    {
        _stack.Push(_m);
        _m *= new Transform2D(Mathf.DegToRad(deg), new Vector2(scale, scale), 0, new Vector2(x * M, y * M));
        try { draw(); }
        finally { _m = _stack.Pop(); }
    }

    private void Apply() => _ci.DrawSetTransformMatrix(_m);

    private StyleBoxFlat Box(Color c, float radius, float blur, bool stroke)
    {
        var key = (c, (int)Math.Round(radius * M), (int)Math.Round(blur), stroke);
        if (_boxes.TryGetValue(key, out var box)) return box;
        box = new StyleBoxFlat { BgColor = c, AntiAliasing = true, AntiAliasingSize = 0.7f };
        box.SetCornerRadiusAll(key.Item2);
        if (key.Item3 > 0)
        {
            box.ShadowColor = ShadowColour;
            box.ShadowSize = key.Item3;
            box.ShadowOffset = new Vector2(1.2f, 1.8f);
        }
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
        Apply();
        Box(c, Math.Min(r, Math.Min(w, h) / 2), blur, stroke).Draw(_ci.GetCanvasItem(), new Rect2(x * M, y * M, w * M, h * M));
    }

    public void E(float x, float y, float rx, float ry, Color c, bool shadow = false, bool stroke = true)
    {
        Apply();
        var pts = Ellipse(x * M, y * M, rx * M, ry * M);
        if (shadow)
        {
            var off = new Vector2[pts.Length];
            for (int i = 0; i < pts.Length; i++) off[i] = pts[i] + new Vector2(1.2f, 1.8f);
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
    }

    public void C(float x, float y, float r, Color c, bool shadow = false, bool stroke = true)
    {
        Apply();
        if (shadow) _ci.DrawCircle(new Vector2(x * M + 1.2f, y * M + 1.8f), r * M + 0.5f, ShadowColour, true, -1, true);
        _ci.DrawCircle(new Vector2(x * M, y * M), r * M, c, true, -1, true);
        if (stroke && r * M > 2.5f) _ci.DrawArc(new Vector2(x * M, y * M), r * M, 0, Mathf.Tau, 20, new Color(c.Darkened(0.45f), 0.5f), 1, true);
    }

    public void L(float x1, float y1, float x2, float y2, Color c, float w = 0.03f)
    {
        Apply();
        _ci.DrawLine(new Vector2(x1 * M, y1 * M), new Vector2(x2 * M, y2 * M), c, Math.Max(1, w * M), true);
    }

    public void Poly(Vector2[] metres, Color c)
    {
        Apply();
        var pts = new Vector2[metres.Length];
        for (int i = 0; i < pts.Length; i++) pts[i] = metres[i] * M;
        _ci.DrawColoredPolygon(pts, c);
    }

    /// <summary>Text centred on (x, y) metres, size in metres.</summary>
    public void Text(string text, float x, float y, float size, Color c, bool bold = true)
    {
        Apply();
        var font = bold ? Bold : Font;
        int px = Math.Max(6, (int)Math.Round(size * M));
        var dim = font.GetStringSize(text, HorizontalAlignment.Left, -1, px);
        _ci.DrawString(font, new Vector2(x * M - dim.X / 2, y * M + font.GetAscent(px) - dim.Y / 2), text, HorizontalAlignment.Left, -1, px, c);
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

/// <summary>
/// The approved "Realistic Detailed" surfaces, generated once at start-up: speckled vinyl, wooden planks,
/// tiles, carpet, grass, paving and tarmac. Textures are 32 pixels per metre and tile seamlessly in world space.
/// </summary>
public static class Surfaces
{
    private static readonly Dictionary<string, Texture2D> Cache = new();
    private static uint _seed = 12345;

    private static float Rnd()
    {
        _seed = _seed * 1664525 + 1013904223;
        return (_seed >> 8) / 16777216f;
    }

    public static Texture2D Get(string kind, Color baseColour)
    {
        string key = kind + baseColour.ToHtml();
        if (Cache.TryGetValue(key, out var tex)) return tex;
        _seed = (uint)key.GetHashCode() | 1;
        var img = kind switch
        {
            "wood" => Planks(baseColour),
            "tile" => Tiles(baseColour, new Color("#b8c2c6"), 10),
            "carpet" => Carpet(baseColour),
            "grass" => Grass(),
            "paving" => Pavers(baseColour, 19),
            "tarmac" => Noise(baseColour, 0.10f, 64),
            _ => Speckle(baseColour)
        };
        tex = ImageTexture.CreateFromImage(img);
        Cache[key] = tex;
        return tex;
    }

    private static Image Blank(int w, int h, Color c)
    {
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        img.Fill(c);
        return img;
    }

    private static void Jitter(Image img, float amount, float blueBias = 1f)
    {
        for (int y = 0; y < img.GetHeight(); y++)
        for (int x = 0; x < img.GetWidth(); x++)
        {
            var c = img.GetPixel(x, y);
            float n = (Rnd() - 0.5f) * amount;
            img.SetPixel(x, y, new Color(Math.Clamp(c.R + n, 0, 1), Math.Clamp(c.G + n, 0, 1), Math.Clamp(c.B + n * blueBias, 0, 1)));
        }
    }

    /// <summary>Speckled safety vinyl: the base colour with small lighter and darker flecks.</summary>
    private static Image Speckle(Color b)
    {
        var img = Blank(64, 64, b);
        Jitter(img, 0.025f);
        Color[] flecks = { Painter.Dk(b, 0.10f), Painter.Lt(b, 0.45f), Painter.Dk(b, 0.18f), Painter.Dk(b, 0.05f) };
        for (int i = 0; i < 260; i++)
        {
            int x = (int)(Rnd() * 64), y = (int)(Rnd() * 64);
            var c = flecks[(int)(Rnd() * flecks.Length)];
            img.SetPixel(x, y, c);
            if (Rnd() < 0.35f) img.SetPixel((x + 1) % 64, y, c);
        }
        return img;
    }

    private static Image Planks(Color b)
    {
        const int w = 128, h = 64, rows = 10;
        int ph = h / rows + 1;
        var img = Blank(w, h, b);
        var seam = new Color(0.31f, 0.22f, 0.12f, 1);
        for (int r = 0; r < rows; r++)
        {
            int y0 = r * h / rows, y1 = (r + 1) * h / rows;
            var rowColour = b.Lerp(Rnd() > 0.5f ? Colors.White : new Color("#6b4a2a"), Rnd() * 0.12f);
            float x = -Rnd() * w * 0.5f;
            while (x < w)
            {
                float len = w * (0.3f + Rnd() * 0.35f);
                var c = rowColour.Lerp(Colors.Black, Rnd() * 0.05f);
                for (int px = Math.Max(0, (int)x); px < Math.Min(w, (int)(x + len)); px++)
                for (int py = y0; py < y1; py++)
                    img.SetPixel(px, py, c);
                int sx = (int)x;
                if (sx >= 0 && sx < w)
                    for (int py = y0; py < y1; py++) img.SetPixel(sx, py, img.GetPixel(sx, py).Lerp(seam, 0.35f));
                x += len;
            }
            for (int px = 0; px < w; px++) img.SetPixel(px, y0, img.GetPixel(px, y0).Lerp(seam, 0.25f));
            for (int k = 0; k < 18; k++)
            {
                int gy = y0 + (int)(Rnd() * (y1 - y0)), gx = (int)(Rnd() * w), gl = (int)(Rnd() * w * 0.2f);
                for (int px = gx; px < Math.Min(w, gx + gl); px++) img.SetPixel(px, gy, img.GetPixel(px, gy).Lerp(seam, 0.08f));
            }
            _ = ph;
        }
        Jitter(img, 0.02f);
        return img;
    }

    private static Image Tiles(Color b, Color grout, int tile)
    {
        int size = tile * 2;
        var img = Blank(size, size, b);
        Jitter(img, 0.025f);
        for (int i = 0; i < size; i++)
        {
            img.SetPixel(i, 0, grout);
            img.SetPixel(i, tile, grout);
            img.SetPixel(0, i, grout);
            img.SetPixel(tile, i, grout);
        }
        return img;
    }

    private static Image Carpet(Color b)
    {
        var img = Blank(32, 32, b);
        Jitter(img, 0.10f, 1.1f);
        var line = new Color(0, 0, 0, 0.12f);
        for (int i = 0; i < 32; i++)
        {
            img.SetPixel(i, 0, img.GetPixel(i, 0).Lerp(Colors.Black, 0.12f));
            img.SetPixel(i, 16, img.GetPixel(i, 16).Lerp(Colors.Black, 0.12f));
            img.SetPixel(0, i, img.GetPixel(0, i).Lerp(Colors.Black, 0.12f));
            img.SetPixel(16, i, img.GetPixel(16, i).Lerp(Colors.Black, 0.12f));
        }
        _ = line;
        return img;
    }

    private static Image Grass()
    {
        var img = Blank(96, 96, new Color("#7fa463"));
        Color[] blades = { new("#6f9655"), new("#8db36f"), new("#77a05b"), new("#98bd78"), new("#668c4d") };
        for (int i = 0; i < 96 * 96 / 3; i++)
        {
            int x = (int)(Rnd() * 96), y = (int)(Rnd() * 96), len = 2 + (int)(Rnd() * 3);
            var c = blades[(int)(Rnd() * blades.Length)];
            for (int k = 0; k < len; k++) img.SetPixel(x, (y + k) % 96, c);
        }
        return img;
    }

    private static Image Pavers(Color b, int slab)
    {
        int size = slab * 2;
        var img = Blank(size, size, b);
        for (int a = 0; a < 2; a++)
        for (int c = 0; c < 2; c++)
        {
            var col = b.Lerp(Rnd() > 0.5f ? Colors.White : Colors.Black, Rnd() * 0.06f);
            for (int x = a * slab; x < (a + 1) * slab; x++)
            for (int y = c * slab; y < (c + 1) * slab; y++)
                img.SetPixel(x, y, col);
        }
        Jitter(img, 0.055f);
        var joint = new Color("#6f6a62");
        for (int i = 0; i < size; i++)
        {
            img.SetPixel(i, 0, img.GetPixel(i, 0).Lerp(joint, 0.45f));
            img.SetPixel(i, slab, img.GetPixel(i, slab).Lerp(joint, 0.45f));
            img.SetPixel(0, i, img.GetPixel(0, i).Lerp(joint, 0.45f));
            img.SetPixel(slab, i, img.GetPixel(slab, i).Lerp(joint, 0.45f));
        }
        return img;
    }

    private static Image Noise(Color b, float amount, int size)
    {
        var img = Blank(size, size, b);
        Jitter(img, amount);
        return img;
    }

    private static Texture2D? _light;

    /// <summary>A soft pool of ceiling light, drawn over floors.</summary>
    public static Texture2D Light
    {
        get
        {
            if (_light != null) return _light;
            var g = new Gradient();
            g.SetColor(0, new Color(1f, 0.99f, 0.94f, 0.22f));
            g.SetColor(1, new Color(1f, 0.99f, 0.94f, 0f));
            _light = new GradientTexture2D
            {
                Gradient = g, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f),
                FillTo = new Vector2(1f, 0.5f), Width = 128, Height = 128
            };
            return _light;
        }
    }
}
