using System;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>Desks and counters, seating, storage, washrooms, catering, imaging suites and the ambulance bay.</summary>
public static partial class FurnitureRenderer
{
    // ---------------------------------------------------------------- worktops

    /// <summary>A wood-effect worktop with grain and a darker edge strip.</summary>
    private static void WoodTop(Painter p, float x, float y, float w, float h, Color c, float r = 0.03f)
    {
        p.Shadow(x, y, w, h, r, 7);
        p.G(x, y, w, h, r, Painter.Lt(c, 0.12f), Painter.Dk(c, 0.06f));
        for (int i = 1; i < (int)(h / 0.065f); i++)
        {
            float gy = y + i * 0.065f;
            p.L(x + 0.03f + (i * 37 % 20) / 100f, gy, x + w - 0.03f - (i * 53 % 25) / 100f, gy + 0.006f, new Color(0.35f, 0.24f, 0.1f, 0.1f), 0.008f);
        }
        p.L(x + 0.02f, y + 0.015f, x + w - 0.02f, y + 0.015f, new Color(1, 1, 1, 0.3f), 0.012f);
    }

    /// <summary>A white laminate worktop with a coloured edge on its far (top) side.</summary>
    private static void Laminate(Painter p, float x, float y, float w, float h, Color edge, float r = 0.03f)
    {
        p.Shadow(x, y, w, h, r, 7);
        p.G(x, y, w, h, r, H("#fbfcfc"), H("#e3e8ec"));
        p.G(x, y, w, 0.065f, Math.Min(r, 0.03f), Painter.Lt(edge, 0.2f), edge, false, 0, false);
    }

    private static void PenPot(Painter p, float x, float y)
    {
        p.C(x, y, 0.04f, H("#3a4048"), true);
        p.C(x - 0.012f, y - 0.01f, 0.01f, H("#e53935"), false, false);
        p.C(x + 0.014f, y - 0.004f, 0.01f, H("#1e88e5"), false, false);
        p.C(x, y + 0.016f, 0.01f, H("#fdd835"), false, false);
    }

    private static void Desk(Painter p, float w, float h, bool staffAtTop)
    {
        float dw = w - 0.1f, dh = Math.Min(0.8f, h - 0.1f);
        float side = staffAtTop ? -1 : 1;
        OfficeChair(p, -dw / 4, side * (dh / 2 + 0.26f), staffAtTop ? 0 : 180);
        WoodTop(p, -dw / 2, -dh / 2, dw, dh, Oak);
        p.At(-dw / 4, side * 0.02f, staffAtTop ? 180 : 0, () => Computer(p, 0, 0, H("#7fc4ff")));
        p.At(dw / 4, 0, staffAtTop ? 180 : 0, () =>
        {
            Papers(p, -0.1f, 0.05f, -8, true);
            Papers(p, 0.2f, 0.12f, 12);
            Phone(p, 0.22f, -0.2f);
            Mug(p, -0.3f, -0.22f, H("#e8f0f7"));
            PenPot(p, -0.02f, -0.26f);
        });
    }

    private static void ReceptionDesk(Painter p, float w, float h)
    {
        float dh = Math.Min(0.78f, h - 0.1f);
        WoodTop(p, -w / 2 + 0.04f, -dh / 2, w - 0.08f, dh, H("#dcc7a3"), 0.04f);
        // The raised public shelf and the blue fascia facing the visitors.
        p.G(-w / 2 + 0.04f, dh / 2 - 0.24f, w - 0.08f, 0.24f, 0.03f, H("#ffffff"), H("#e6ebf0"), false, 3);
        p.G(-w / 2 + 0.04f, dh / 2 - 0.1f, w - 0.08f, 0.1f, 0.03f, H("#1a7bd6"), NhsBlue, false, 0, false);
        p.Text("RECEPTION", 0, dh / 2 - 0.05f, 0.075f, Colors.White);
        p.At(-w / 4, -0.14f, 180, () => Computer(p, 0, 0, H("#7fc4ff")));
        p.At(w / 4 - 0.12f, -0.16f, 180, () => { Papers(p, 0, 0, 6, true); Phone(p, 0.3f, 0.0f); });
        // Hand gel, a leaflet rack and the sign-in tablet on the shelf.
        p.Ball(-w / 2 + 0.18f, dh / 2 - 0.17f, 0.04f, H("#6fb0f0"), true);
        for (int i = 0; i < 3; i++) p.G(0.1f + i * 0.11f, dh / 2 - 0.22f, 0.09f, 0.1f, 0.005f, new[] { H("#43a047"), H("#fb8c00"), H("#8e24aa") }[i], Colors.White, false, 1);
        p.G(w / 2 - 0.34f, dh / 2 - 0.225f, 0.18f, 0.12f, 0.015f, H("#2a2f36"), H("#15181c"), false, 1);
        p.R(w / 2 - 0.325f, dh / 2 - 0.21f, 0.15f, 0.09f, 0.005f, H("#8fd3ff"), 0, false);
    }

    private static void NursesStation(Painter p, float w, float h)
    {
        float d = h - 0.3f, y = -h / 2 + 0.06f;
        OfficeChair(p, -w / 4, h / 2 - 0.08f, 180, H("#2f4f7a"));
        Laminate(p, -w / 2 + 0.05f, y, w - 0.1f, d, H("#2e86ab"), 0.06f);
        p.G(-w / 2 + 0.05f, y, w - 0.1f, 0.17f, 0.05f, H("#3f9ec4"), H("#236f90"), false, 2);
        p.Text("NURSES", 0, y + 0.085f, 0.07f, Colors.White);
        Computer(p, -w / 4, y + 0.42f, H("#7fc4ff"));
        // Patient notes in their colour-coded folders, the phone and the call-bell panel.
        Color[] folders = { H("#e53935"), H("#1e88e5"), H("#43a047"), H("#fdd835"), H("#8e24aa"), H("#fb8c00"), H("#1e88e5") };
        p.R(0.08f, y + 0.24f, 0.4f, 0.2f, 0.01f, H("#aab2ba"), 2);
        for (int i = 0; i < 7; i++) p.G(0.1f + i * 0.052f, y + 0.25f, 0.044f, 0.18f, 0.005f, Painter.Lt(folders[i], 0.2f), folders[i], true, 0, false);
        Phone(p, w / 2 - 0.26f, y + 0.36f);
        p.G(0.5f, y + 0.5f, 0.3f, 0.12f, 0.015f, H("#eef1f4"), H("#cdd4da"), false, 1);
        for (int i = 0; i < 6; i++) p.C(0.535f + i * 0.045f, y + 0.56f, 0.014f, i == 2 ? H("#e53935") : H("#9aa3ad"), false, false);
        Papers(p, 0.24f, y + 0.56f, 4, true);
        p.Ball(-w / 2 + 0.2f, y + 0.3f, 0.04f, H("#6fb0f0"), true);
    }

    private static void DispensingBench(Painter p, float w, float h)
    {
        float d = h - 0.3f, y = -h / 2 + 0.06f;
        var green = H("#0e8a6b");
        OfficeChair(p, 0, h / 2 - 0.06f, 180);
        Laminate(p, -w / 2 + 0.04f, y, w - 0.08f, d, green);
        // Counting triangle with tablets, amber bottles, boxed medicines, the label printer and the dispensing PC.
        p.Poly(new[] { new Vector2(-w / 2 + 0.14f, y + 0.6f), new Vector2(-w / 2 + 0.44f, y + 0.6f), new Vector2(-w / 2 + 0.29f, y + 0.3f) }, H("#3f85d6"));
        for (int i = 0; i < 7; i++) p.C(-w / 2 + 0.22f + (i % 4) * 0.045f, y + 0.5f + (i / 4) * 0.045f, 0.014f, Colors.White, false, false);
        for (int i = 0; i < 4; i++)
        {
            p.C(-0.42f + i * 0.085f, y + 0.2f, 0.036f, H("#b5651d"), true);
            p.C(-0.42f + i * 0.085f, y + 0.2f, 0.02f, Colors.White, false, false);
        }
        Color[] boxes = { Colors.White, H("#c8e6c9"), H("#bbdefb"), H("#ffe0b2") };
        for (int i = 0; i < 4; i++)
        {
            p.G(-0.4f + i * 0.13f, y + 0.36f, 0.11f, 0.17f, 0.008f, boxes[i], Painter.Dk(boxes[i], 0.08f), false, 1);
            p.R(-0.385f + i * 0.13f, y + 0.39f, 0.08f, 0.03f, 0, Painter.Dk(boxes[(i + 1) % 4], 0.35f), 0, false);
        }
        p.G(0.16f, y + 0.14f, 0.26f, 0.2f, 0.02f, H("#4a5059"), H("#2c3138"), false, 2);
        p.R(0.2f, y + 0.3f, 0.18f, 0.12f, 0.003f, Colors.White, 1);
        Computer(p, w / 2 - 0.38f, y + 0.42f, H("#9be7c4"));
        p.G(0.16f, y + 0.47f, 0.14f, 0.12f, 0.02f, H("#f2f7f4"), H("#cfe0d6"), false, 1);
        p.R(0.2f, y + 0.5f, 0.02f, 0.06f, 0, green, 0, false);
        p.R(0.18f, y + 0.52f, 0.06f, 0.02f, 0, green, 0, false);
    }

    private static void MedicineShelves(Painter p, float w, float h)
    {
        float d = h - 0.36f, y = -h / 2 + 0.05f;
        p.Shadow(-w / 2 + 0.04f, y, w - 0.08f, d, 0.02f, 7);
        Metal(p, -w / 2 + 0.04f, y, w - 0.08f, d, 0.02f);
        Color[] colours = { H("#ef9a9a"), H("#90caf9"), H("#fff59d"), H("#a5d6a7"), Colors.White, H("#ce93d8"), H("#ffcc80"), H("#80deea") };
        int bays = 3;
        float bw = (w - 0.16f) / bays;
        for (int b = 0; b < bays; b++)
        {
            float bx = -w / 2 + 0.08f + b * bw;
            p.R(bx, y + 0.04f, bw - 0.03f, d - 0.08f, 0.01f, H("#aeb6be"), 0, false);
            for (int row = 0; row < 3; row++)
            for (int i = 0; i < 4; i++)
            {
                var c = colours[(i * 3 + row * 5 + b * 2) % colours.Length];
                float x = bx + 0.012f + i * (bw - 0.05f) / 4, by = y + 0.055f + row * (d - 0.1f) / 3;
                float bh = (d - 0.1f) / 3 - 0.02f;
                p.G(x, by, (bw - 0.05f) / 4 - 0.012f, bh, 0.006f, Painter.Lt(c, 0.25f), c, false, 0, false);
                p.R(x + 0.012f, by + bh * 0.55f, (bw - 0.05f) / 4 - 0.036f, bh * 0.25f, 0, new Color(1, 1, 1, 0.8f), 0, false);
            }
        }
        p.L(-w / 2 + 0.05f, y + d - 0.012f, w / 2 - 0.05f, y + d - 0.012f, SteelDark, 0.02f);
    }

    private static void CollectionCounter(Painter p, float w, float h)
    {
        float dh = Math.Min(0.74f, h - 0.1f);
        var green = H("#0e8a6b");
        Laminate(p, -w / 2 + 0.04f, -dh / 2, w - 0.08f, dh, H("#b7c9bf"), 0.04f);
        // Glass security screen with a speech grille and pass-through, then the green public fascia.
        p.G(-w / 2 + 0.08f, 0.02f, w - 0.16f, 0.05f, 0.01f, new Color(0.78f, 0.92f, 0.97f, 0.95f), new Color(0.58f, 0.8f, 0.9f, 0.95f));
        foreach (float x in new[] { -w / 2 + 0.08f, -0.02f, w / 2 - 0.12f }) p.R(x, 0.0f, 0.04f, 0.09f, 0.008f, SteelDark, 0, false);
        p.G(-w / 2 + 0.04f, dh / 2 - 0.11f, w - 0.08f, 0.11f, 0.03f, H("#19a882"), green, false, 0, false);
        p.Text("PHARMACY", 0, dh / 2 - 0.055f, 0.075f, Colors.White);
        // A bagged prescription waiting, the card reader and the staff computer behind the screen.
        p.G(0.2f, 0.1f, 0.2f, 0.15f, 0.01f, Colors.White, H("#e9edf0"), false, 2);
        p.R(0.285f, 0.13f, 0.03f, 0.09f, 0, green, 0, false);
        p.R(0.255f, 0.16f, 0.09f, 0.03f, 0, green, 0, false);
        p.G(-0.38f, 0.1f, 0.1f, 0.15f, 0.015f, H("#3a4048"), H("#23272d"), false, 1);
        p.R(-0.365f, 0.115f, 0.07f, 0.05f, 0.004f, H("#9be7c4"), 0, false);
        p.At(-w / 4, -0.18f, 180, () => Computer(p, 0, 0, H("#9be7c4")));
        for (int i = 0; i < 3; i++) p.G(0.3f + i * 0.14f, -0.3f, 0.12f, 0.16f, 0.01f, Colors.White, H("#e3e8ec"), false, 1);
    }

    private static void CafeCounter(Painter p, float w, float h)
    {
        float dh = Math.Min(0.8f, h - 0.1f), y = -dh / 2;
        WoodTop(p, -w / 2 + 0.04f, y, w - 0.08f, dh, H("#8a5a35"), 0.05f);
        p.G(-w / 2 + 0.07f, y + 0.04f, w - 0.14f, dh - 0.2f, 0.03f, H("#f3ebde"), H("#e1d5c2"), false, 0, false);
        p.G(-w / 2 + 0.04f, dh / 2 - 0.13f, w - 0.08f, 0.13f, 0.04f, H("#d9822b"), H("#b5621a"), false, 0, false);
        p.Text("CAFÉ", 0, dh / 2 - 0.065f, 0.08f, Colors.White);
        // Espresso machine with cups warming on top, and the grinder beside it.
        float x = -w / 2 + 0.16f;
        Metal(p, x, y + 0.07f, 0.62f, 0.36f, 0.04f, 4);
        p.R(x + 0.03f, y + 0.1f, 0.56f, 0.16f, 0.02f, H("#3a3f47"));
        for (int i = 0; i < 5; i++) { p.C(x + 0.09f + i * 0.11f, y + 0.18f, 0.04f, Colors.White, false, true); p.C(x + 0.09f + i * 0.11f, y + 0.18f, 0.022f, H("#e8e2d6"), false, false); }
        for (int i = 0; i < 2; i++) { p.C(x + 0.18f + i * 0.26f, y + 0.37f, 0.045f, Ink); p.L(x + 0.18f + i * 0.26f, y + 0.37f, x + 0.24f + i * 0.26f, y + 0.47f, Ink, 0.025f); }
        p.G(x + 0.68f, y + 0.1f, 0.16f, 0.2f, 0.03f, H("#4a5059"), H("#2a2f36"), false, 3);
        p.C(x + 0.76f, y + 0.2f, 0.06f, new Color(0.45f, 0.28f, 0.14f, 0.95f), false, true);
        // Till, then the chilled cake display.
        p.G(-0.2f, y + 0.1f, 0.32f, 0.26f, 0.03f, H("#3a4048"), H("#23272d"), false, 3);
        Display(p, -0.18f, y + 0.12f, 0.28f, 0.14f, H("#8fd18a"), 2);
        p.R(-0.12f, y + 0.4f, 0.16f, 0.1f, 0.003f, Colors.White, 1);
        float cx = w / 2 - 1.05f;
        Metal(p, cx, y + 0.06f, 0.92f, 0.44f, 0.05f, 4);
        p.G(cx + 0.03f, y + 0.09f, 0.86f, 0.38f, 0.04f, new Color(0.86f, 0.95f, 1f, 0.95f), new Color(0.7f, 0.86f, 0.95f, 0.95f), false, 0, false);
        Color[] cakes = { H("#c98a4b"), H("#f3c1d0"), H("#6b3f22"), H("#f0d58a"), H("#b5651d"), H("#f6efe2") };
        for (int i = 0; i < 10; i++)
        {
            float kx = cx + 0.12f + (i % 5) * 0.165f, ky = y + 0.19f + (i / 5) * 0.17f;
            p.C(kx, ky, 0.062f, Colors.White, false, true);
            p.C(kx, ky, 0.045f, cakes[(i * 5 + 1) % cakes.Length], false, false);
            p.C(kx - 0.012f, ky - 0.012f, 0.014f, new Color(1, 1, 1, 0.45f), false, false);
        }
        p.L(cx + 0.06f, y + 0.12f, cx + 0.5f, y + 0.1f, new Color(1, 1, 1, 0.8f), 0.02f);
        // Cup stacks and the tip jar.
        for (int i = 0; i < 3; i++) { p.C(0.26f + i * 0.085f, y + 0.4f, 0.036f, Colors.White, true); p.C(0.26f + i * 0.085f, y + 0.4f, 0.022f, H("#d9dee3"), false, false); }
        p.Ball(0.3f, y + 0.18f, 0.045f, new Color(0.8f, 0.92f, 0.98f, 1f), true);
    }

    private static void Kitchenette(Painter p, float w, float h)
    {
        float d = Math.Min(0.66f, h - 0.1f), y = -h / 2 + 0.04f;
        p.R(-w / 2 + 0.02f, y - 0.02f, w - 0.04f, 0.06f, 0.01f, H("#e3ebf0"));
        Laminate(p, -w / 2 + 0.03f, y, w - 0.06f, d, H("#9aa5af"));
        // Stainless sink with its drainer, the tap, then kettle, microwave, toaster and the mugs.
        float sx = -w / 2 + 0.1f;
        Metal(p, sx, y + 0.1f, 0.74f, 0.46f, 0.04f, 1);
        p.G(sx + 0.04f, y + 0.14f, 0.36f, 0.38f, 0.07f, H("#8f9aa4"), H("#cfd6dc"));
        p.C(sx + 0.22f, y + 0.35f, 0.025f, H("#59616b"), false, false);
        for (int i = 0; i < 5; i++) p.L(sx + 0.45f + i * 0.055f, y + 0.16f, sx + 0.45f + i * 0.055f, y + 0.5f, new Color(0.45f, 0.5f, 0.56f, 0.45f), 0.012f);
        Tube(p, sx + 0.22f, y + 0.08f, sx + 0.22f, y + 0.26f, 0.035f, SteelLight);
        p.Ball(sx + 0.22f, y + 0.08f, 0.03f, Steel);
        p.Ball(-0.02f, y + 0.3f, 0.095f, H("#d9dee3"), true);
        p.L(-0.02f, y + 0.3f, 0.09f, y + 0.36f, Ink, 0.03f);
        p.C(-0.02f, y + 0.3f, 0.025f, Ink, false, false);
        p.G(0.16f, y + 0.12f, 0.44f, 0.34f, 0.03f, H("#4a5059"), H("#2c3138"), false, 3);
        p.G(0.19f, y + 0.36f, 0.28f, 0.08f, 0.01f, H("#16242f"), H("#0c151c"), false, 0, false);
        p.R(0.5f, y + 0.36f, 0.07f, 0.08f, 0.01f, H("#8fd18a"), 0, false);
        Metal(p, 0.66f, y + 0.14f, 0.22f, 0.2f, 0.04f, 2);
        p.R(0.69f, y + 0.18f, 0.16f, 0.03f, 0.01f, Ink, 0, false);
        p.R(0.69f, y + 0.26f, 0.16f, 0.03f, 0.01f, Ink, 0, false);
        Mug(p, 0.7f, y + 0.48f, H("#e53935"));
        Mug(p, 0.82f, y + 0.5f, H("#fdd835"));
        Mug(p, 0.6f, y + 0.55f, Colors.White);
    }

    // ---------------------------------------------------------------- seating and small furniture

    private static void Sofa(Painter p, float w, float h)
    {
        var c = H("#6d5a9e");
        float x = -w / 2 + 0.04f, y = -h / 2 + 0.06f, sw = w - 0.08f, sh = h - 0.12f;
        p.Shadow(x, y, sw, sh, 0.1f, 8);
        p.G(x, y, sw, sh, 0.1f, Painter.Lt(c, 0.08f), Painter.Dk(c, 0.2f));
        int seats = Math.Max(1, (int)Math.Round(w));
        float cw = (sw - 0.3f) / seats;
        for (int i = 0; i < seats; i++)
        {
            p.G(x + 0.15f + i * cw + 0.012f, y + 0.24f, cw - 0.024f, sh - 0.28f, 0.07f, Painter.Lt(c, 0.3f), Painter.Lt(c, 0.08f));
            p.G(x + 0.15f + i * cw + 0.02f, y + 0.05f, cw - 0.04f, 0.22f, 0.07f, Painter.Lt(c, 0.2f), Painter.Dk(c, 0.04f));
        }
        foreach (float ax in new[] { x, x + sw - 0.15f })
            p.G(ax, y + 0.04f, 0.15f, sh - 0.06f, 0.07f, Painter.Lt(c, 0.16f), Painter.Dk(c, 0.12f));
        p.At(x + 0.32f, y + 0.36f, -18, () => p.G(-0.13f, -0.13f, 0.26f, 0.26f, 0.06f, H("#f6c85f"), H("#e0a52e"), false, 2));
        p.At(x + sw - 0.34f, y + 0.38f, 14, () => p.G(-0.13f, -0.13f, 0.26f, 0.26f, 0.06f, H("#8fd3c8"), H("#58b0a3"), false, 2));
    }

    private static void CafeTable(Painter p)
    {
        var seat = H("#c0562b");
        PatientChair(p, -0.33f, 0, 270, seat, false);
        PatientChair(p, 0.33f, 0, 90, seat, false);
        p.C(0, 0, 0.3f, H("#c9a877"), true);
        p.C(0, 0, 0.27f, H("#ead6b4"), false, false);
        p.C(-0.06f, -0.08f, 0.16f, new Color(1, 1, 1, 0.18f), false, false);
        foreach (var (x, y) in new[] { (-0.11f, 0.03f), (0.12f, -0.02f) })
        {
            p.C(x, y, 0.065f, Colors.White, true);
            p.C(x, y, 0.04f, Colors.White, false, true);
            p.C(x, y, 0.028f, H("#6b3f22"), false, false);
        }
        p.Ball(0, -0.14f, 0.03f, H("#e53935"));
        p.R(-0.035f, 0.12f, 0.07f, 0.05f, 0.005f, Colors.White, 1);
    }

    private static void CoffeeTable(Painter p)
    {
        WoodTop(p, -0.38f, -0.28f, 0.76f, 0.56f, H("#a98467"), 0.06f);
        p.At(-0.15f, -0.02f, 14, () => { p.G(-0.11f, -0.15f, 0.22f, 0.3f, 0.005f, H("#e85d75"), H("#c93c58"), false, 2); p.R(-0.08f, -0.12f, 0.16f, 0.05f, 0, new Color(1, 1, 1, 0.85f), 0, false); });
        p.At(-0.06f, 0.05f, -9, () => { p.G(-0.11f, -0.15f, 0.22f, 0.3f, 0.005f, H("#4a90d9"), H("#2f6fb5"), false, 2); p.R(-0.08f, -0.12f, 0.16f, 0.05f, 0, new Color(1, 1, 1, 0.85f), 0, false); p.R(-0.08f, -0.02f, 0.16f, 0.12f, 0, new Color(1, 1, 1, 0.25f), 0, false); });
        Mug(p, 0.2f, 0.12f, Colors.White);
        p.C(0.2f, -0.12f, 0.07f, H("#7d6b5a"), true);
        for (int i = 0; i < 6; i++) { int k = i; p.At(0.2f, -0.12f, i * 60 + 15, () => p.E(0.05f, 0, 0.06f, 0.022f, k % 2 == 0 ? H("#4f9447") : H("#3f7d3a"), false, false)); }
    }

    private static void FilingCabinet(Painter p)
    {
        // Seen from above with its top drawer pulled open, showing the hanging files.
        p.Shadow(-0.26f, -0.42f, 0.52f, 0.62f, 0.02f, 7);
        p.G(-0.26f, -0.42f, 0.52f, 0.62f, 0.02f, H("#a9b3be"), H("#7f8a96"));
        p.R(-0.22f, -0.38f, 0.44f, 0.2f, 0.01f, new Color(1, 1, 1, 0.1f), 0, false);
        p.G(-0.24f, 0.14f, 0.48f, 0.3f, 0.015f, H("#8f9aa6"), H("#6f7a86"), false, 4);
        p.R(-0.21f, 0.16f, 0.42f, 0.22f, 0.005f, H("#3d4651"), 0, false);
        Color[] tabs = { H("#f6d365"), H("#8fd3c8"), H("#f6a5a5"), H("#a5c8f6"), H("#f6d365"), H("#c5a5f6") };
        for (int i = 0; i < 6; i++)
        {
            p.R(-0.2f, 0.17f + i * 0.034f, 0.4f, 0.024f, 0.003f, H("#d8c9a0"), 0, false);
            p.R(-0.18f + (i * 13 % 26) / 100f, 0.165f + i * 0.034f, 0.09f, 0.014f, 0, tabs[i], 0, false);
        }
        Tube(p, -0.1f, 0.42f, 0.1f, 0.42f, 0.025f, Steel);
        // A box file and a small plant kept on top.
        p.G(-0.2f, -0.36f, 0.14f, 0.3f, 0.01f, H("#2f6db3"), H("#1f4f8a"), true, 2);
        p.R(-0.165f, -0.3f, 0.07f, 0.09f, 0.004f, Colors.White, 0, false);
        p.C(0.11f, -0.24f, 0.07f, H("#b5651d"), true);
        for (int i = 0; i < 6; i++) { int k = i; p.At(0.11f, -0.24f, i * 60, () => p.E(0.05f, 0, 0.06f, 0.024f, k % 2 == 0 ? H("#5fa555") : H("#3f7d3a"), false, false)); }
    }

    private static void Lockers(Painter p)
    {
        // A bank of three staff lockers against the wall, one door ajar, with a changing bench in front.
        p.Shadow(-0.45f, -0.44f, 0.9f, 0.46f, 0.02f, 7);
        for (int i = 0; i < 3; i++)
        {
            float x = -0.45f + i * 0.3f;
            p.G(x, -0.44f, 0.295f, 0.46f, 0.015f, H("#f2ecdf"), H("#d6cdb9"));
            for (int v = 0; v < 3; v++) p.L(x + 0.08f, -0.39f + v * 0.03f, x + 0.215f, -0.39f + v * 0.03f, new Color(0.4f, 0.36f, 0.3f, 0.5f), 0.01f);
            p.R(x + 0.02f, -0.02f, 0.255f, 0.04f, 0.008f, i == 1 ? H("#2f6db3") : H("#c9bfa9"), 0, false);
            p.C(x + 0.24f, 0.0f, 0.02f, i == 0 ? H("#f2c21a") : Steel, false, true);
        }
        p.At(-0.15f, 0.02f, 62, () => p.G(0, -0.015f, 0.28f, 0.03f, 0.005f, H("#3f85d6"), H("#2a66b0"), false, 2));
        p.G(-0.4f, 0.22f, 0.8f, 0.22f, 0.02f, Painter.Lt(Oak, 0.1f), OakDark, false, 5);
        for (int i = 1; i < 4; i++) p.L(-0.38f, 0.22f + i * 0.055f, 0.38f, 0.22f + i * 0.055f, new Color(0.35f, 0.24f, 0.1f, 0.3f), 0.008f);
        p.G(0.12f, 0.24f, 0.2f, 0.16f, 0.03f, H("#7fb2e5"), H("#4f8bcf"), false, 1);
    }

    private static void BedsideLocker(Painter p)
    {
        Castors(p, 0.6f, 0.6f);
        WoodTop(p, -0.31f, -0.31f, 0.62f, 0.62f, H("#dcc7a3"), 0.05f);
        p.R(-0.31f, 0.22f, 0.62f, 0.09f, 0.03f, OakDark, 0, false);
        Tube(p, -0.1f, 0.27f, 0.1f, 0.27f, 0.022f, Steel);
        // Water jug and beaker, tissues, a get-well card and some grapes.
        p.Ball(0.14f, -0.14f, 0.085f, new Color(0.62f, 0.83f, 0.97f, 1f), true);
        p.L(0.2f, -0.2f, 0.25f, -0.25f, new Color(0.62f, 0.83f, 0.97f, 1f), 0.03f);
        p.C(0.19f, 0.04f, 0.04f, new Color(0.9f, 0.96f, 1f, 1f), true);
        p.G(-0.26f, -0.26f, 0.22f, 0.14f, 0.02f, H("#8fd3c8"), H("#58b0a3"), false, 1);
        p.E(-0.15f, -0.19f, 0.05f, 0.02f, Colors.White, false, false);
        p.At(-0.14f, 0.05f, -12, () => { p.R(-0.08f, -0.06f, 0.16f, 0.12f, 0.005f, H("#fff3c4"), 2); p.C(0, 0, 0.025f, H("#e53935"), false, false); });
        for (int i = 0; i < 5; i++) p.C(0.02f + (i % 3) * 0.035f, 0.13f + (i / 3) * 0.03f, 0.02f, H("#7b4fa3"), false, false);
    }

    private static void Plant(Painter p)
    {
        p.C(0, 0, 0.26f, H("#b5651d"), true);
        p.C(0, 0, 0.225f, H("#d08a4e"), false, false);
        p.C(0, 0, 0.19f, H("#4a3628"), false, false);
        Color[] greens = { H("#2f6b34"), H("#3f8a3c"), H("#57a84c"), H("#6fbf5c") };
        for (int ring = 0; ring < 3; ring++)
        {
            int n = 8 - ring * 2;
            float len = 0.34f - ring * 0.09f;
            for (int i = 0; i < n; i++)
            {
                int k = i, r = ring;
                p.At(0, 0, i * 360f / n + ring * 23, () =>
                {
                    p.E(len * 0.6f, 0, len * 0.55f, len * 0.2f, greens[Math.Min(3, r + k % 2)], r == 0, false);
                    p.L(len * 0.15f, 0, len * 1.05f, 0, new Color(1, 1, 1, 0.16f), 0.008f);
                });
            }
        }
        p.C(0, 0, 0.035f, H("#8fd06f"), false, false);
    }

    private static void ToyBox(Painter p)
    {
        // An open wooden toy chest with blocks, a ball, a teddy and a toy train spilling out.
        p.Shadow(-0.42f, -0.34f, 0.84f, 0.62f, 0.05f, 6);
        p.G(-0.42f, -0.34f, 0.84f, 0.62f, 0.05f, H("#ffc233"), H("#f09d13"));
        p.R(-0.36f, -0.28f, 0.72f, 0.5f, 0.03f, H("#8a5a1a"), 0, false);
        p.G(-0.3f, -0.22f, 0.15f, 0.15f, 0.02f, H("#ef5350"), H("#c62828"), false, 1);
        p.Text("A", -0.225f, -0.145f, 0.09f, Colors.White);
        p.G(-0.1f, -0.16f, 0.15f, 0.15f, 0.02f, H("#42a5f5"), H("#1565c0"), false, 1);
        p.Text("B", -0.025f, -0.085f, 0.09f, Colors.White);
        p.Ball(0.22f, -0.1f, 0.095f, H("#43a047"), true);
        p.Arc(0.22f, -0.1f, 0.06f, 200, 340, H("#fdd835"), 0.02f);
        p.C(-0.2f, 0.1f, 0.075f, H("#a47148"), true);
        p.C(-0.26f, 0.045f, 0.03f, H("#a47148"), false, true);
        p.C(-0.14f, 0.045f, 0.03f, H("#a47148"), false, true);
        p.C(-0.2f, 0.115f, 0.035f, H("#d9b48f"), false, false);
        p.C(-0.2f, 0.105f, 0.01f, Ink, false, false);
        p.G(0.0f, 0.06f, 0.14f, 0.1f, 0.02f, H("#ab47bc"), H("#7b1fa2"), false, 1);
        p.G(0.15f, 0.07f, 0.12f, 0.08f, 0.02f, H("#ff7043"), H("#e64a19"), false, 1);
        p.C(0.04f, 0.17f, 0.022f, Ink, false, false);
        p.C(0.11f, 0.17f, 0.022f, Ink, false, false);
        p.C(0.21f, 0.17f, 0.022f, Ink, false, false);
        p.Ball(0.36f, 0.34f, 0.05f, H("#ef5350"), true);
    }

    private static void VendingMachine(Painter p)
    {
        // The cabinet top, then its lit glass front leaning towards the customer with the rows of snacks and drinks.
        p.Shadow(-0.44f, -0.44f, 0.88f, 0.8f, 0.04f, 9);
        p.G(-0.44f, -0.44f, 0.88f, 0.8f, 0.04f, H("#d7392f"), H("#9c1f18"));
        for (int i = 0; i < 7; i++) p.L(-0.34f + i * 0.06f, -0.4f, -0.34f + i * 0.06f, -0.33f, new Color(0, 0, 0, 0.3f), 0.02f);
        p.G(-0.4f, -0.28f, 0.58f, 0.6f, 0.03f, new Color(0.93f, 0.98f, 1f, 1f), new Color(0.72f, 0.88f, 0.97f, 1f));
        Color[] snack = { H("#ffb300"), H("#43a047"), H("#1e88e5"), H("#e53935"), H("#8e24aa"), H("#fb8c00") };
        for (int r = 0; r < 4; r++)
        {
            p.L(-0.39f, -0.28f + (r + 1) * 0.143f, 0.17f, -0.28f + (r + 1) * 0.143f, new Color(0.3f, 0.36f, 0.42f, 0.55f), 0.012f);
            for (int c = 0; c < 4; c++)
            {
                var col = snack[(r * 2 + c * 3) % snack.Length];
                if (r < 2) p.G(-0.37f + c * 0.138f, -0.262f + r * 0.143f, 0.1f, 0.105f, 0.015f, Painter.Lt(col, 0.3f), col, false, 0, false);
                else { p.C(-0.32f + c * 0.138f, -0.21f + r * 0.143f, 0.045f, col, false, false); p.C(-0.32f + c * 0.138f, -0.21f + r * 0.143f, 0.018f, new Color(1, 1, 1, 0.55f), false, false); }
            }
        }
        p.L(-0.37f, -0.25f, -0.12f, -0.27f, new Color(1, 1, 1, 0.75f), 0.02f);
        // Payment panel and the collection flap.
        p.G(0.21f, -0.26f, 0.19f, 0.34f, 0.02f, H("#30363d"), H("#1b1f24"), false, 0, false);
        p.R(0.235f, -0.23f, 0.14f, 0.07f, 0.005f, H("#80deea"), 0, false);
        for (int i = 0; i < 9; i++) p.R(0.24f + (i % 3) * 0.045f, -0.13f + (i / 3) * 0.04f, 0.035f, 0.03f, 0.004f, H("#9aa3ad"), 0, false);
        p.R(0.25f, 0.02f, 0.11f, 0.02f, 0.004f, H("#e9edf0"), 0, false);
        p.G(0.21f, 0.12f, 0.19f, 0.2f, 0.02f, H("#b3271f"), H("#7d1712"), false, 0, false);
        p.G(-0.38f, 0.335f, 0.56f, 0.08f, 0.02f, H("#3b0f0c"), H("#1f0705"), false, 0, false);
    }

    private static void WaterCooler(Painter p)
    {
        p.Shadow(-0.22f, -0.24f, 0.44f, 0.5f, 0.06f, 6);
        p.G(-0.22f, -0.24f, 0.44f, 0.5f, 0.06f, H("#f8f9fa"), H("#d6dce2"));
        p.C(0, -0.06f, 0.175f, H("#b9c8d6"), false, true);
        p.C(0, -0.06f, 0.16f, new Color(0.5f, 0.76f, 0.98f, 0.95f), false, false);
        p.Arc(0, -0.06f, 0.11f, 0, 360, new Color(1, 1, 1, 0.3f), 0.012f);
        p.C(0, -0.06f, 0.05f, new Color(0.36f, 0.64f, 0.92f, 1f), false, false);
        p.C(-0.06f, -0.12f, 0.05f, new Color(1, 1, 1, 0.55f), false, false);
        p.R(-0.15f, 0.15f, 0.3f, 0.1f, 0.02f, H("#aab2ba"), 0, false);
        p.R(-0.11f, 0.13f, 0.07f, 0.05f, 0.012f, H("#1e88e5"));
        p.R(0.04f, 0.13f, 0.07f, 0.05f, 0.012f, H("#e53935"));
        // Cup dispenser tube on the side.
        p.C(0.3f, 0.02f, 0.055f, Colors.White, true);
        p.C(0.3f, 0.02f, 0.035f, H("#dfe4e8"), false, false);
    }

    // ---------------------------------------------------------------- washrooms

    /// <summary>A WC in its cubicle: cistern against the wall at the top, the bowl facing the user below.</summary>
    private static void Toilet(Painter p)
    {
        p.R(-0.48f, -0.47f, 0.035f, 0.94f, 0.008f, H("#9aa7b3"));
        p.R(0.445f, -0.47f, 0.035f, 0.94f, 0.008f, H("#9aa7b3"));
        p.G(-0.25f, -0.44f, 0.5f, 0.2f, 0.04f, Colors.White, H("#e2e7ec"), false, 4);
        p.Ball(0.08f, -0.35f, 0.03f, Steel);
        p.Shadow(-0.2f, -0.24f, 0.4f, 0.54f, 0.19f, 4);
        p.E(0, 0.04f, 0.2f, 0.27f, Colors.White);
        p.E(0, 0.05f, 0.14f, 0.2f, H("#dfe9ef"), false, true);
        p.E(0, 0.08f, 0.09f, 0.13f, new Color(0.62f, 0.83f, 0.95f, 1f), false, false);
        p.E(-0.03f, 0.04f, 0.03f, 0.05f, new Color(1, 1, 1, 0.6f), false, false);
        p.R(-0.15f, -0.25f, 0.3f, 0.05f, 0.02f, H("#eef2f5"));
        // Drop-down grab rail, the roll holder and a sanitary bin.
        Tube(p, -0.37f, -0.42f, -0.37f, 0.12f, 0.035f, H("#3f85d6"));
        p.C(0.38f, -0.02f, 0.05f, Colors.White, true);
        p.C(0.38f, -0.02f, 0.02f, H("#b8a888"), false, false);
        p.G(0.3f, -0.42f, 0.13f, 0.2f, 0.02f, H("#c9d0d7"), H("#a2abb5"), false, 1);
    }

    /// <summary>A level-access shower: tray falling to the drain, head and mixer on the wall at the top, curtain at the front.</summary>
    private static void Shower(Painter p)
    {
        p.G(-0.46f, -0.46f, 0.92f, 0.9f, 0.04f, H("#f3f8fb"), H("#d9e6ee"), false, 2);
        p.R(-0.4f, -0.4f, 0.8f, 0.78f, 0.03f, new Color(1, 1, 1, 0.45f), 0, false);
        foreach (var (x, y) in new[] { (-0.4f, -0.4f), (0.4f, -0.4f), (-0.4f, 0.38f), (0.4f, 0.38f) }) p.L(x, y, 0, 0.02f, new Color(0.5f, 0.62f, 0.7f, 0.22f), 0.008f);
        p.C(0, 0.02f, 0.05f, Steel, false, true);
        for (int i = 0; i < 4; i++) p.L(-0.03f, -0.005f + i * 0.017f, 0.03f, -0.005f + i * 0.017f, SteelDark, 0.006f);
        // Riser rail, mixer valve and the shower head with its spray plate.
        Tube(p, 0, -0.45f, 0, -0.26f, 0.03f, Steel);
        p.C(0, -0.24f, 0.085f, Steel, true);
        for (int i = 0; i < 8; i++) p.C(Mathf.Cos(i * 0.785f) * 0.05f, -0.24f + Mathf.Sin(i * 0.785f) * 0.05f, 0.008f, SteelDark, false, false);
        p.Ball(-0.2f, -0.41f, 0.035f, SteelLight);
        p.R(-0.215f, -0.39f, 0.03f, 0.06f, 0.008f, H("#e53935"), 0, false);
        // Fold-down seat, grab rail and the curtain drawn part-way across.
        p.G(0.2f, -0.2f, 0.24f, 0.3f, 0.03f, Colors.White, H("#e1e7ec"), false, 2);
        for (int i = 1; i < 4; i++) p.L(0.22f, -0.2f + i * 0.075f, 0.42f, -0.2f + i * 0.075f, new Color(0.5f, 0.56f, 0.62f, 0.4f), 0.012f);
        Tube(p, -0.43f, -0.3f, -0.43f, 0.2f, 0.03f, H("#3f85d6"));
        for (int i = 0; i < 7; i++) p.E(-0.4f + i * 0.085f, 0.415f, 0.045f, 0.03f, i % 2 == 0 ? H("#7fb9e0") : H("#5a9fd0"), false, false);
        p.L(-0.45f, 0.445f, 0.45f, 0.445f, SteelDark, 0.012f);
    }

    // ---------------------------------------------------------------- imaging

    /// <summary>A CT or MRI scanner: the gantry at the top with the patient couch running into its bore.</summary>
    private static void Scanner(Painter p, float w, float h, float bore, Color body, Color trim, bool mri)
    {
        float depth = mri ? Math.Min(1.75f, h * 0.6f) : Math.Min(0.95f, h * 0.34f);
        float top = -h / 2 + 0.1f, gw = Math.Min(w - 0.14f, mri ? 2.3f : 1.86f);
        float front = top + depth;
        if (mri)
        {
            // The yellow line on the floor marking the limit of the strong magnetic field.
            for (float a = 0; a < 360; a += 12) p.Arc(0, top + depth * 0.5f, Math.Min(w, h) / 2 - 0.06f, a, a + 6, new Color(0.95f, 0.78f, 0.1f, 0.75f), 0.03f);
        }
        // Couch on its pedestal, the sliding top pushed part-way into the bore.
        p.G(-0.3f, front + 0.25f, 0.6f, h / 2 - front - 0.35f, 0.08f, Painter.Lt(body, 0.2f), Painter.Dk(body, 0.14f), false, 6);
        p.Shadow(-0.26f, front - 0.3f, 0.52f, h / 2 - front + 0.14f, 0.08f, 6);
        p.G(-0.26f, front - 0.3f, 0.52f, h / 2 - front + 0.14f, 0.1f, H("#59636d"), H("#3b434b"));
        p.G(-0.23f, front - 0.28f, 0.46f, h / 2 - front + 0.1f, 0.08f, H("#fafbfc"), H("#e1e6ea"), false, 0, false);
        p.G(-0.18f, front + 0.12f, 0.36f, 0.2f, 0.07f, mri ? H("#cfd8e3") : Colors.White, H("#dfe4ea"), false, 1);
        // Gantry housing.
        p.Shadow(-gw / 2, top, gw, depth, mri ? 0.3f : 0.2f, 12);
        p.G(-gw / 2, top, gw, depth, mri ? 0.3f : 0.2f, Painter.Lt(body, 0.6f), Painter.Dk(body, 0.1f));
        p.G(-gw / 2 + 0.06f, top + 0.06f, gw - 0.12f, depth - 0.2f, mri ? 0.25f : 0.14f, new Color(1, 1, 1, 0.5f), new Color(1, 1, 1, 0f), false, 0, false);
        p.G(-gw / 2 + 0.04f, front - 0.14f, gw - 0.08f, 0.1f, 0.04f, Painter.Lt(trim, 0.2f), trim, false, 0, false);
        if (mri) for (int i = 1; i < 4; i++) p.L(-gw / 2 + 0.1f, top + i * depth / 4.4f, gw / 2 - 0.1f, top + i * depth / 4.4f, new Color(0.4f, 0.48f, 0.56f, 0.2f), 0.012f);
        // The mouth of the bore, with the positioning laser across it.
        p.G(-bore / 2, front - 0.16f, bore, 0.2f, 0.09f, H("#1d232a"), H("#414b55"));
        p.L(-bore / 2 + 0.05f, front - 0.02f, bore / 2 - 0.05f, front - 0.02f, new Color(1f, 0.2f, 0.2f, 0.8f), 0.012f);
        p.Text(mri ? "MRI 1.5T" : "CT", -gw / 2 + (mri ? 0.42f : 0.26f), top + 0.2f, mri ? 0.11f : 0.14f, Painter.Dk(trim, 0.1f));
        p.G(gw / 2 - 0.4f, top + 0.12f, 0.26f, 0.14f, 0.02f, H("#30363d"), H("#1b1f24"), false, 0, false);
        p.C(gw / 2 - 0.34f, top + 0.19f, 0.022f, H("#43a047"), false, false);
        p.C(gw / 2 - 0.27f, top + 0.19f, 0.022f, H("#ffb300"), false, false);
        p.C(gw / 2 - 0.2f, top + 0.19f, 0.022f, H("#59616b"), false, false);
    }

    private static void ControlConsole(Painter p, float w, float h)
    {
        float d = h - 0.34f, y = -h / 2 + 0.08f;
        OfficeChair(p, 0, h / 2 - 0.08f, 180);
        Laminate(p, -w / 2 + 0.05f, y, w - 0.1f, d, H("#7d8791"), 0.04f);
        Computer(p, -w / 4 - 0.05f, y + 0.3f, H("#7fc4ff"));
        Computer(p, w / 4 - 0.15f, y + 0.3f, H("#b0bec5"));
        // Scan control box with its emergency stop, and the intercom microphone.
        p.G(w / 2 - 0.36f, y + 0.26f, 0.26f, 0.3f, 0.03f, H("#4a5059"), H("#2c3138"), false, 2);
        p.Ball(w / 2 - 0.29f, y + 0.34f, 0.04f, H("#e53935"));
        p.C(w / 2 - 0.18f, y + 0.34f, 0.028f, H("#43a047"), false, false);
        for (int i = 0; i < 4; i++) p.R(w / 2 - 0.33f + i * 0.055f, y + 0.46f, 0.04f, 0.05f, 0.006f, H("#9aa3ad"), 0, false);
        p.L(-0.04f, y + 0.5f, -0.04f, y + 0.36f, Ink, 0.018f);
        p.Ball(-0.04f, y + 0.36f, 0.028f, H("#59616b"));
    }

    private static void ReportingDesk(Painter p, float w, float h)
    {
        float d = h - 0.34f, y = -h / 2 + 0.08f;
        OfficeChair(p, 0, h / 2 - 0.08f, 180);
        p.Shadow(-w / 2 + 0.05f, y, w - 0.1f, d, 0.04f, 7);
        p.G(-w / 2 + 0.05f, y, w - 0.1f, d, 0.04f, H("#6f7e8d"), H("#566473"));
        // Two tall diagnostic displays showing films, and the worklist screen between them.
        foreach (float x in new[] { -0.52f, 0.52f })
        {
            p.R(x - 0.3f, y + 0.07f, 0.6f, 0.055f, 0.012f, H("#111418"), 2);
            p.G(x - 0.28f, y + 0.125f, 0.56f, 0.22f, 0, new Color(0.92f, 0.95f, 1f, 0.6f), new Color(0.92f, 0.95f, 1f, 0f), false, 0, false);
            p.E(x, y + 0.2f, 0.11f, 0.05f, new Color(1, 1, 1, 0.5f), false, false);
        }
        p.R(-0.16f, y + 0.09f, 0.32f, 0.05f, 0.012f, H("#111418"), 2);
        p.G(-0.15f, y + 0.14f, 0.3f, 0.12f, 0, new Color(0.5f, 0.78f, 1f, 0.5f), new Color(0.5f, 0.78f, 1f, 0f), false, 0, false);
        p.G(-0.22f, y + 0.4f, 0.44f, 0.13f, 0.015f, H("#3a4048"), H("#23272d"), false, 1);
        p.G(0.28f, y + 0.42f, 0.065f, 0.1f, 0.03f, H("#50565f"), H("#30353c"), false, 1);
        // Dictation microphone and a mug.
        p.L(-0.42f, y + 0.5f, -0.34f, y + 0.4f, Ink, 0.03f);
        p.Ball(-0.34f, y + 0.4f, 0.025f, H("#9aa3ad"));
        Mug(p, 0.6f, y + 0.46f, H("#e8f0f7"));
    }

    private static void LeadScreen(Painter p)
    {
        // A mobile lead-glass screen: a slim panel between two wheeled feet.
        foreach (float x in new[] { -0.38f, 0.38f })
        {
            p.G(x - 0.035f, -0.24f, 0.07f, 0.48f, 0.03f, H("#8f9aa4"), H("#6b7480"), false, 3);
            p.C(x, -0.22f, 0.035f, Rubber, false, false);
            p.C(x, 0.22f, 0.035f, Rubber, false, false);
        }
        p.Shadow(-0.4f, -0.06f, 0.8f, 0.12f, 0.02f, 5);
        p.G(-0.4f, -0.06f, 0.8f, 0.12f, 0.02f, H("#8f9aa4"), H("#69727c"));
        p.G(-0.33f, -0.04f, 0.66f, 0.08f, 0.01f, new Color(0.82f, 0.93f, 0.97f, 0.95f), new Color(0.55f, 0.78f, 0.88f, 0.95f), false, 0, false);
        p.L(-0.3f, -0.025f, 0.05f, -0.025f, new Color(1, 1, 1, 0.8f), 0.012f);
        p.C(0.22f, 0.0f, 0.035f, H("#ffd21f"), false, false);
        for (int i = 0; i < 3; i++) p.C(0.22f + Mathf.Cos(i * 2.094f) * 0.018f, Mathf.Sin(i * 2.094f) * 0.018f, 0.009f, Ink, false, false);
    }

    private static void CArm(Painter p, float h)
    {
        // The mobile base with its handles and screen at the bottom; the arm reaches up to hold the detector over the table.
        float by = h / 2 - 0.82f;
        p.At(0, by + 0.4f, 0, () => Castors(p, 0.68f, 0.78f));
        p.Shadow(-0.32f, by, 0.64f, 0.78f, 0.1f, 8);
        p.G(-0.32f, by, 0.64f, 0.78f, 0.1f, H("#f4f6f8"), H("#cdd4da"));
        p.G(-0.26f, by + 0.42f, 0.52f, 0.3f, 0.03f, H("#3a4048"), H("#23272d"), false, 2);
        Display(p, -0.24f, by + 0.44f, 0.48f, 0.26f, H("#b0bec5"), 1);
        Tube(p, -0.3f, by + 0.78f, 0.3f, by + 0.78f, 0.035f, Steel);
        p.Ball(0, by + 0.2f, 0.11f, H("#d9dee3"), true);
        Tube(p, 0, by + 0.2f, 0, -h / 2 + 0.34f, 0.11f, H("#e9edf0"));
        p.L(-0.07f, by + 0.1f, -0.2f, -h / 2 + 0.5f, Ink, 0.015f);
        p.Shadow(-0.22f, -h / 2 + 0.08f, 0.44f, 0.44f, 0.22f, 8);
        p.C(0, -h / 2 + 0.3f, 0.22f, H("#eef1f4"));
        p.C(0, -h / 2 + 0.3f, 0.17f, H("#c9d0d7"), false, false);
        p.C(0, -h / 2 + 0.3f, 0.1f, H("#3a4048"), false, false);
        p.C(-0.05f, -h / 2 + 0.25f, 0.05f, new Color(1, 1, 1, 0.25f), false, false);
        p.C(0.18f, -h / 2 + 0.12f, 0.03f, H("#c62828"), false, false);
    }

    private static void BodyBox(Painter p, float w, float h)
    {
        // A sealed glass cabin for lung function tests, with the seat and mouthpiece inside and the analyser alongside.
        float cw = w - 0.62f, ch = h - 0.2f, x = -w / 2 + 0.1f, y = -h / 2 + 0.1f;
        p.Shadow(x, y, cw, ch, 0.14f, 9);
        p.G(x, y, cw, ch, 0.14f, H("#26a69a"), H("#00796b"));
        p.G(x + 0.07f, y + 0.07f, cw - 0.14f, ch - 0.14f, 0.1f, new Color(0.9f, 0.98f, 0.98f, 1f), new Color(0.74f, 0.9f, 0.92f, 1f));
        p.At(x + cw / 2, y + ch / 2 + 0.12f, 180, () => PatientChair(p, 0, 0, 0, H("#26a69a")));
        Tube(p, x + cw / 2 + 0.3f, y + 0.24f, x + cw / 2, y + 0.42f, 0.04f, Steel);
        p.Ball(x + cw / 2, y + 0.44f, 0.05f, H("#eef1f4"));
        p.L(x + 0.14f, y + 0.12f, x + 0.6f, y + 0.1f, new Color(1, 1, 1, 0.85f), 0.025f);
        Tube(p, x + cw - 0.03f, y + ch * 0.4f, x + cw - 0.03f, y + ch * 0.62f, 0.04f, Steel);
        // Analyser cart.
        float ax = w / 2 - 0.5f;
        p.G(ax, y + 0.2f, 0.42f, 0.7f, 0.04f, Plastic, PlasticShade, false, 5);
        Display(p, ax + 0.04f, y + 0.26f, 0.34f, 0.24f, H("#4dd0e1"), 3);
        p.G(ax + 0.06f, y + 0.58f, 0.3f, 0.12f, 0.015f, H("#4a5059"), H("#353a42"), false, 1);
        Hose(p, ax, y + 0.8f, x + cw, y + ch * 0.8f, H("#cfe6f7"));
    }

    private static void AudiometryBooth(Painter p, float w, float h)
    {
        // A sound-proof booth: thick insulated walls, perforated lining, a double-glazed window and a heavy door.
        float x = -w / 2 + 0.06f, y = -h / 2 + 0.06f, bw = w - 0.12f, bh = h - 0.12f;
        p.Shadow(x, y, bw, bh, 0.06f, 10);
        p.G(x, y, bw, bh, 0.06f, H("#a9b6c0"), H("#7f8d98"));
        p.G(x + 0.13f, y + 0.13f, bw - 0.26f, bh - 0.26f, 0.03f, H("#e4eaee"), H("#cfd8de"));
        for (float dx = x + 0.2f; dx < x + bw - 0.16f; dx += 0.12f)
        for (float dy = y + 0.2f; dy < y + bh - 0.16f; dy += 0.12f)
            if (dx < x + 0.4f || dx > x + bw - 0.44f || dy < y + 0.4f) p.C(dx, dy, 0.016f, new Color(0.45f, 0.52f, 0.58f, 0.5f), false, false);
        PatientChair(p, 0, 0.12f, 0, H("#1565c0"));
        // Headphones on their hook and the patient's response button.
        p.Arc(-0.5f, -0.4f, 0.1f, 180, 360, Ink, 0.03f);
        p.G(-0.63f, -0.42f, 0.07f, 0.11f, 0.03f, H("#e53935"), H("#b71c1c"), false, 1);
        p.G(-0.44f, -0.42f, 0.07f, 0.11f, 0.03f, H("#1e88e5"), H("#0d47a1"), false, 1);
        p.G(0.42f, 0.02f, 0.1f, 0.16f, 0.03f, H("#eef1f4"), H("#c6ced6"), false, 1);
        p.C(0.47f, 0.07f, 0.025f, H("#43a047"), false, false);
        // Window in the front wall and the door with its lever latch.
        p.G(x + 0.2f, y + bh - 0.11f, bw * 0.45f, 0.09f, 0.01f, new Color(0.82f, 0.93f, 0.97f, 1f), new Color(0.58f, 0.8f, 0.9f, 1f));
        p.L(x + 0.24f, y + bh - 0.085f, x + bw * 0.4f, y + bh - 0.085f, new Color(1, 1, 1, 0.8f), 0.012f);
        p.G(x + bw * 0.62f, y + bh - 0.13f, bw * 0.3f, 0.13f, 0.02f, H("#8fa0ad"), H("#6b7a86"));
        Tube(p, x + bw * 0.86f, y + bh - 0.065f, x + bw * 0.86f, y + bh + 0.02f, 0.03f, Steel);
    }

    private static void ParallelBars(Painter p, float h)
    {
        // A non-slip walkway between two height-adjustable handrails.
        float l = h - 0.16f, t = -l / 2;
        p.Shadow(-0.42f, t, 0.84f, l, 0.03f, 6);
        p.G(-0.42f, t, 0.84f, l, 0.03f, H("#c9d2da"), H("#aab4bd"));
        p.G(-0.26f, t + 0.06f, 0.52f, l - 0.12f, 0.02f, H("#5d6b78"), H("#4b5863"), false, 0, false);
        for (float y = t + 0.2f; y < t + l - 0.1f; y += 0.16f) p.L(-0.22f, y, 0.22f, y, new Color(1, 1, 1, 0.1f), 0.012f);
        p.Poly(new[] { new Vector2(-0.07f, t + 0.3f), new Vector2(0, t + 0.16f), new Vector2(0.07f, t + 0.3f) }, new Color(1f, 0.8f, 0.2f, 0.8f));
        foreach (float x in new[] { -0.36f, 0.36f })
        {
            foreach (float y in new[] { t + 0.12f, 0f, t + l - 0.12f })
            {
                p.C(x, y, 0.055f, H("#8b949e"), true);
                p.C(x, y, 0.025f, H("#f28c28"), false, false);
            }
            Tube(p, x, t + 0.04f, x, t + l - 0.04f, 0.045f, H("#eef1f4"));
        }
    }

    private static void BodyFridge(Painter p, float w, float h)
    {
        // A three-door refrigerated body store in stainless steel; the doors and their latches face the user.
        float d = h - 0.14f, y = -h / 2 + 0.05f;
        p.Shadow(-w / 2 + 0.04f, y, w - 0.08f, d, 0.03f, 9);
        Metal(p, -w / 2 + 0.04f, y, w - 0.08f, d, 0.03f);
        for (int i = 0; i < 10; i++) p.L(-w / 2 + 0.2f + i * 0.17f, y + 0.06f, -w / 2 + 0.3f + i * 0.17f, y + 0.06f, SteelDark, 0.02f);
        p.G(-w / 2 + 0.1f, y + 0.14f, 0.5f, 0.2f, 0.02f, H("#aab3bc"), H("#8b949e"), false, 1);
        p.C(-w / 2 + 0.35f, y + 0.24f, 0.07f, H("#59616b"), false, false);
        float dw = (w - 0.16f) / 3;
        for (int i = 0; i < 3; i++)
        {
            float x = -w / 2 + 0.08f + i * dw;
            p.G(x + 0.01f, y + d - 0.2f, dw - 0.02f, 0.2f, 0.02f, H("#f1f3f5"), H("#b7bfc7"));
            Tube(p, x + dw * 0.3f, y + d - 0.07f, x + dw * 0.7f, y + d - 0.07f, 0.03f, H("#59616b"));
            p.R(x + dw * 0.38f, y + d - 0.17f, dw * 0.24f, 0.06f, 0.005f, Colors.White, 0, false);
        }
        p.R(w / 2 - 0.42f, y + 0.16f, 0.26f, 0.1f, 0.01f, H("#0d2233"), 0, false);
        p.Text("3°C", w / 2 - 0.29f, y + 0.21f, 0.07f, H("#4fc3f7"));
    }

    // ---------------------------------------------------------------- outdoors

    /// <summary>The ambulance bay painted on the tarmac: a hatched yellow box with its lettering.</summary>
    private static void AmbulanceBay(Painter p, float w, float h)
    {
        var yellow = new Color("#f2c41c");
        float x = -w / 2 + 0.12f, y = -h / 2 + 0.12f, bw = w - 0.24f, bh = h - 0.24f;
        for (float d = 0.3f; d < bw + bh; d += 0.45f)
            p.L(x + Math.Min(d, bw), y + Math.Max(0, d - bw), x + Math.Max(0, d - bh), y + Math.Min(d, bh), new Color(yellow, 0.22f), 0.05f);
        p.L(x, y, x + bw, y, yellow, 0.12f);
        p.L(x, y + bh, x + bw, y + bh, yellow, 0.12f);
        p.L(x, y - 0.06f, x, y + bh + 0.06f, yellow, 0.12f);
        p.L(x + bw, y - 0.06f, x + bw, y + bh + 0.06f, yellow, 0.12f);
        p.At(0, h / 2 - 0.5f, 0, () => p.Text("AMBULANCE", 0, 0, Math.Min(0.36f, bw / 7f), yellow));
    }

    /// <summary>
    /// A double-crewed ambulance parked in its bay, seen from above, nose towards the top of the bay. It is drawn
    /// above people so crews and patients appear from beneath it as they get out.
    /// </summary>
    public static void Ambulance(Painter p, FurnitureDefinition def, FurnitureInstance f)
    {
        var (fw, fh) = FurnitureGeometry.Size(def, f.Rotation);
        p.At(f.X + fw / 2f, f.Y + fh / 2f, 90 * (f.Rotation & 3), () =>
        {
            const float bw = 2.2f, l = 4.5f;
            float t = -def.Height / 2f + 0.3f;
            var yellow = H("#f5e342");
            var green = H("#2e9d48");
            p.Shadow(-bw / 2, t, bw, l, 0.22f, 14, 0.34f);
            // Cab: bonnet, windscreen and the door mirrors.
            p.G(-bw / 2 + 0.1f, t, bw - 0.2f, 1.5f, 0.3f, Painter.Lt(yellow, 0.25f), yellow);
            p.G(-bw / 2 + 0.24f, t + 0.62f, bw - 0.48f, 0.52f, 0.12f, H("#3d5568"), H("#1d2c38"));
            p.L(-bw / 2 + 0.34f, t + 0.7f, -0.1f, t + 0.68f, new Color(1, 1, 1, 0.35f), 0.04f);
            foreach (float s in new[] { -1f, 1f }) p.G(s * (bw / 2 + 0.02f) - 0.1f, t + 0.78f, 0.2f, 0.12f, 0.04f, H("#3a4048"), H("#1b1f24"), false, 2);
            p.L(-0.5f, t + 0.14f, 0.5f, t + 0.14f, new Color(0, 0, 0, 0.12f), 0.02f);
            // Saloon box body with the chequered edge, roof vent, beacons and lettering.
            p.G(-bw / 2, t + 1.2f, bw, l - 1.2f, 0.12f, Colors.White, H("#e4e9ee"));
            for (int i = 0; i < 10; i++)
            {
                float y = t + 1.3f + i * 0.31f;
                p.R(-bw / 2 + 0.03f, y, 0.16f, 0.29f, 0.01f, i % 2 == 0 ? yellow : green, 0, false);
                p.R(bw / 2 - 0.19f, y, 0.16f, 0.29f, 0.01f, i % 2 == 0 ? green : yellow, 0, false);
            }
            foreach (float y in new[] { t + 1.26f, t + l - 0.3f })
            {
                p.G(-0.75f, y, 1.5f, 0.2f, 0.05f, H("#5aa9ff"), H("#1e63c9"), false, 2);
                p.L(-0.65f, y + 0.06f, 0.2f, y + 0.06f, new Color(1, 1, 1, 0.55f), 0.03f);
                p.R(-0.06f, y, 0.12f, 0.2f, 0, H("#dfe4e8"), 0, false);
            }
            p.G(-0.36f, t + 3.62f, 0.72f, 0.44f, 0.05f, H("#f7f9fa"), H("#cfd6dc"), false, 3);
            for (int i = 0; i < 4; i++) p.L(-0.28f, t + 3.7f + i * 0.095f, 0.28f, t + 3.7f + i * 0.095f, new Color(0.4f, 0.46f, 0.52f, 0.5f), 0.02f);
            p.At(0, t + 2.82f, 90, () => p.Text("AMBULANCE", 0, 0, 0.23f, H("#12458f")));
            p.R(-0.06f, t + 1.56f, 0.12f, 0.36f, 0, green, 0, false);
            p.R(-0.18f, t + 1.68f, 0.36f, 0.12f, 0, green, 0, false);
            p.G(-bw / 2 + 0.2f, t + l - 0.06f, bw - 0.4f, 0.14f, 0.03f, H("#8b949e"), H("#59616b"), false, 2);
        });
    }
}
