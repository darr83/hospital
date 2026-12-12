using System;
using System.Collections.Generic;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>
/// The "Realistic Detailed" surfaces, generated once and cached: speckled safety vinyl, wooden planks, ceramic
/// tiles, carpet tiles, mown grass, paving slabs, tarmac and bare concrete. Textures are 64 pixels per metre
/// (so they stay sharp when zoomed in) and tile seamlessly in world space.
/// </summary>
public static class Surfaces
{
    /// <summary>Texture pixels per metre.</summary>
    public const int Density = 64;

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
        uint hash = 2166136261;
        foreach (char ch in key) hash = (hash ^ ch) * 16777619;
        _seed = hash | 1;
        var img = kind switch
        {
            "wood" => Planks(baseColour),
            "tile" => Tiles(baseColour),
            "carpet" => Carpet(baseColour),
            "grass" => Grass(),
            "paving" => Pavers(baseColour),
            "tarmac" => Tarmac(baseColour),
            "concrete" => Concrete(baseColour),
            _ => Vinyl(baseColour)
        };
        img.GenerateMipmaps();
        tex = ImageTexture.CreateFromImage(img);
        Cache[key] = tex;
        return tex;
    }

    // ---------------------------------------------------------------- pixel buffer helpers

    private sealed class Buf
    {
        public readonly int W, H;
        public readonly float[] R, G, B;

        public Buf(int w, int h, Color c)
        {
            W = w; H = h;
            R = new float[w * h]; G = new float[w * h]; B = new float[w * h];
            Array.Fill(R, c.R); Array.Fill(G, c.G); Array.Fill(B, c.B);
        }

        private int I(int x, int y) => ((y % H + H) % H) * W + ((x % W + W) % W);

        public void Set(int x, int y, Color c) { int i = I(x, y); R[i] = c.R; G[i] = c.G; B[i] = c.B; }

        public void Mix(int x, int y, Color c, float t)
        {
            int i = I(x, y);
            R[i] += (c.R - R[i]) * t; G[i] += (c.G - G[i]) * t; B[i] += (c.B - B[i]) * t;
        }

        /// <summary>Lightens (positive) or darkens (negative) a pixel.</summary>
        public void Add(int x, int y, float v) { int i = I(x, y); R[i] += v; G[i] += v; B[i] += v; }

        public Image ToImage()
        {
            var data = new byte[W * H * 4];
            for (int i = 0; i < W * H; i++)
            {
                data[i * 4] = (byte)Math.Clamp(R[i] * 255f, 0, 255);
                data[i * 4 + 1] = (byte)Math.Clamp(G[i] * 255f, 0, 255);
                data[i * 4 + 2] = (byte)Math.Clamp(B[i] * 255f, 0, 255);
                data[i * 4 + 3] = 255;
            }
            return Image.CreateFromData(W, H, false, Image.Format.Rgba8, data);
        }
    }

    /// <summary>Seamless smooth noise in the range -1..1, made of a few octaves of random lattices.</summary>
    private static float[] Cloud(int w, int h, int cell, int octaves)
    {
        var total = new float[w * h];
        float amp = 1, sum = 0;
        for (int o = 0; o < octaves && cell >= 2; o++, cell /= 2, amp *= 0.5f)
        {
            int gw = Math.Max(1, w / cell), gh = Math.Max(1, h / cell);
            var g = new float[gw * gh];
            for (int i = 0; i < g.Length; i++) g[i] = Rnd() * 2 - 1;
            for (int y = 0; y < h; y++)
            {
                float fy = (float)y / h * gh;
                int y0 = (int)fy % gh, y1 = (y0 + 1) % gh;
                float ty = fy - (int)fy; ty = ty * ty * (3 - 2 * ty);
                for (int x = 0; x < w; x++)
                {
                    float fx = (float)x / w * gw;
                    int x0 = (int)fx % gw, x1 = (x0 + 1) % gw;
                    float tx = fx - (int)fx; tx = tx * tx * (3 - 2 * tx);
                    float a = g[y0 * gw + x0] + (g[y0 * gw + x1] - g[y0 * gw + x0]) * tx;
                    float b = g[y1 * gw + x0] + (g[y1 * gw + x1] - g[y1 * gw + x0]) * tx;
                    total[y * w + x] += (a + (b - a) * ty) * amp;
                }
            }
            sum += amp;
        }
        for (int i = 0; i < total.Length; i++) total[i] /= sum;
        return total;
    }

    private static void Grain(Buf b, float amount)
    {
        for (int i = 0; i < b.R.Length; i++)
        {
            float n = (Rnd() - 0.5f) * amount;
            b.R[i] += n; b.G[i] += n; b.B[i] += n;
        }
    }

    private static void Shade(Buf b, float[] cloud, float amount)
    {
        for (int i = 0; i < b.R.Length; i++)
        {
            float n = cloud[i] * amount;
            b.R[i] += n; b.G[i] += n; b.B[i] += n;
        }
    }

    // ---------------------------------------------------------------- surfaces

    /// <summary>Speckled safety vinyl: soft mottling, fine chips in lighter and darker tones, a faint polish.</summary>
    private static Image Vinyl(Color c)
    {
        const int n = 256;
        var b = new Buf(n, n, c);
        Shade(b, Cloud(n, n, 64, 3), 0.018f);
        Grain(b, 0.014f);
        Color[] chips = { Painter.Dk(c, 0.16f), Painter.Lt(c, 0.6f), Painter.Dk(c, 0.26f), Painter.Lt(c, 0.35f), Painter.Dk(c, 0.08f) };
        for (int i = 0; i < 5200; i++)
        {
            int x = (int)(Rnd() * n), y = (int)(Rnd() * n);
            var chip = chips[(int)(Rnd() * chips.Length)];
            float t = 0.35f + Rnd() * 0.45f;
            b.Mix(x, y, chip, t);
            if (Rnd() < 0.3f) b.Mix(x + 1, y, chip, t * 0.8f);
            if (Rnd() < 0.15f) b.Mix(x, y + 1, chip, t * 0.8f);
        }
        return b.ToImage();
    }

    /// <summary>Oak-effect planks, a quarter of a metre wide, with staggered ends, grain and the odd knot.</summary>
    private static Image Planks(Color c)
    {
        const int w = 512, h = 256, rows = 16, ph = h / rows;
        var b = new Buf(w, h, c);
        var seam = new Color(0.25f, 0.17f, 0.09f);
        var streak = Cloud(w, h, 8, 2);
        for (int r = 0; r < rows; r++)
        {
            int y0 = r * ph;
            int x = (int)(Rnd() * w);
            int remaining = w;
            while (remaining > 0)
            {
                int len = Math.Min(remaining, 90 + (int)(Rnd() * 110));
                if (remaining - len < 60) len = remaining;
                var tone = c.Lerp(Rnd() > 0.5f ? new Color("#fff1d6") : new Color("#5d3d1e"), Rnd() * 0.16f);
                float phase = Rnd() * 100;
                for (int i = 0; i < len; i++)
                for (int py = 0; py < ph; py++)
                {
                    int px = x + i;
                    b.Set(px, y0 + py, tone);
                    // Long grain: noise sampled far more finely across the plank than along it.
                    float g = streak[((py * 5 + (int)phase) % h) * w + ((px / 6 + (int)(phase * 3)) % w)];
                    b.Add(px, y0 + py, g * 0.045f);
                }
                if (Rnd() < 0.22f)
                {
                    int kx = x + 12 + (int)(Rnd() * (len - 24)), ky = y0 + 4 + (int)(Rnd() * (ph - 8));
                    for (int dy = -3; dy <= 3; dy++)
                    for (int dx = -5; dx <= 5; dx++)
                    {
                        float d = dx * dx / 25f + dy * dy / 9f;
                        if (d <= 1) b.Mix(kx + dx, ky + dy, seam, (1 - d) * 0.45f);
                    }
                }
                for (int py = 0; py < ph; py++) { b.Mix(x, y0 + py, seam, 0.5f); b.Add(x + 1, y0 + py, 0.02f); }
                x += len;
                remaining -= len;
            }
            for (int px = 0; px < w; px++) { b.Mix(px, y0, seam, 0.42f); b.Add(px, y0 + 1, 0.022f); }
        }
        Grain(b, 0.012f);
        return b.ToImage();
    }

    /// <summary>Ceramic floor tiles a third of a metre square: each a slightly different tone, bevelled, with grout.</summary>
    private static Image Tiles(Color c)
    {
        const int tile = 21, count = 12, n = tile * count;
        var b = new Buf(n, n, c);
        var grout = Painter.Dk(c, 0.3f).Lerp(new Color("#8f9a9e"), 0.5f);
        for (int ty = 0; ty < count; ty++)
        for (int tx = 0; tx < count; tx++)
        {
            float tone = (Rnd() - 0.5f) * 0.035f;
            for (int y = 0; y < tile; y++)
            for (int x = 0; x < tile; x++)
            {
                int px = tx * tile + x, py = ty * tile + y;
                if (x == 0 || y == 0) { b.Set(px, py, grout); continue; }
                // A soft sheen across each tile and a bevel: bright on the top-left edges, dark on the others.
                float v = tone + (1 - (x + y) / (2f * tile)) * 0.03f;
                if (x == 1 || y == 1) v += 0.05f;
                if (x == tile - 1 || y == tile - 1) v -= 0.045f;
                b.Add(px, py, v);
            }
        }
        Grain(b, 0.012f);
        return b.ToImage();
    }

    /// <summary>Loop-pile carpet tiles half a metre square, laid quarter-turned so alternate tiles catch the light.</summary>
    private static Image Carpet(Color c)
    {
        const int tile = 32, n = 256;
        var b = new Buf(n, n, c);
        Shade(b, Cloud(n, n, 32, 2), 0.02f);
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            bool turned = ((x / tile) + (y / tile)) % 2 == 0;
            float pile = turned ? (y % 2 == 0 ? 0.022f : -0.022f) : (x % 2 == 0 ? 0.022f : -0.022f);
            b.Add(x, y, pile + (turned ? 0.012f : -0.012f) + (Rnd() - 0.5f) * 0.07f);
            if (x % tile == 0 || y % tile == 0) b.Add(x, y, -0.07f);
        }
        return b.ToImage();
    }

    /// <summary>A mown lawn: two-metre mowing stripes, patches of lighter and darker growth, blades and a few daisies.</summary>
    private static Image Grass()
    {
        const int n = 512;
        var b = new Buf(n, n, new Color("#76a05a"));
        var patches = Cloud(n, n, 128, 4);
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float stripe = (x / 128) % 2 == 0 ? 0.022f : -0.022f;
            float p = patches[y * n + x];
            int i = y * n + x;
            b.R[i] += stripe + p * 0.05f; b.G[i] += stripe * 1.2f + p * 0.055f; b.B[i] += stripe * 0.6f + p * 0.02f;
        }
        Color[] blades = { new("#638c48"), new("#8cb86c"), new("#6f9a52"), new("#9cc47c"), new("#587f40"), new("#84ad63") };
        for (int i = 0; i < n * n / 5; i++)
        {
            int x = (int)(Rnd() * n), y = (int)(Rnd() * n), len = 2 + (int)(Rnd() * 5);
            var blade = blades[(int)(Rnd() * blades.Length)];
            int lean = Rnd() < 0.3f ? (Rnd() < 0.5f ? -1 : 1) : 0;
            for (int k = 0; k < len; k++) b.Mix(x + (k > len / 2 ? lean : 0), y + k, blade, 0.55f);
        }
        for (int i = 0; i < 46; i++)
        {
            int x = (int)(Rnd() * n), y = (int)(Rnd() * n);
            var petal = Rnd() < 0.75f ? new Color("#f6f7ee") : new Color("#f1d95a");
            b.Mix(x, y, new Color("#f1d95a"), 0.9f);
            b.Mix(x + 1, y, petal, 0.8f); b.Mix(x - 1, y, petal, 0.8f); b.Mix(x, y + 1, petal, 0.8f); b.Mix(x, y - 1, petal, 0.8f);
        }
        return b.ToImage();
    }

    /// <summary>Concrete paving slabs, 60 cm square in a staggered bond, each weathered a little differently.</summary>
    private static Image Pavers(Color c)
    {
        const int slab = 40, count = 8, n = slab * count;
        var b = new Buf(n, n, c);
        var joint = new Color("#6a655d");
        var weather = Cloud(n, n, 80, 3);
        for (int row = 0; row < count; row++)
        {
            int shift = row % 2 == 0 ? 0 : slab / 2;
            for (int col = 0; col < count; col++)
            {
                float tone = (Rnd() - 0.5f) * 0.07f;
                var tint = Rnd() < 0.25f ? new Color("#c9b9a2") : c;
                for (int y = 0; y < slab; y++)
                for (int x = 0; x < slab; x++)
                {
                    int px = col * slab + x + shift, py = row * slab + y;
                    b.Mix(px, py, tint, 0.35f);
                    float v = tone;
                    if (x == 1 || y == 1) v += 0.035f;
                    if (x == slab - 1 || y == slab - 1) v -= 0.035f;
                    b.Add(px, py, v);
                    if (x == 0 || y == 0) b.Mix(px, py, joint, 0.6f);
                }
            }
        }
        Shade(b, weather, 0.03f);
        Grain(b, 0.045f);
        return b.ToImage();
    }

    /// <summary>Road tarmac: dark, with pale aggregate showing through and worn patches.</summary>
    private static Image Tarmac(Color c)
    {
        const int n = 256;
        var b = new Buf(n, n, c);
        Shade(b, Cloud(n, n, 64, 3), 0.035f);
        Grain(b, 0.06f);
        for (int i = 0; i < 2600; i++)
        {
            int x = (int)(Rnd() * n), y = (int)(Rnd() * n);
            b.Add(x, y, Rnd() < 0.6f ? 0.12f : -0.1f);
        }
        return b.ToImage();
    }

    /// <summary>Bare power-floated concrete, for rooms still being built.</summary>
    private static Image Concrete(Color c)
    {
        const int n = 256;
        var b = new Buf(n, n, c);
        Shade(b, Cloud(n, n, 128, 4), 0.05f);
        Grain(b, 0.03f);
        for (int i = 0; i < 700; i++) b.Add((int)(Rnd() * n), (int)(Rnd() * n), -0.08f);
        return b.ToImage();
    }

    // ---------------------------------------------------------------- lighting

    private static Texture2D? _light, _sun, _shade;

    private static Texture2D Radial(Color centre, Color edge, int size = 128)
    {
        var g = new Gradient();
        g.SetColor(0, centre);
        g.SetColor(1, edge);
        return new GradientTexture2D
        {
            Gradient = g, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1f, 0.5f), Width = size, Height = size
        };
    }

    /// <summary>A soft pool of ceiling light, drawn over floors.</summary>
    public static Texture2D Light => _light ??= Radial(new Color(1f, 0.99f, 0.94f, 0.2f), new Color(1f, 0.99f, 0.94f, 0f));

    /// <summary>
    /// A fade from opaque white (left edge) to clear (right edge). Tinted and stretched it makes daylight falling
    /// through a window, or the soft shade where a floor meets a wall.
    /// </summary>
    public static Texture2D Fade
    {
        get
        {
            if (_sun != null) return _sun;
            var g = new Gradient();
            g.SetColor(0, new Color(1, 1, 1, 1));
            g.SetColor(1, new Color(1, 1, 1, 0));
            g.AddPoint(0.35f, new Color(1, 1, 1, 0.45f));
            _sun = new GradientTexture2D { Gradient = g, Fill = GradientTexture2D.FillEnum.Linear, FillFrom = new Vector2(0, 0), FillTo = new Vector2(1, 0), Width = 64, Height = 4 };
            return _sun;
        }
    }

    /// <summary>A soft round shadow, for tree canopies and anything else that stands on the grass.</summary>
    public static Texture2D RoundShade => _shade ??= Radial(new Color(0, 0, 0, 0.42f), new Color(0, 0, 0, 0f));
}
