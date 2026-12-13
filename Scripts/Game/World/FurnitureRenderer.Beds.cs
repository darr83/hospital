using System;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>Beds, trolleys, couches and tables that patients lie on. The head end is at the top of each drawing.</summary>
public static partial class FurnitureRenderer
{
    private static void Pillow(Painter p, float x, float y, float w, float h)
    {
        p.G(x, y, w, h, Math.Min(w, h) * 0.38f, Colors.White, H("#e2e7ed"), false, 2);
        p.L(x + w * 0.18f, y + h * 0.5f, x + w * 0.82f, y + h * 0.5f, new Color(0.6f, 0.66f, 0.72f, 0.22f), 0.012f);
        p.L(x + w * 0.1f, y + h * 0.2f, x + w * 0.5f, y + h * 0.16f, new Color(1, 1, 1, 0.9f), 0.015f);
    }

    /// <summary>A cellular blanket with the top sheet turned down over it.</summary>
    private static void Blanket(Painter p, float x, float y, float w, float h, Color c)
    {
        p.G(x, y, w, h, 0.05f, Painter.Lt(c, 0.2f), Painter.Dk(c, 0.1f));
        for (float ly = y + 0.2f; ly < y + h - 0.04f; ly += 0.09f)
            p.L(x + 0.03f, ly, x + w - 0.03f, ly, new Color(Painter.Dk(c, 0.4f), 0.14f), 0.012f);
        p.L(x + w * 0.2f, y + h * 0.35f, x + w * 0.42f, y + h * 0.9f, new Color(1, 1, 1, 0.16f), 0.03f);
        p.L(x + w * 0.7f, y + h * 0.25f, x + w * 0.62f, y + h * 0.8f, new Color(0, 0, 0, 0.07f), 0.03f);
        p.L(x, y + 0.125f, x + w, y + 0.125f, new Color(0, 0, 0, 0.16f), 0.02f);
        p.G(x - 0.005f, y - 0.01f, w + 0.01f, 0.125f, 0.035f, Colors.White, H("#e6ebf0"));
    }

    private static void Mattress(Painter p, float x, float y, float w, float h, float r = 0.07f)
    {
        p.G(x, y, w, h, r, H("#fdfefe"), H("#e4e9ee"));
        p.R(x + 0.025f, y + 0.025f, w - 0.05f, h - 0.05f, r * 0.7f, new Color(1, 1, 1, 0.5f), 0, false);
    }

    /// <summary>A profiling ward bed: head and foot boards, split side rails, mattress, pillow and blanket.</summary>
    public static void Bed(Painter p, float h, Color blanket, Color ends)
    {
        const float bw = 0.94f;
        float l = Math.Min(1.96f, h - 0.04f), t = -l / 2;
        Castors(p, bw + 0.02f, l - 0.02f);
        p.Shadow(-bw / 2, t, bw, l, 0.08f, 9);
        p.R(-bw / 2 + 0.02f, t + 0.04f, bw - 0.04f, l - 0.08f, 0.06f, H("#77828d"));
        Mattress(p, -bw / 2 + 0.06f, t + 0.09f, bw - 0.12f, l - 0.18f);
        Pillow(p, -0.3f, t + 0.15f, 0.6f, 0.31f);
        Blanket(p, -bw / 2 + 0.07f, t + 0.6f, bw - 0.14f, l - 0.75f, blanket);
        // Head and foot boards with hand-holds.
        foreach (float y in new[] { t, t + l - 0.1f })
        {
            p.G(-bw / 2 - 0.01f, y, bw + 0.02f, 0.1f, 0.045f, Painter.Lt(ends, 0.35f), ends, false, 2);
            p.R(-0.3f, y + 0.035f, 0.2f, 0.03f, 0.015f, Painter.Dk(ends, 0.35f), 0, false);
            p.R(0.1f, y + 0.035f, 0.2f, 0.03f, 0.015f, Painter.Dk(ends, 0.35f), 0, false);
        }
        // Split side rails, raised.
        foreach (float sx in new[] { -bw / 2 + 0.005f, bw / 2 - 0.005f })
        {
            Tube(p, sx, t + 0.2f, sx, t + 0.86f, 0.04f, H("#dfe4e9"));
            Tube(p, sx, t + 0.98f, sx, t + l - 0.24f, 0.04f, H("#dfe4e9"));
        }
        // Nurse control panel on the rail and the observation chart clipped to the foot board.
        p.R(bw / 2 - 0.04f, t + 0.42f, 0.05f, 0.18f, 0.01f, H("#2f6db3"), 0, false);
        p.R(-0.11f, t + l - 0.085f, 0.22f, 0.07f, 0.008f, Colors.White);
        p.L(-0.08f, t + l - 0.05f, 0.08f, t + l - 0.05f, H("#e53935"), 0.01f);
    }

    /// <summary>A height-adjustable patient trolley, as used in A&amp;E, theatres and recovery.</summary>
    private static void Trolley(Painter p, float h, Color blanket, Color chassis, Color rails)
    {
        const float bw = 0.76f;
        float l = Math.Min(1.96f, h - 0.04f), t = -l / 2;
        foreach (float sx in new[] { -1f, 1f })
        foreach (float sy in new[] { -1f, 1f })
        {
            p.C(sx * (bw / 2 - 0.02f), sy * (l / 2 - 0.1f), 0.07f, Rubber, false, false);
            p.C(sx * (bw / 2 - 0.02f), sy * (l / 2 - 0.1f), 0.03f, SteelDark, false, false);
        }
        p.Shadow(-bw / 2, t, bw, l, 0.1f, 9);
        p.G(-bw / 2, t, bw, l, 0.11f, Painter.Lt(chassis, 0.25f), chassis);
        foreach (float sx in new[] { -1f, 1f })
        foreach (float sy in new[] { -1f, 1f })
            p.C(sx * (bw / 2 - 0.06f), sy * (l / 2 - 0.06f), 0.045f, rails, false, false);
        p.R(-bw / 2 + 0.04f, t + 0.05f, bw - 0.08f, l - 0.1f, 0.08f, H("#2c3138"));
        Mattress(p, -bw / 2 + 0.06f, t + 0.07f, bw - 0.12f, l - 0.14f, 0.07f);
        // The backrest is raised a little: a soft shade where it hinges.
        p.G(-bw / 2 + 0.06f, t + 0.66f, bw - 0.12f, 0.1f, 0, new Color(0, 0, 0, 0.1f), new Color(0, 0, 0, 0), false, 0, false);
        Pillow(p, -0.24f, t + 0.14f, 0.48f, 0.28f);
        Blanket(p, -bw / 2 + 0.07f, t + 0.78f, bw - 0.14f, l - 0.9f, blanket);
        foreach (float sx in new[] { -bw / 2 + 0.01f, bw / 2 - 0.01f })
        {
            Tube(p, sx, t + 0.36f, sx, t + 1.5f, 0.04f, rails);
            for (int i = 0; i < 4; i++) p.L(sx - 0.025f, t + 0.42f + i * 0.34f, sx + 0.025f, t + 0.42f + i * 0.34f, Painter.Dk(rails, 0.35f), 0.02f);
        }
        Tube(p, -0.24f, t + 0.03f, 0.24f, t + 0.03f, 0.04f, Steel);
        p.Ball(-bw / 2 + 0.08f, t + 0.09f, 0.03f, Steel);
        // Oxygen cylinder carried underneath, glimpsed at the foot end.
        p.G(-0.07f, t + l - 0.09f, 0.14f, 0.07f, 0.03f, H("#3b4148"), H("#1d2126"), true, 0, false);
        p.R(-0.07f, t + l - 0.09f, 0.045f, 0.07f, 0.02f, Colors.White, 0, false);
    }

    /// <summary>An ambulance stretcher: yellow frame, dark mattress, blanket and safety straps.</summary>
    private static void Stretcher(Painter p, float h)
    {
        const float bw = 0.66f;
        float l = Math.Min(1.98f, h - 0.04f), t = -l / 2;
        foreach (float sx in new[] { -1f, 1f })
        foreach (float sy in new[] { -1f, 1f })
            p.C(sx * (bw / 2 - 0.03f), sy * (l / 2 - 0.16f), 0.075f, Rubber, false, false);
        p.Shadow(-bw / 2, t, bw, l, 0.1f, 9);
        p.R(-bw / 2 + 0.03f, t + 0.04f, bw - 0.06f, l - 0.08f, 0.1f, H("#23272d"));
        var yellow = H("#f6c40e");
        Tube(p, -bw / 2 + 0.02f, t + 0.12f, -bw / 2 + 0.02f, t + l - 0.12f, 0.05f, yellow);
        Tube(p, bw / 2 - 0.02f, t + 0.12f, bw / 2 - 0.02f, t + l - 0.12f, 0.05f, yellow);
        Tube(p, -bw / 2 + 0.06f, t + 0.03f, bw / 2 - 0.06f, t + 0.03f, 0.05f, yellow);
        Tube(p, -bw / 2 + 0.06f, t + l - 0.03f, bw / 2 - 0.06f, t + l - 0.03f, 0.05f, yellow);
        p.G(-bw / 2 + 0.07f, t + 0.08f, bw - 0.14f, l - 0.16f, 0.08f, H("#3a4048"), H("#262a30"));
        Pillow(p, -0.2f, t + 0.13f, 0.4f, 0.24f);
        p.G(-bw / 2 + 0.08f, t + 0.7f, bw - 0.16f, l - 0.86f, 0.05f, H("#e2574c"), H("#b93a31"));
        p.G(-bw / 2 + 0.075f, t + 0.68f, bw - 0.15f, 0.1f, 0.03f, Colors.White, H("#e6ebf0"));
        foreach (float sy in new[] { t + 0.56f, t + 1.02f, t + 1.5f })
        {
            p.R(-bw / 2 + 0.03f, sy, bw - 0.06f, 0.05f, 0.01f, H("#15181c"), 0, false);
            p.R(-0.04f, sy - 0.01f, 0.08f, 0.07f, 0.01f, Steel);
        }
    }

    /// <summary>An examination couch: vinyl top in two sections on a steel frame, with a paper roll run down it.</summary>
    private static void Couch(Painter p, float h, Color vinyl, bool paper)
    {
        const float bw = 0.68f;
        float l = Math.Min(1.9f, h - 0.08f), t = -l / 2;
        p.Shadow(-bw / 2, t, bw, l, 0.06f, 8);
        foreach (float sx in new[] { -bw / 2 + 0.02f, bw / 2 - 0.08f })
        foreach (float sy in new[] { t + 0.04f, t + l - 0.1f })
            p.R(sx, sy, 0.06f, 0.06f, 0.01f, SteelDark, 0, false);
        Metal(p, -bw / 2 + 0.03f, t + 0.02f, bw - 0.06f, l - 0.04f, 0.05f);
        p.G(-bw / 2, t, bw, 0.6f, 0.07f, Painter.Lt(vinyl, 0.22f), Painter.Lt(vinyl, 0.04f));
        p.G(-bw / 2, t + 0.62f, bw, l - 0.62f, 0.07f, Painter.Lt(vinyl, 0.14f), Painter.Dk(vinyl, 0.08f));
        p.R(-bw / 2 + 0.03f, t + 0.03f, bw - 0.06f, l - 0.06f, 0.05f, new Color(1, 1, 1, 0.07f), 0, false);
        if (!paper) return;
        p.G(-0.2f, t + 0.1f, 0.4f, l - 0.2f, 0.01f, new Color(1, 1, 1, 0.96f), new Color(0.93f, 0.95f, 0.97f, 0.96f), false, 1);
        for (float y = t + 0.5f; y < t + l - 0.15f; y += 0.38f) p.L(-0.2f, y, 0.2f, y, new Color(0.55f, 0.6f, 0.66f, 0.25f), 0.008f);
        Tube(p, -0.23f, t + 0.07f, 0.23f, t + 0.07f, 0.075f, Colors.White);
        p.G(-0.17f, t + 0.16f, 0.34f, 0.2f, 0.07f, Colors.White, H("#e2e7ed"), false, 1);
    }

    /// <summary>The ultrasound machine that stands at the head of its couch: screen, control panel and probes.</summary>
    private static void UltrasoundMachine(Painter p, float x, float y)
    {
        p.G(x - 0.14f, y - 0.19f, 0.28f, 0.38f, 0.04f, Plastic, PlasticShade, false, 4);
        Display(p, x - 0.12f, y - 0.17f, 0.24f, 0.15f, H("#90caf9"), 1);
        p.G(x - 0.11f, y + 0.0f, 0.22f, 0.1f, 0.015f, H("#4a5059"), H("#353a42"), false, 0, false);
        p.Ball(x + 0.05f, y + 0.05f, 0.025f, H("#5c6bc0"));
        for (int i = 0; i < 3; i++)
        {
            p.G(x - 0.11f + i * 0.08f, y + 0.12f, 0.05f, 0.09f, 0.02f, H("#eef1f4"), H("#b9c2cb"), false, 1);
            p.L(x - 0.085f + i * 0.08f, y + 0.12f, x - 0.02f, y + 0.02f, H("#6b7480"), 0.008f);
        }
    }

    private static void ArmBoard(Painter p, float x, float y)
    {
        Metal(p, x - 0.07f, y - 0.26f, 0.14f, 0.52f, 0.05f, 3);
        p.G(x - 0.055f, y - 0.24f, 0.11f, 0.48f, 0.04f, H("#4a8f80"), H("#35705f"), false, 0, false);
    }

    /// <summary>A physiotherapy plinth: padded top with a breathing hole and a folded towel.</summary>
    private static void Plinth(Painter p, float h)
    {
        Couch(p, h, H("#3f5f8a"), false);
        float l = Math.Min(1.9f, h - 0.08f), t = -l / 2;
        p.E(0, t + 0.22f, 0.075f, 0.1f, H("#1f2d42"), false, false);
        p.G(-0.24f, t + l - 0.5f, 0.48f, 0.34f, 0.03f, H("#ff9a3c"), H("#e9781a"), false, 2);
        p.L(-0.24f, t + l - 0.33f, 0.24f, t + l - 0.33f, new Color(0, 0, 0, 0.14f), 0.012f);
        p.L(-0.2f, t + l - 0.44f, 0.2f, t + l - 0.44f, new Color(1, 1, 1, 0.3f), 0.02f);
    }

    /// <summary>A gynaecology couch with padded leg supports and a drip tray at the foot.</summary>
    private static void ColposcopyChair(Painter p, float h)
    {
        float l = Math.Min(1.9f, h - 0.08f), t = -l / 2;
        p.At(0, -0.25f, 0, () => Couch(p, h - 0.5f, H("#b65c84"), true));
        foreach (float s in new[] { -1f, 1f })
            p.At(s * 0.28f, t + l - 0.42f, s * -22, () =>
            {
                Tube(p, 0, -0.2f, 0, 0.12f, 0.04f, Steel);
                p.G(-0.1f, 0.02f, 0.2f, 0.34f, 0.08f, H("#d07ba1"), H("#a94f78"), false, 3);
            });
        Metal(p, -0.2f, t + l - 0.2f, 0.4f, 0.16f, 0.04f, 2);
    }

    /// <summary>A birthing bed: like a ward bed, with the foot section dropped away and hand grips.</summary>
    private static void DeliveryBed(Painter p, float h)
    {
        const float bw = 0.94f;
        float l = Math.Min(1.96f, h - 0.04f), t = -l / 2;
        var ends = H("#8e4a64");
        Castors(p, bw + 0.02f, l - 0.02f);
        p.Shadow(-bw / 2, t, bw, l, 0.08f, 9);
        p.R(-bw / 2 + 0.02f, t + 0.04f, bw - 0.04f, l - 0.08f, 0.06f, H("#77828d"));
        Mattress(p, -bw / 2 + 0.06f, t + 0.09f, bw - 0.12f, l - 0.72f);
        // Removable foot section, slid part-way out, with the two leg rests.
        p.G(-bw / 2 + 0.1f, t + l - 0.58f, bw - 0.2f, 0.46f, 0.06f, H("#f6c9d8"), H("#e3a3ba"));
        foreach (float s in new[] { -1f, 1f })
            p.G(s * 0.3f - 0.09f, t + l - 0.7f, 0.18f, 0.3f, 0.07f, H("#c2587f"), H("#9a3f63"), false, 2);
        Pillow(p, -0.3f, t + 0.15f, 0.6f, 0.31f);
        Blanket(p, -bw / 2 + 0.07f, t + 0.6f, bw - 0.14f, 0.62f, H("#f8bbd0"));
        p.G(-bw / 2 - 0.01f, t, bw + 0.02f, 0.1f, 0.045f, Painter.Lt(ends, 0.35f), ends, false, 2);
        foreach (float sx in new[] { -bw / 2 + 0.005f, bw / 2 - 0.005f })
        {
            Tube(p, sx, t + 0.2f, sx, t + 0.86f, 0.04f, H("#dfe4e9"));
            p.Ball(sx, t + 1.06f, 0.045f, H("#ad1457"));
        }
    }

    /// <summary>A homely bed for overnight sleep studies, with a sensor box and its leads on the pillow.</summary>
    private static void SleepBed(Painter p, float h)
    {
        const float bw = 0.94f;
        float l = Math.Min(1.96f, h - 0.04f), t = -l / 2;
        p.Shadow(-bw / 2, t, bw, l, 0.05f, 9);
        p.G(-bw / 2, t, bw, l, 0.05f, Oak, OakDark);
        p.G(-bw / 2, t, bw, 0.09f, 0.03f, H("#b08a5a"), H("#8d6a40"));
        Mattress(p, -bw / 2 + 0.04f, t + 0.1f, bw - 0.08f, l - 0.14f, 0.06f);
        Pillow(p, -0.32f, t + 0.14f, 0.64f, 0.32f);
        var duvet = H("#6f7dc4");
        p.G(-bw / 2 + 0.03f, t + 0.58f, bw - 0.06f, l - 0.64f, 0.08f, Painter.Lt(duvet, 0.22f), Painter.Dk(duvet, 0.12f));
        for (int i = 1; i < 4; i++) p.L(-bw / 2 + 0.06f, t + 0.58f + i * 0.31f, bw / 2 - 0.06f, t + 0.58f + i * 0.31f, new Color(0, 0, 0, 0.09f), 0.015f);
        p.L(0, t + 0.6f, 0, t + l - 0.08f, new Color(0, 0, 0, 0.07f), 0.015f);
        p.G(-bw / 2 + 0.02f, t + 0.55f, bw - 0.04f, 0.13f, 0.04f, Colors.White, H("#e3e8f2"));
        p.G(0.2f, t + 0.12f, 0.2f, 0.13f, 0.02f, Plastic, PlasticShade, false, 2);
        p.C(0.25f, t + 0.185f, 0.014f, H("#43a047"), false, false);
        Color[] leads = { H("#e53935"), H("#fdd835"), H("#1e88e5"), H("#43a047") };
        for (int i = 0; i < 4; i++) p.L(0.22f + i * 0.04f, t + 0.25f, -0.1f + i * 0.07f, t + 0.36f, leads[i], 0.01f);
    }

    /// <summary>A theatre table: slim sectioned top on a central column, arm boards out, a drape over the middle.</summary>
    private static void OperatingTable(Painter p, float h)
    {
        float l = Math.Min(1.92f, h - 0.08f), t = -l / 2;
        p.E(0.03f, 0.06f, 0.52f, 0.9f, new Color(0, 0, 0, 0.1f), false, false);
        p.G(-0.26f, -0.38f, 0.52f, 0.76f, 0.1f, H("#6f7b86"), H("#4b545d"), false, 5);
        p.Ball(0, 0, 0.13f, Steel);
        var pad = H("#2f3a42");
        void Section(float y, float len, float width)
        {
            Metal(p, -width / 2 - 0.02f, y, width + 0.04f, len, 0.04f, 4);
            p.G(-width / 2, y + 0.015f, width, len - 0.03f, 0.05f, Painter.Lt(pad, 0.16f), pad, false, 0, false);
        }
        Section(t, 0.26f, 0.3f);
        Section(t + 0.29f, 0.58f, 0.54f);
        Section(t + 0.9f, 0.42f, 0.54f);
        Section(t + 1.35f, l - 1.35f, 0.5f);
        foreach (float s in new[] { -1f, 1f })
            p.At(s * 0.3f, t + 0.5f, s * -62, () =>
            {
                Metal(p, -0.07f, 0, 0.14f, 0.5f, 0.05f, 3);
                p.G(-0.055f, 0.03f, 0.11f, 0.44f, 0.04f, Painter.Lt(pad, 0.16f), pad, false, 0, false);
            });
        p.G(-0.31f, t + 0.52f, 0.62f, 0.9f, 0.05f, H("#3fc1b3"), H("#22998c"), false, 2);
        p.R(-0.11f, t + 0.8f, 0.22f, 0.3f, 0.03f, H("#1d7d73"), 0, false);
        p.L(-0.28f, t + 0.6f, -0.2f, t + 1.36f, new Color(1, 1, 1, 0.16f), 0.03f);
        foreach (float sx in new[] { -0.3f, 0.3f }) p.L(sx, t + 0.34f, sx, t + l - 0.1f, SteelDark, 0.018f);
    }

    /// <summary>The cath lab's long carbon-fibre table, floating on its pedestal at the foot end.</summary>
    private static void CathTable(Painter p, float h)
    {
        float l = Math.Min(1.96f, h - 0.04f), t = -l / 2;
        p.G(-0.3f, t + l - 0.7f, 0.6f, 0.62f, 0.08f, H("#eef1f4"), H("#c9d0d7"), false, 6);
        p.Shadow(-0.3f, t, 0.6f, l - 0.3f, 0.08f, 9);
        p.G(-0.3f, t, 0.6f, l - 0.2f, 0.1f, H("#3a4149"), H("#22272d"));
        p.G(-0.27f, t + 0.03f, 0.54f, l - 0.3f, 0.08f, H("#3d5d8a"), H("#2a4368"), false, 0, false);
        Pillow(p, -0.19f, t + 0.08f, 0.38f, 0.22f);
        p.G(-0.3f, t + 0.5f, 0.6f, 0.78f, 0.03f, H("#a9d4f7"), H("#7fb6e6"), false, 2);
        p.E(0.08f, t + 0.86f, 0.07f, 0.09f, H("#3f7fb8"), false, false);
        // Table-side control module with its joystick.
        p.G(0.26f, t + 1.36f, 0.16f, 0.24f, 0.02f, H("#4a525b"), H("#30363d"), false, 2);
        p.Ball(0.34f, t + 1.44f, 0.03f, H("#cfd6dd"));
        p.R(0.29f, t + 1.5f, 0.1f, 0.06f, 0.01f, H("#4fc3f7"), 0, false);
    }

    /// <summary>An X-ray table with the tube head on its ceiling arm over the chest and the detector tray below.</summary>
    private static void XrayTable(Painter p, float h)
    {
        float l = h - 0.12f, t = -l / 2;
        p.Shadow(-0.42f, t, 0.84f, l, 0.05f, 9);
        p.G(-0.36f, t + 0.14f, 0.72f, l - 0.28f, 0.04f, H("#aeb7c0"), H("#8a949e"));
        p.G(-0.42f, t, 0.84f, l, 0.06f, H("#f7f9fa"), H("#dfe4e9"));
        p.L(0, t + 0.06f, 0, t + l - 0.06f, new Color(0.3f, 0.4f, 0.5f, 0.3f), 0.008f);
        for (float y = t + 0.3f; y < t + l - 0.1f; y += 0.3f) p.L(-0.05f, y, 0.05f, y, new Color(0.3f, 0.4f, 0.5f, 0.3f), 0.008f);
        Pillow(p, -0.2f, t + 0.08f, 0.4f, 0.2f);
        p.R(0.4f, t + 0.52f, 0.05f, 0.34f, 0.015f, Ink);
        // Ceiling rail, telescopic column and tube head with its light-beam collimator.
        Tube(p, 0.05f, t + 0.68f, 0.5f, t + 0.68f, 0.07f, H("#9aa5af"));
        p.Shadow(-0.2f, t + 0.5f, 0.4f, 0.36f, 0.07f, 7);
        p.G(-0.2f, t + 0.5f, 0.4f, 0.36f, 0.08f, H("#eef1f4"), H("#c6ced6"));
        p.G(-0.12f, t + 0.57f, 0.24f, 0.22f, 0.03f, H("#4b545d"), H("#30363d"));
        p.L(-0.08f, t + 0.68f, 0.08f, t + 0.68f, H("#ffd740"), 0.012f);
        p.L(0, t + 0.61f, 0, t + 0.75f, H("#ffd740"), 0.012f);
        p.Ball(-0.24f, t + 0.68f, 0.04f, Steel);
        p.Ball(0.24f, t + 0.68f, 0.04f, Steel);
    }

    private static void BabyCot(Painter p)
    {
        // A clear acrylic bassinet on a wheeled stand, with a little mattress, a baby blanket and a name card.
        Castors(p, 0.62f, 0.86f);
        p.Shadow(-0.3f, -0.42f, 0.6f, 0.84f, 0.1f, 6);
        Metal(p, -0.3f, -0.42f, 0.6f, 0.84f, 0.1f);
        p.G(-0.26f, -0.37f, 0.52f, 0.74f, 0.13f, new Color(0.9f, 0.97f, 1f, 0.95f), new Color(0.76f, 0.9f, 0.98f, 0.95f));
        Mattress(p, -0.2f, -0.31f, 0.4f, 0.62f, 0.1f);
        p.G(-0.2f, -0.02f, 0.4f, 0.33f, 0.09f, H("#fff3c4"), H("#ffe08a"), false, 0, false);
        for (int i = 0; i < 3; i++) p.C(-0.1f + i * 0.1f, 0.14f, 0.022f, Colors.White, false, false);
        p.L(-0.24f, -0.35f, -0.24f, 0.3f, new Color(1, 1, 1, 0.8f), 0.02f);
        p.R(-0.09f, 0.35f, 0.18f, 0.06f, 0.01f, H("#90caf9"));
    }

    private static void Incubator(Painter p)
    {
        // Cabinet base, then the clear hood with round hand ports along both sides and a control panel at the foot.
        Castors(p, 0.86f, 0.9f);
        p.Shadow(-0.43f, -0.45f, 0.86f, 0.9f, 0.08f, 8);
        p.G(-0.43f, -0.45f, 0.86f, 0.9f, 0.08f, H("#a7ded6"), H("#68b8ad"));
        p.G(-0.37f, -0.4f, 0.74f, 0.66f, 0.17f, new Color(0.92f, 0.99f, 0.99f, 0.95f), new Color(0.74f, 0.93f, 0.94f, 0.95f));
        Mattress(p, -0.25f, -0.3f, 0.5f, 0.46f, 0.08f);
        p.G(-0.2f, -0.08f, 0.4f, 0.22f, 0.07f, H("#ffe6ef"), H("#f8bbd0"), false, 0, false);
        foreach (float x in new[] { -0.37f, 0.37f })
        foreach (float y in new[] { -0.2f, 0.04f })
        {
            p.C(x, y, 0.075f, H("#3f9d91"), false, false);
            p.C(x, y, 0.05f, new Color(0.85f, 0.97f, 0.97f, 1f), false, false);
        }
        p.L(-0.3f, -0.37f, -0.1f, -0.39f, new Color(1, 1, 1, 0.9f), 0.025f);
        Display(p, -0.22f, 0.29f, 0.3f, 0.12f, H("#ffab40"), 2);
        p.C(0.17f, 0.35f, 0.022f, H("#66bb6a"), false, false);
        p.C(0.25f, 0.35f, 0.022f, H("#ef5350"), false, false);
    }

    private static void Resuscitaire(Painter p)
    {
        // An open warming platform with the radiant heater over the head end and gas controls on the column.
        Castors(p, 0.82f, 0.86f);
        p.Shadow(-0.41f, -0.43f, 0.82f, 0.86f, 0.06f, 7);
        Metal(p, -0.41f, -0.43f, 0.82f, 0.86f, 0.06f);
        p.G(-0.34f, -0.16f, 0.68f, 0.52f, 0.05f, new Color(0.9f, 0.96f, 1f, 0.9f), new Color(0.78f, 0.88f, 0.95f, 0.9f));
        Mattress(p, -0.28f, -0.1f, 0.56f, 0.4f, 0.05f);
        p.G(-0.4f, -0.43f, 0.8f, 0.2f, 0.05f, H("#ffc66d"), H("#f39a2b"), false, 3);
        for (int i = 0; i < 5; i++) p.L(-0.3f + i * 0.15f, -0.39f, -0.3f + i * 0.15f, -0.27f, H("#ff6f43"), 0.03f);
        Display(p, 0.14f, -0.21f, 0.22f, 0.1f, H("#ffab40"), 2);
        p.Ball(-0.3f, 0.36f, 0.04f, H("#1e88e5"));
        p.Ball(-0.2f, 0.36f, 0.04f, Colors.White);
        p.L(0.1f, 0.36f, 0.3f, 0.3f, new Color(0.75f, 0.9f, 0.85f, 0.9f), 0.02f);
    }
}
