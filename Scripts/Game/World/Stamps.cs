using System;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>
/// One small texture of white shapes (a disc, a ring, a solid block and rounded squares) that anything which
/// moves is drawn from. Shapes cut from the same texture are sent to the graphics card together in one go,
/// which is far quicker than drawing each circle and rounded box as its own outline every frame.
/// </summary>
public static class Stamps
{
    private const int Slot = 80, Cell = 64, Pad = (Slot - Cell) / 2;
    private static readonly int[] Radii = { 1, 2, 3, 4, 6, 8, 12, 16, 24 };
    private static ImageTexture? _atlas;

    public static readonly Rect2 Disc = new(16, 16, 128, 128);
    public static readonly Rect2 Ring = new(176, 16, 128, 128);
    public static readonly Rect2 Solid = new(336, 32, 32, 32);

    public static ImageTexture Atlas => _atlas ??= Build();

    /// <summary>The rounded square whose corner radius is nearest to (and no bigger than) the one wanted, in pixels.</summary>
    public static (Rect2 Source, int Radius) Rounded(int radius, int kind)
    {
        int index = 0;
        for (int i = 0; i < Radii.Length; i++) if (Radii[i] <= radius) index = i;
        return (new Rect2(index * Slot + Pad, 160 + kind * Slot + Pad, Cell, Cell), Radii[index]);
    }

    private static ImageTexture Build()
    {
        const int w = 1024, h = 512;
        var data = new byte[w * h * 4];
        void Set(int x, int y, float a)
        {
            int i = (y * w + x) * 4;
            data[i] = data[i + 1] = data[i + 2] = 255;
            data[i + 3] = (byte)Math.Clamp((int)MathF.Round(a * 255), 0, 255);
        }
        // Colour is white everywhere so soft edges never pick up a dark fringe.
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++) Set(x, y, 0);

        for (int y = 0; y < 160; y++)
        for (int x = 0; x < 160; x++)
        {
            float d = MathF.Sqrt((x + 0.5f - 80) * (x + 0.5f - 80) + (y + 0.5f - 80) * (y + 0.5f - 80));
            Set(x, y, Math.Clamp(64.5f - d, 0, 1));
            Set(160 + x, y, Math.Clamp(64.5f - d, 0, 1) * Math.Clamp(d - 50.5f, 0, 1));
        }
        for (int y = 24; y < 72; y++)
        for (int x = 328; x < 376; x++) Set(x, y, 1);

        for (int i = 0; i < Radii.Length; i++)
        for (int kind = 0; kind < 3; kind++)
        {
            float r = Radii[i];
            int ox = i * Slot + Pad, oy = 160 + kind * Slot + Pad;
            for (int y = 0; y < Cell; y++)
            for (int x = 0; x < Cell; x++)
            {
                // Distance outside a rounded square that fills the cell.
                float px = Math.Abs(x + 0.5f - Cell / 2f) - (Cell / 2f - r), py = Math.Abs(y + 0.5f - Cell / 2f) - (Cell / 2f - r);
                float outside = MathF.Sqrt(Math.Max(px, 0) * Math.Max(px, 0) + Math.Max(py, 0) * Math.Max(py, 0)) + Math.Min(Math.Max(px, py), 0) - r;
                float a = Math.Clamp(0.5f - outside, 0, 1);
                if (kind == 1) a *= 1 - (y + 0.5f) / Cell;
                if (kind == 2) a *= 1 - (x + 0.5f) / Cell;
                Set(ox + x, oy + y, a);
            }
        }
        var image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, data);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
