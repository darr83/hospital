using System;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>Clinical equipment: monitors, carts, trolleys, sinks, laboratory kit and treatment chairs.</summary>
public static partial class FurnitureRenderer
{
    /// <summary>A mobile cart body with castors, a shadow and a shaded top, used under most wheeled equipment.</summary>
    private static void Cart(Painter p, float w, float h, Color top, Color shade, float r = 0.06f)
    {
        Castors(p, w + 0.02f, h + 0.02f);
        p.Shadow(-w / 2, -h / 2, w, h, r, 7);
        p.G(-w / 2, -h / 2, w, h, r, top, shade);
    }

    /// <summary>A vital-signs monitor on a roll stand with its basket of cuffs and leads.</summary>
    private static void RollStand(Painter p, Color glow, bool bedside)
    {
        Wheel5(p, 0, 0.06f, 0.3f);
        // Wire basket with the blood pressure cuff and probe leads coiled inside.
        p.R(-0.2f, 0.08f, 0.4f, 0.26f, 0.03f, new Color(0.8f, 0.83f, 0.86f, 0.55f), 3);
        for (int i = 1; i < 5; i++) p.L(-0.2f + i * 0.08f, 0.09f, -0.2f + i * 0.08f, 0.33f, new Color(0.45f, 0.5f, 0.56f, 0.5f), 0.008f);
        for (int i = 1; i < 3; i++) p.L(-0.19f, 0.08f + i * 0.087f, 0.19f, 0.08f + i * 0.087f, new Color(0.45f, 0.5f, 0.56f, 0.5f), 0.008f);
        p.G(-0.16f, 0.13f, 0.2f, 0.13f, 0.04f, H("#35518a"), H("#22386a"), false, 0, false);
        p.Arc(0.09f, 0.2f, 0.06f, 0, 300, H("#6b7480"), 0.015f);
        p.C(0.15f, 0.27f, 0.022f, H("#e53935"), false, false);
        p.Ball(0, 0.06f, 0.035f, Steel);
        // Monitor head.
        p.G(-0.29f, -0.3f, 0.58f, 0.34f, 0.05f, Plastic, PlasticShade, false, 5);
        Display(p, -0.26f, -0.27f, 0.42f, 0.25f, glow, bedside ? 0 : 3);
        for (int i = 0; i < 3; i++) p.C(0.215f, -0.23f + i * 0.08f, 0.022f, i == 0 ? H("#ffb300") : H("#b8c1ca"), false, false);
        Tube(p, -0.14f, -0.32f, 0.14f, -0.32f, 0.03f, H("#9aa5af"));
        if (!bedside)
        {
            // Thermometer and probe covers clipped to the side.
            p.G(0.3f, -0.2f, 0.09f, 0.2f, 0.02f, H("#5aa9e6"), H("#2f7fc4"), false, 2);
            p.R(0.325f, -0.24f, 0.04f, 0.1f, 0.01f, Colors.White, 0, false);
        }
    }

    private static void EcgCart(Painter p)
    {
        Cart(p, 0.72f, 0.66f, Plastic, PlasticShade);
        p.G(-0.31f, -0.29f, 0.62f, 0.4f, 0.03f, H("#dfe5ea"), H("#c3cbd3"), false, 2);
        Display(p, -0.28f, -0.26f, 0.4f, 0.22f, H("#3cff7a"), 0);
        for (int i = 0; i < 3; i++) p.R(0.15f, -0.25f + i * 0.075f, 0.13f, 0.055f, 0.01f, i == 2 ? H("#43a047") : H("#7d8791"), 0, false);
        for (int i = 0; i < 9; i++) p.R(-0.27f + i * 0.045f, 0.0f, 0.035f, 0.03f, 0.005f, H("#8a949e"), 0, false);
        // The pink trace paper feeding out, and the ten leads with their coloured clips.
        p.G(-0.3f, 0.14f, 0.32f, 0.17f, 0.005f, H("#ffe9ec"), H("#ffd2d8"), false, 1);
        Trace(p, -0.29f, 0.225f, 0.3f, 0.04f, H("#1c1c1c"));
        Color[] leads = { H("#e53935"), H("#fdd835"), H("#43a047"), H("#212121"), H("#8d6e63"), H("#7e57c2") };
        for (int i = 0; i < 6; i++)
        {
            float lx = 0.08f + i * 0.045f;
            p.L(0.2f, 0.12f, lx, 0.3f + (i % 2) * 0.05f, H("#8a949e"), 0.01f);
            p.C(lx, 0.3f + (i % 2) * 0.05f, 0.02f, leads[i], false, false);
        }
        p.G(0.14f, 0.07f, 0.14f, 0.07f, 0.02f, H("#4a5059"), H("#30353c"), false, 0, false);
    }

    private static void CrashTrolley(Painter p)
    {
        var red = H("#d32f2f");
        Cart(p, 0.84f, 0.64f, H("#e85a52"), H("#b92a25"));
        p.G(-0.39f, -0.29f, 0.78f, 0.5f, 0.03f, H("#f6f7f8"), H("#dfe3e7"), false, 0, false);
        // Defibrillator with its screen, shock button and paddles.
        p.G(-0.36f, -0.26f, 0.42f, 0.34f, 0.04f, H("#4a525b"), H("#2c3238"), false, 3);
        Display(p, -0.33f, -0.23f, 0.22f, 0.15f, H("#3cff7a"), 0);
        p.Ball(-0.03f, -0.19f, 0.035f, H("#ffca28"));
        p.C(-0.03f, -0.09f, 0.025f, H("#e53935"), false, false);
        foreach (float px in new[] { -0.31f, -0.17f })
        {
            p.G(px, -0.04f, 0.11f, 0.1f, 0.03f, H("#59626c"), H("#3a4149"), false, 0, false);
            p.R(px + 0.03f, -0.02f, 0.05f, 0.06f, 0.015f, H("#f2c21a"), 0, false);
        }
        // Oxygen cylinder, sharps bin, suction and the checklist.
        p.G(0.1f, -0.26f, 0.13f, 0.44f, 0.06f, H("#30353b"), H("#15181c"), true, 2);
        p.G(0.1f, -0.26f, 0.13f, 0.12f, 0.06f, Colors.White, H("#cfd5db"), true, 0, false);
        p.Ball(0.165f, -0.2f, 0.03f, H("#43a047"));
        SharpsBin(p, 0.31f, -0.18f);
        p.G(0.25f, -0.05f, 0.13f, 0.14f, 0.03f, new Color(0.85f, 0.95f, 1f, 0.9f), new Color(0.65f, 0.82f, 0.95f, 0.9f), false, 1);
        p.L(0.31f, 0.09f, 0.2f, 0.17f, H("#b7c7d6"), 0.015f);
        Papers(p, 0.26f, 0.17f, 80, true);
        // Drawer fronts on the user's side.
        p.R(-0.42f, 0.22f, 0.84f, 0.1f, 0.03f, Painter.Dk(red, 0.18f), 0, false);
        for (int i = 0; i < 3; i++) Tube(p, -0.34f + i * 0.26f, 0.275f, -0.18f + i * 0.26f, 0.275f, 0.025f, Steel);
    }

    private static void Cylinder(Painter p, float x, float y, float r, Color body, Color shoulder, Color wheel)
    {
        p.C(x, y, r, body, true);
        p.C(x, y, r * 0.72f, shoulder, false, false);
        p.C(x - r * 0.2f, y - r * 0.22f, r * 0.3f, new Color(1, 1, 1, 0.35f), false, false);
        p.C(x, y, r * 0.3f, SteelDark, false, false);
        for (int i = 0; i < 3; i++)
        {
            float a = i * Mathf.Tau / 3 + 0.4f;
            p.L(x, y, x + Mathf.Cos(a) * r * 0.42f, y + Mathf.Sin(a) * r * 0.42f, wheel, 0.022f);
        }
        p.C(x, y, r * 0.12f, wheel, false, false);
    }

    private static void OxygenStore(Painter p)
    {
        GasPanel(p, 0, -0.42f, 0.86f);
        // Two cylinders chained in their floor rack, with a regulator and flowmeter on the first.
        Metal(p, -0.4f, -0.22f, 0.8f, 0.5f, 0.05f, 5);
        p.R(-0.36f, -0.18f, 0.72f, 0.42f, 0.04f, H("#9aa3ad"), 0, false);
        Cylinder(p, -0.19f, 0.03f, 0.17f, H("#22262b"), Colors.White, H("#43a047"));
        Cylinder(p, 0.19f, 0.03f, 0.17f, H("#22262b"), Colors.White, H("#43a047"));
        p.L(-0.4f, 0.03f, 0.4f, 0.03f, new Color(0.75f, 0.78f, 0.82f, 0.9f), 0.012f);
        p.C(-0.33f, -0.14f, 0.05f, Colors.White);
        p.L(-0.33f, -0.14f, -0.3f, -0.17f, H("#e53935"), 0.012f);
        p.G(0.28f, -0.2f, 0.05f, 0.14f, 0.01f, new Color(0.85f, 0.95f, 1f, 0.9f), new Color(0.7f, 0.85f, 0.95f, 0.9f), false, 0, true);
        p.C(0.305f, -0.11f, 0.014f, H("#1b1f24"), false, false);
        p.L(-0.19f, 0.2f, -0.05f, 0.36f, new Color(0.7f, 0.92f, 0.8f, 0.95f), 0.018f);
        p.G(-0.08f, 0.33f, 0.14f, 0.09f, 0.04f, new Color(0.8f, 0.95f, 0.9f, 0.9f), new Color(0.6f, 0.85f, 0.78f, 0.9f), false, 1);
    }

    /// <summary>A corrugated breathing hose: a pale tube with ribs along it.</summary>
    private static void Hose(Painter p, float x1, float y1, float x2, float y2, Color c)
    {
        p.L(x1, y1, x2, y2, Painter.Dk(c, 0.25f), 0.05f);
        p.L(x1, y1, x2, y2, c, 0.035f);
        var a = new Vector2(x1, y1);
        var d = new Vector2(x2, y2) - a;
        var n = new Vector2(-d.Y, d.X).Normalized() * 0.018f;
        int ribs = Math.Max(2, (int)(d.Length() / 0.04f));
        for (int i = 1; i < ribs; i++)
        {
            var c0 = a + d * i / ribs;
            p.L(c0.X - n.X, c0.Y - n.Y, c0.X + n.X, c0.Y + n.Y, Painter.Dk(c, 0.3f), 0.008f);
        }
    }

    private static void Ventilator(Painter p)
    {
        Cart(p, 0.66f, 0.74f, H("#f7f1fa"), H("#dccfe6"));
        p.G(-0.29f, -0.33f, 0.58f, 0.36f, 0.03f, H("#3a4048"), H("#23272d"), false, 2);
        Display(p, -0.27f, -0.31f, 0.44f, 0.32f, H("#4dd0e1"), 0);
        p.Ball(0.22f, -0.24f, 0.04f, H("#cfd6dd"));
        p.C(0.22f, -0.12f, 0.022f, H("#e53935"), false, false);
        p.C(0.22f, -0.05f, 0.022f, H("#fdd835"), false, false);
        // Humidifier chamber and the inspiratory and expiratory limbs of the circuit.
        p.C(-0.14f, 0.2f, 0.11f, H("#b9c2cb"), true);
        p.Ball(-0.14f, 0.2f, 0.085f, new Color(0.62f, 0.83f, 0.97f, 0.95f));
        p.G(0.02f, 0.1f, 0.2f, 0.2f, 0.03f, H("#ba68c8"), H("#8e44ad"), false, 2);
        p.C(0.12f, 0.2f, 0.05f, H("#e1bee7"), false, false);
        Hose(p, -0.06f, 0.26f, 0.2f, 0.42f, H("#cfe6f7"));
        Hose(p, 0.2f, 0.3f, 0.38f, 0.44f, H("#cfe6f7"));
    }

    private static void AnaestheticMachine(Painter p)
    {
        Cart(p, 0.86f, 0.8f, H("#eaf6f4"), H("#c4ddd9"));
        // Gas cylinders on the back yoke.
        Cylinder(p, -0.3f, -0.32f, 0.075f, H("#22262b"), Colors.White, H("#9aa3ad"));
        Cylinder(p, -0.12f, -0.32f, 0.075f, H("#1e63b0"), H("#1e63b0"), H("#9aa3ad"));
        // Monitor shelf and the ventilator screen.
        p.G(0.0f, -0.38f, 0.4f, 0.3f, 0.03f, H("#3a4048"), H("#23272d"), false, 3);
        Display(p, 0.02f, -0.36f, 0.36f, 0.26f, H("#69f0ae"), 0);
        // Flowmeters, then the two vaporisers with their dials.
        p.G(-0.39f, -0.2f, 0.2f, 0.26f, 0.02f, H("#f7f9fa"), H("#dbe1e6"), false, 2);
        Color[] gases = { Colors.White, H("#1e63b0"), H("#fdd835") };
        for (int i = 0; i < 3; i++)
        {
            p.R(-0.37f + i * 0.06f, -0.18f, 0.035f, 0.2f, 0.01f, new Color(0.8f, 0.9f, 0.96f, 1f));
            p.C(-0.352f + i * 0.06f, -0.06f - i * 0.04f, 0.014f, H("#1b1f24"), false, false);
            p.C(-0.352f + i * 0.06f, 0.04f, 0.02f, gases[i], false, true);
        }
        foreach (var (x, c) in new[] { (-0.15f, H("#fdd835")), (0.02f, H("#8e44ad")) })
        {
            p.G(x, -0.05f, 0.15f, 0.2f, 0.03f, Painter.Lt(c, 0.25f), c, false, 2);
            p.Ball(x + 0.075f, 0.04f, 0.05f, H("#e9edf0"));
            p.L(x + 0.075f, 0.04f, x + 0.1f, 0.01f, Ink, 0.012f);
        }
        // Bellows in its clear housing, the soda-lime absorber, breathing hoses and the reservoir bag.
        p.C(0.29f, 0.03f, 0.105f, H("#aeb7c0"), true);
        p.C(0.29f, 0.03f, 0.085f, new Color(0.9f, 0.96f, 1f, 1f), false, false);
        for (int i = 0; i < 3; i++) p.Arc(0.29f, 0.03f, 0.065f - i * 0.02f, 0, 360, H("#2a2f36"), 0.012f);
        p.C(-0.27f, 0.2f, 0.095f, H("#b0b8c0"), true);
        p.C(-0.27f, 0.2f, 0.075f, H("#f3ede0"), false, false);
        for (int i = 0; i < 6; i++) p.C(-0.27f + Mathf.Cos(i * 1.05f) * 0.04f, 0.2f + Mathf.Sin(i * 1.05f) * 0.04f, 0.012f, H("#c9b9d8"), false, false);
        Metal(p, -0.14f, 0.2f, 0.5f, 0.17f, 0.02f, 1);
        Hose(p, -0.2f, 0.28f, 0.02f, 0.45f, H("#d6ecf7"));
        Hose(p, -0.3f, 0.3f, -0.12f, 0.47f, H("#d6ecf7"));
        p.E(0.36f, 0.3f, 0.07f, 0.1f, H("#2f9e5a"), true);
        p.E(0.34f, 0.27f, 0.025f, 0.04f, new Color(1, 1, 1, 0.3f), false, false);
    }

    private static void InfusionStand(Painter p)
    {
        Wheel5(p, 0, 0.05f, 0.3f);
        p.Ball(0, 0.05f, 0.035f, Steel);
        Tube(p, -0.22f, -0.3f, 0.22f, -0.3f, 0.025f, Steel);
        foreach (var (x, c) in new[] { (-0.24f, H("#bfe3f7")), (0.1f, H("#f7e6a8")) })
        {
            p.G(x, -0.34f, 0.15f, 0.22f, 0.04f, Painter.Lt(c, 0.5f), c, false, 2);
            p.L(x + 0.03f, -0.28f, x + 0.12f, -0.28f, new Color(0.3f, 0.4f, 0.5f, 0.5f), 0.01f);
            p.L(x + 0.03f, -0.24f, x + 0.1f, -0.24f, new Color(0.3f, 0.4f, 0.5f, 0.5f), 0.01f);
            p.L(x + 0.075f, -0.12f, x + 0.075f, 0.0f, new Color(0.75f, 0.88f, 1f, 0.9f), 0.012f);
        }
        for (int i = 0; i < 2; i++)
        {
            float y = -0.02f + i * 0.17f;
            p.G(-0.2f, y, 0.4f, 0.15f, 0.025f, H("#f1ecf8"), H("#d5cbe6"), false, 3);
            Display(p, -0.18f, y + 0.02f, 0.2f, 0.1f, H("#69f0ae"), 2);
            p.C(0.08f, y + 0.075f, 0.022f, H("#43a047"), false, false);
            p.C(0.14f, y + 0.075f, 0.022f, H("#e53935"), false, false);
        }
    }

    /// <summary>A diagnostic device on a cart. kind: 1 EEG, 2 EMG, 3 audiometer, 4 CTG.</summary>
    private static void DeviceCart(Painter p, Color body, Color accent, int kind)
    {
        Cart(p, 0.7f, 0.66f, Painter.Lt(body, 0.4f), Painter.Dk(body, 0.08f));
        p.G(-0.31f, -0.29f, 0.62f, 0.07f, 0.02f, Painter.Lt(accent, 0.2f), accent, false, 0, false);
        p.G(-0.27f, -0.2f, 0.36f, 0.25f, 0.03f, H("#3a4048"), H("#23272d"), false, 2);
        Display(p, -0.25f, -0.18f, 0.32f, 0.21f, kind == 4 ? H("#ff80ab") : kind == 3 ? H("#4fc3f7") : H("#b388ff"), kind == 3 ? 3 : 0);
        switch (kind)
        {
            case 1:
                // Head box with its fan of electrode leads.
                p.G(0.12f, -0.18f, 0.18f, 0.2f, 0.02f, H("#eef0f3"), H("#cdd3da"), false, 2);
                Color[] leads = { H("#e53935"), H("#fdd835"), H("#43a047"), H("#1e88e5"), H("#fb8c00"), H("#8e24aa"), H("#00acc1"), H("#6d4c41") };
                for (int i = 0; i < 8; i++)
                {
                    p.C(0.15f + (i % 4) * 0.04f, -0.14f + (i / 4) * 0.06f, 0.012f, leads[i], false, false);
                    p.L(0.15f + (i % 4) * 0.04f, -0.02f, -0.22f + i * 0.07f, 0.24f + (i % 3) * 0.03f, leads[i], 0.009f);
                    p.C(-0.22f + i * 0.07f, 0.24f + (i % 3) * 0.03f, 0.016f, H("#d9dee3"), false, false);
                }
                break;
            case 2:
                // Amplifier with gain knobs, a stimulator probe and needle electrode lead.
                p.G(0.12f, -0.18f, 0.18f, 0.22f, 0.02f, H("#eef0f3"), H("#cdd3da"), false, 2);
                p.Ball(0.17f, -0.12f, 0.03f, accent);
                p.Ball(0.25f, -0.12f, 0.03f, H("#9aa3ad"));
                p.R(0.14f, -0.04f, 0.14f, 0.05f, 0.01f, Ink, 0, false);
                p.L(0.2f, 0.04f, -0.05f, 0.22f, H("#6b7480"), 0.012f);
                p.G(-0.2f, 0.16f, 0.17f, 0.07f, 0.03f, H("#eef0f3"), H("#c3cad2"), false, 1);
                p.C(-0.2f, 0.195f, 0.014f, Steel, false, false);
                p.L(0.24f, 0.04f, 0.2f, 0.26f, H("#e53935"), 0.009f);
                p.L(0.2f, 0.26f, 0.12f, 0.27f, Steel, 0.008f);
                break;
            case 3:
                // Audiometer dials and the headphones resting on the shelf.
                p.G(0.12f, -0.18f, 0.18f, 0.2f, 0.02f, H("#eef0f3"), H("#cdd3da"), false, 2);
                p.Ball(0.17f, -0.11f, 0.035f, H("#59616b"));
                p.Ball(0.25f, -0.11f, 0.035f, H("#59616b"));
                for (int i = 0; i < 4; i++) p.R(0.14f + i * 0.036f, -0.03f, 0.026f, 0.03f, 0.005f, i == 1 ? accent : H("#9aa3ad"), 0, false);
                p.Arc(-0.02f, 0.2f, 0.13f, 180, 360, Ink, 0.03f);
                p.G(-0.2f, 0.16f, 0.1f, 0.13f, 0.04f, H("#4a5059"), H("#2a2f36"), false, 2);
                p.G(0.06f, 0.16f, 0.1f, 0.13f, 0.04f, H("#4a5059"), H("#2a2f36"), false, 2);
                p.C(-0.15f, 0.225f, 0.03f, H("#1e88e5"), false, false);
                p.C(0.11f, 0.225f, 0.03f, H("#e53935"), false, false);
                p.G(0.2f, 0.14f, 0.09f, 0.11f, 0.02f, H("#f2c21a"), H("#d9a400"), false, 1);
                break;
            default:
                // Two transducers on their belts and the paper trace.
                p.G(0.12f, -0.2f, 0.19f, 0.3f, 0.005f, Colors.White, H("#f1f3f5"), false, 1);
                Trace(p, 0.13f, -0.12f, 0.17f, 0.03f, H("#d81b60"));
                p.L(0.13f, 0.0f, 0.3f, 0.02f, H("#1e88e5"), 0.01f);
                p.R(-0.28f, 0.16f, 0.5f, 0.045f, 0.01f, H("#f8bbd0"), 0, false);
                p.R(-0.28f, 0.24f, 0.5f, 0.045f, 0.01f, H("#bbdefb"), 0, false);
                p.Ball(-0.12f, 0.18f, 0.055f, H("#ec407a"), true);
                p.Ball(0.06f, 0.26f, 0.055f, H("#42a5f5"), true);
                break;
        }
    }

    private static void Colposcope(Painter p)
    {
        Wheel5(p, 0.12f, -0.1f, 0.3f);
        p.Ball(0.12f, -0.1f, 0.04f, Steel);
        Tube(p, 0.12f, -0.1f, -0.16f, 0.16f, 0.05f, H("#d9dee3"));
        p.Ball(-0.16f, 0.16f, 0.04f, H("#ad1457"));
        // Binocular head with its light and camera, pointing towards the couch.
        p.G(-0.33f, 0.1f, 0.26f, 0.22f, 0.05f, H("#fbe9f0"), H("#e8c4d3"), false, 4);
        p.C(-0.26f, 0.13f, 0.035f, Ink);
        p.C(-0.14f, 0.13f, 0.035f, Ink);
        p.C(-0.2f, 0.28f, 0.05f, H("#fff3c4"));
        p.C(-0.2f, 0.28f, 0.028f, H("#ffd54a"), false, false);
        Display(p, 0.16f, 0.14f, 0.24f, 0.16f, H("#f48fb1"), 1);
    }

    private static void EndoscopyStack(Painter p)
    {
        Cart(p, 0.66f, 0.7f, H("#f1f3f5"), H("#cfd5db"));
        p.G(-0.29f, -0.32f, 0.58f, 0.3f, 0.03f, H("#3a4048"), H("#23272d"), false, 3);
        Display(p, -0.27f, -0.3f, 0.54f, 0.26f, H("#ffcc80"), 1);
        // Processor and light source front panels.
        for (int i = 0; i < 2; i++)
        {
            float y = 0.02f + i * 0.13f;
            p.G(-0.29f, y, 0.44f, 0.11f, 0.015f, H("#e3e8ec"), H("#c2cad2"), false, 1);
            p.R(-0.26f, y + 0.03f, 0.12f, 0.05f, 0.005f, H("#16324a"), 0, false);
            p.C(-0.08f, y + 0.055f, 0.02f, i == 0 ? H("#43a047") : H("#ffb300"), false, false);
            p.C(0.08f, y + 0.055f, 0.03f, H("#59616b"), false, false);
        }
        // The scope itself, coiled on its hanger with the control head at the top.
        p.Arc(0.26f, 0.08f, 0.12f, 0, 360, H("#15181c"), 0.028f);
        p.Arc(0.26f, 0.08f, 0.075f, 30, 330, H("#15181c"), 0.022f);
        p.G(0.2f, -0.1f, 0.1f, 0.14f, 0.03f, H("#3a4048"), H("#15181c"), false, 1);
        p.C(0.3f, 0.2f, 0.018f, H("#fff59d"), false, false);
    }

    private static void SupplyTrolley(Painter p)
    {
        Cart(p, 0.74f, 0.56f, SteelLight, Steel, 0.04f);
        p.R(-0.34f, -0.25f, 0.68f, 0.5f, 0.03f, H("#dfe4e8"));
        // Glove boxes, dressing packs, saline, a kidney dish and tape.
        p.G(-0.31f, -0.22f, 0.2f, 0.12f, 0.01f, H("#6fb0f0"), H("#3f85d6"), false, 1);
        p.R(-0.25f, -0.185f, 0.08f, 0.04f, 0.02f, Colors.White, 0, false);
        p.G(-0.31f, -0.08f, 0.2f, 0.12f, 0.01f, H("#b48be0"), H("#8b5fc6"), false, 1);
        p.R(-0.25f, -0.045f, 0.08f, 0.04f, 0.02f, Colors.White, 0, false);
        for (int i = 0; i < 3; i++) p.G(-0.07f + i * 0.012f, -0.22f + i * 0.02f, 0.17f, 0.13f, 0.01f, Colors.White, H("#e9edf0"), false, 1);
        p.L(-0.03f, -0.13f, 0.08f, -0.13f, H("#43a047"), 0.012f);
        for (int i = 0; i < 3; i++) p.Ball(0.19f + i * 0.055f, -0.17f + (i % 2) * 0.03f, 0.035f, new Color(0.7f, 0.87f, 0.98f, 1f), true);
        p.E(-0.2f, 0.14f, 0.11f, 0.065f, Steel, true);
        p.E(-0.2f, 0.14f, 0.08f, 0.04f, SteelDark, false, false);
        p.C(0.03f, 0.13f, 0.05f, H("#f4efe2"), true);
        p.C(0.03f, 0.13f, 0.022f, H("#b8a888"), false, false);
        p.C(0.14f, 0.15f, 0.04f, H("#fbd6dc"), true);
        p.C(0.14f, 0.15f, 0.018f, H("#c98a95"), false, false);
        SharpsBin(p, 0.27f, 0.12f, 0.8f);
        Tube(p, -0.37f, -0.2f, -0.37f, 0.2f, 0.03f, Steel);
    }

    private static void MedicineTrolley(Painter p)
    {
        var green = H("#3f8a66");
        Cart(p, 0.7f, 0.62f, H("#62b08a"), green);
        p.G(-0.31f, -0.27f, 0.62f, 0.4f, 0.03f, H("#f3f8f5"), H("#dcebe3"), false, 0, false);
        // Prescription chart folder, pill pots, water jug and cups.
        p.G(-0.28f, -0.24f, 0.22f, 0.3f, 0.015f, H("#e5554b"), H("#c2362d"), false, 1);
        p.R(-0.25f, -0.2f, 0.16f, 0.07f, 0.005f, Colors.White, 0, false);
        for (int i = 0; i < 6; i++)
        {
            float x = -0.01f + (i % 3) * 0.075f, y = -0.2f + (i / 3) * 0.08f;
            p.C(x, y, 0.03f, new Color(1, 1, 1, 0.95f), true);
            p.C(x, y, 0.014f, new[] { H("#ef5350"), H("#42a5f5"), H("#ffee58") }[i % 3], false, false);
        }
        p.Ball(0.24f, -0.02f, 0.06f, new Color(0.55f, 0.8f, 0.98f, 1f), true);
        p.C(0.06f, 0.04f, 0.035f, Colors.White, true);
        p.C(0.06f, 0.04f, 0.022f, H("#e3e8ec"), false, false);
        // Locked drawers on the nurse's side.
        p.R(-0.35f, 0.18f, 0.7f, 0.13f, 0.03f, Painter.Dk(green, 0.15f), 0, false);
        Tube(p, -0.26f, 0.245f, -0.06f, 0.245f, 0.022f, Steel);
        Tube(p, 0.06f, 0.245f, 0.26f, 0.245f, 0.022f, Steel);
        p.C(0, 0.245f, 0.025f, H("#ffd54a"), false, true);
    }

    private static void InstrumentTrolley(Painter p)
    {
        Cart(p, 0.84f, 0.62f, SteelLight, Steel, 0.03f);
        p.G(-0.4f, -0.29f, 0.8f, 0.58f, 0.02f, H("#5fc8f0"), H("#2f9fd0"), false, 0, false);
        p.L(-0.38f, -0.1f, 0.38f, -0.1f, new Color(1, 1, 1, 0.14f), 0.01f);
        p.L(-0.1f, -0.27f, -0.1f, 0.27f, new Color(0, 0, 0, 0.06f), 0.01f);
        // Instruments laid out in order: ring handles towards the scrub nurse.
        for (int i = 0; i < 7; i++)
        {
            float x = -0.32f + i * 0.075f;
            p.L(x, -0.2f, x, 0.03f, H("#eef1f4"), 0.014f);
            p.L(x + 0.012f, -0.2f, x + 0.012f, 0.03f, H("#8b949e"), 0.006f);
            p.Arc(x - 0.012f, 0.055f, 0.02f, 0, 360, H("#dfe4e8"), 0.009f);
            p.Arc(x + 0.02f, 0.055f, 0.02f, 0, 360, H("#dfe4e8"), 0.009f);
        }
        p.E(0.28f, -0.14f, 0.1f, 0.06f, Steel, true);
        p.E(0.28f, -0.14f, 0.075f, 0.04f, SteelDark, false, false);
        foreach (float x in new[] { 0.22f, 0.33f })
        {
            p.C(x, 0.03f, 0.04f, Steel, true);
            p.C(x, 0.03f, 0.027f, x < 0.3f ? H("#8a4b1f") : new Color(0.8f, 0.92f, 1f, 1f), false, false);
        }
        for (int i = 0; i < 4; i++) p.R(-0.33f + i * 0.085f, 0.14f, 0.07f, 0.07f, 0.005f, Colors.White, i == 0 ? 1 : 0);
        p.L(0.12f, 0.2f, 0.34f, 0.16f, H("#eef1f4"), 0.012f);
        p.R(0.3f, 0.145f, 0.06f, 0.025f, 0.005f, H("#3f85d6"), 0, false);
    }

    private static void PlasterTrolley(Painter p)
    {
        Cart(p, 0.8f, 0.7f, Plastic, PlasticShade);
        p.R(-0.36f, -0.31f, 0.72f, 0.62f, 0.03f, H("#e3e8ec"));
        // Plaster bandage rolls, coloured casting tapes, a bowl of water and the plaster shears.
        for (int i = 0; i < 4; i++) p.G(-0.32f + i * 0.085f, -0.27f, 0.07f, 0.2f, 0.03f, Colors.White, H("#d9dee3"), true, 1);
        Color[] tapes = { H("#42a5f5"), H("#ec407a"), H("#ab47bc"), H("#66bb6a") };
        for (int i = 0; i < 4; i++)
        {
            p.C(-0.27f + i * 0.1f, 0.03f, 0.045f, tapes[i], true);
            p.C(-0.27f + i * 0.1f, 0.03f, 0.018f, H("#f4f6f8"), false, false);
        }
        p.C(0.2f, -0.13f, 0.14f, Steel, true);
        p.C(0.2f, -0.13f, 0.115f, new Color(0.62f, 0.83f, 0.97f, 1f), false, false);
        p.C(0.16f, -0.17f, 0.04f, new Color(1, 1, 1, 0.45f), false, false);
        p.L(-0.3f, 0.2f, -0.02f, 0.24f, Steel, 0.02f);
        p.L(-0.3f, 0.26f, -0.02f, 0.2f, Steel, 0.02f);
        p.R(-0.34f, 0.17f, 0.09f, 0.1f, 0.03f, H("#f28c28"), 0, false);
        p.G(0.08f, 0.1f, 0.24f, 0.17f, 0.02f, H("#fbf3df"), H("#ead9b0"), false, 1);
    }

    private static void MedicineCabinet(Painter p)
    {
        // A locked wall cupboard seen from above, its doors and keypad on the user's side.
        p.Shadow(-0.42f, -0.4f, 0.84f, 0.5f, 0.03f, 6);
        p.G(-0.42f, -0.4f, 0.84f, 0.5f, 0.03f, H("#fbfcfc"), H("#e1e6ea"));
        p.R(-0.42f, 0.03f, 0.84f, 0.07f, 0.02f, H("#c3cad1"), 0, false);
        p.L(0, -0.38f, 0, 0.1f, H("#aab2ba"), 0.01f);
        Tube(p, -0.1f, 0.065f, -0.03f, 0.065f, 0.02f, Steel);
        Tube(p, 0.03f, 0.065f, 0.1f, 0.065f, 0.02f, Steel);
        p.R(-0.055f, -0.3f, 0.11f, 0.28f, 0.01f, H("#2e9d48"), 0, false);
        p.R(-0.14f, -0.215f, 0.28f, 0.11f, 0.01f, H("#2e9d48"), 0, false);
        p.G(0.26f, -0.02f, 0.11f, 0.1f, 0.01f, H("#3a4048"), H("#23272d"), false, 0, false);
        p.C(0.38f, 0.065f, 0.016f, H("#e53935"), false, false);
        p.R(-0.38f, -0.36f, 0.16f, 0.08f, 0.01f, H("#e53935"), 0, false);
        p.Text("CD", -0.3f, -0.32f, 0.07f, Colors.White);
    }

    private static void Basin(Painter p, float x, float y, float w, float h)
    {
        p.G(x - w / 2, y - h / 2, w, h, Math.Min(w, h) * 0.3f, Colors.White, H("#e6ebef"), false, 4);
        p.E(x, y + h * 0.06f, w * 0.38f, h * 0.33f, H("#cfd8df"));
        p.E(x - w * 0.02f, y + h * 0.03f, w * 0.33f, h * 0.28f, H("#eef3f6"), false, false);
        p.E(x + w * 0.05f, y + h * 0.12f, w * 0.2f, h * 0.14f, new Color(0.62f, 0.72f, 0.8f, 0.22f), false, false);
        p.C(x, y + h * 0.1f, 0.022f, H("#7d8894"), false, false);
        // Mixer spout and elbow-operated lever taps.
        Tube(p, x, y - h / 2 + 0.03f, x, y - h * 0.08f, 0.03f, Steel);
        Tube(p, x - 0.03f, y - h / 2 + 0.05f, x - 0.14f, y - h / 2 + 0.11f, 0.025f, Steel);
        Tube(p, x + 0.03f, y - h / 2 + 0.05f, x + 0.14f, y - h / 2 + 0.11f, 0.025f, Steel);
    }

    private static void HandSink(Painter p)
    {
        p.R(-0.44f, -0.47f, 0.88f, 0.06f, 0.01f, H("#dfe7ec"), 0, true);
        Basin(p, -0.04f, -0.2f, 0.6f, 0.46f);
        Dispenser(p, -0.38f, -0.39f, H("#3f85d6"));
        Dispenser(p, 0.32f, -0.39f, H("#ec6fa0"));
        p.G(0.3f, -0.3f, 0.14f, 0.2f, 0.015f, Colors.White, H("#dfe4e8"), false, 2);
        p.R(0.33f, -0.13f, 0.08f, 0.015f, 0, H("#8b949e"), 0, false);
        Bin(p, 0.3f, 0.2f, H("#2b2f35"));
    }

    private static void ScrubSink(Painter p, float w)
    {
        // A long stainless trough with knee-operated taps, scrub solution and brush dispensers above.
        p.R(-w / 2 + 0.04f, -0.47f, w - 0.08f, 0.07f, 0.01f, H("#dfe7ec"));
        p.Shadow(-w / 2 + 0.06f, -0.4f, w - 0.12f, 0.62f, 0.05f, 6);
        Metal(p, -w / 2 + 0.06f, -0.4f, w - 0.12f, 0.62f, 0.05f);
        p.G(-w / 2 + 0.12f, -0.3f, w - 0.24f, 0.44f, 0.08f, H("#9aa5af"), H("#d5dbe0"));
        p.G(-w / 2 + 0.15f, -0.26f, w - 0.3f, 0.2f, 0.06f, new Color(1, 1, 1, 0.0f), new Color(1, 1, 1, 0.35f), false, 0, false);
        for (int i = 0; i < 3; i++)
        {
            float x = -w / 2 + 0.35f + i * (w - 0.7f) / 2;
            Tube(p, x, -0.38f, x, -0.14f, 0.035f, SteelLight);
            p.C(x, -0.12f, 0.025f, SteelDark, false, false);
            p.C(x, 0.0f, 0.02f, H("#6b7480"), false, false);
            Dispenser(p, x - 0.16f, -0.435f, i == 1 ? H("#8d5a2b") : H("#ec6fa0"));
        }
        p.L(-w / 2 + 0.12f, 0.19f, w / 2 - 0.12f, 0.19f, new Color(1, 1, 1, 0.7f), 0.012f);
    }

    private static void SampleFridge(Painter p)
    {
        p.Shadow(-0.4f, -0.42f, 0.8f, 0.84f, 0.04f, 8);
        p.G(-0.4f, -0.42f, 0.8f, 0.84f, 0.04f, H("#fcfdfd"), H("#dfe4e9"));
        for (int i = 0; i < 6; i++) p.L(-0.3f + i * 0.12f, -0.38f, -0.3f + i * 0.12f, -0.3f, H("#aab2ba"), 0.02f);
        // Door edge, handle, temperature display and the biohazard label.
        p.R(-0.4f, 0.3f, 0.8f, 0.12f, 0.03f, H("#c9d0d7"), 0, false);
        Tube(p, -0.3f, 0.36f, 0.0f, 0.36f, 0.03f, Steel);
        p.R(0.12f, 0.325f, 0.2f, 0.07f, 0.01f, H("#0d2233"), 0, false);
        p.Text("4°C", 0.22f, 0.36f, 0.055f, H("#4fc3f7"));
        p.Poly(new[] { new Vector2(0f, -0.2f), new Vector2(0.17f, 0.1f), new Vector2(-0.17f, 0.1f) }, H("#ffd21f"));
        p.C(0, 0.0f, 0.04f, Ink, false, false);
        p.C(0, 0.0f, 0.018f, H("#ffd21f"), false, false);
        p.R(-0.36f, -0.22f, 0.16f, 0.1f, 0.01f, H("#e3f2fd"));
    }

    private static void Analyser(Painter p)
    {
        p.Shadow(-0.43f, -0.38f, 0.86f, 0.76f, 0.05f, 8);
        p.G(-0.43f, -0.38f, 0.86f, 0.76f, 0.05f, H("#f8f9fa"), H("#d8dee3"));
        p.G(-0.43f, -0.38f, 0.86f, 0.1f, 0.04f, H("#2d6fb5"), H("#1e568f"), false, 0, false);
        Display(p, -0.38f, -0.22f, 0.36f, 0.26f, H("#4fd1ff"), 2);
        // Sample carousel under its clear lid, a reagent drawer and the result slip.
        p.C(0.2f, -0.04f, 0.19f, H("#b9c2cb"), true);
        p.C(0.2f, -0.04f, 0.165f, new Color(0.88f, 0.95f, 0.99f, 1f), false, false);
        for (int i = 0; i < 10; i++)
        {
            float a = i * Mathf.Tau / 10;
            p.C(0.2f + Mathf.Cos(a) * 0.115f, -0.04f + Mathf.Sin(a) * 0.115f, 0.026f, i % 3 == 0 ? H("#7e57c2") : H("#c62828"), false, false);
        }
        p.C(0.2f, -0.04f, 0.04f, SteelDark, false, false);
        p.C(0.14f, -0.1f, 0.05f, new Color(1, 1, 1, 0.35f), false, false);
        p.G(-0.38f, 0.1f, 0.36f, 0.2f, 0.02f, H("#e6ebef"), H("#cbd2d9"), false, 1);
        Tube(p, -0.3f, 0.2f, -0.1f, 0.2f, 0.022f, Steel);
        p.R(0.05f, 0.22f, 0.12f, 0.14f, 0.003f, Colors.White, 1);
        p.C(0.33f, 0.27f, 0.022f, H("#43a047"), false, false);
    }

    private static void Centrifuge(Painter p)
    {
        p.Shadow(-0.36f, -0.36f, 0.72f, 0.74f, 0.1f, 8);
        p.G(-0.36f, -0.36f, 0.72f, 0.74f, 0.1f, H("#f4f6f8"), H("#cfd6dc"));
        p.C(0, -0.05f, 0.27f, H("#aab3bc"));
        p.C(0, -0.05f, 0.24f, H("#39424b"), false, false);
        p.C(0, -0.05f, 0.2f, H("#59646e"), false, false);
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.Tau / 6 + 0.3f;
            p.C(Mathf.Cos(a) * 0.13f, -0.05f + Mathf.Sin(a) * 0.13f, 0.042f, H("#d9dee3"), false, false);
            p.C(Mathf.Cos(a) * 0.13f, -0.05f + Mathf.Sin(a) * 0.13f, 0.024f, i % 2 == 0 ? H("#c62828") : H("#fbc02d"), false, false);
        }
        p.Ball(0, -0.05f, 0.045f, Steel);
        p.Arc(0, -0.05f, 0.255f, 200, 290, new Color(1, 1, 1, 0.6f), 0.02f);
        p.R(-0.3f, 0.26f, 0.6f, 0.1f, 0.02f, H("#3a4048"), 0, false);
        p.R(-0.26f, 0.28f, 0.2f, 0.06f, 0.005f, H("#0d2233"), 0, false);
        p.Text("3000", -0.16f, 0.31f, 0.05f, H("#ff7043"));
        p.Ball(0.2f, 0.31f, 0.03f, H("#cfd6dd"));
        p.C(0.08f, 0.31f, 0.018f, H("#43a047"), false, false);
    }

    private static void LabStool(Painter p, float x, float y)
    {
        Wheel5(p, x, y, 0.2f);
        p.C(x, y, 0.17f, H("#2f353d"), true);
        p.C(x - 0.03f, y - 0.04f, 0.1f, new Color(1, 1, 1, 0.1f), false, false);
    }

    private static void LabBench(Painter p, float w)
    {
        const float d = 0.72f;
        float y = -0.45f;
        p.Shadow(-w / 2 + 0.04f, y, w - 0.08f, d, 0.03f, 7);
        p.G(-w / 2 + 0.04f, y, w - 0.08f, d, 0.03f, H("#f7f9fa"), H("#e1e6ea"));
        p.G(-w / 2 + 0.04f, y, w - 0.08f, 0.07f, 0.02f, H("#c6ced5"), H("#a9b2bb"), false, 0, false);
        // Microscope.
        p.G(-w / 2 + 0.14f, y + 0.2f, 0.3f, 0.4f, 0.05f, H("#eef1f4"), H("#c9d0d7"), false, 3);
        p.G(-w / 2 + 0.2f, y + 0.26f, 0.18f, 0.18f, 0.02f, H("#2a2f36"), H("#15181c"), false, 0, false);
        p.C(-w / 2 + 0.29f, y + 0.35f, 0.04f, new Color(0.9f, 0.97f, 1f, 1f), false, false);
        Tube(p, -w / 2 + 0.29f, y + 0.44f, -w / 2 + 0.29f, y + 0.58f, 0.07f, H("#d9dee3"));
        p.C(-w / 2 + 0.25f, y + 0.6f, 0.03f, Ink);
        p.C(-w / 2 + 0.33f, y + 0.6f, 0.03f, Ink);
        // Rack of blood tubes, slides, pipette and sharps bin.
        p.G(-0.3f, y + 0.16f, 0.42f, 0.16f, 0.02f, H("#5aa9e6"), H("#2f7fc4"), false, 2);
        Color[] caps = { H("#c62828"), H("#7e57c2"), H("#fbc02d"), H("#43a047"), H("#c62828"), H("#8d6e63") };
        for (int i = 0; i < 12; i++)
        {
            float tx = -0.265f + (i % 6) * 0.07f, ty = y + 0.2f + (i / 6) * 0.075f;
            p.C(tx, ty, 0.026f, caps[(i * 5 + i / 6) % caps.Length], false, false);
            p.C(tx - 0.008f, ty - 0.008f, 0.009f, new Color(1, 1, 1, 0.5f), false, false);
        }
        for (int i = 0; i < 3; i++) p.R(-0.26f + i * 0.09f, y + 0.42f, 0.075f, 0.2f, 0.004f, new Color(0.86f, 0.94f, 0.99f, 0.95f), i == 0 ? 1 : 0);
        for (int i = 0; i < 3; i++) p.C(-0.222f + i * 0.09f, y + 0.5f, 0.018f, H("#d35c8f"), false, false);
        p.L(0.08f, y + 0.4f, 0.3f, y + 0.6f, H("#e9edf0"), 0.022f);
        p.L(0.08f, y + 0.4f, 0.14f, y + 0.455f, H("#3f85d6"), 0.03f);
        Computer(p, w / 2 - 0.42f, y + 0.36f, H("#7fc4ff"));
        SharpsBin(p, w / 2 - 0.13f, y + 0.18f, 0.8f);
        LabStool(p, 0.1f, 0.47f);
    }

    private static void PhlebotomyChair(Painter p)
    {
        var c = H("#4a6d8c");
        p.Shadow(-0.3f, -0.42f, 0.6f, 0.84f, 0.1f, 6);
        p.G(-0.3f, -0.3f, 0.6f, 0.72f, 0.1f, Painter.Lt(c, 0.25f), c);
        p.G(-0.24f, -0.2f, 0.48f, 0.54f, 0.08f, Painter.Lt(c, 0.36f), Painter.Lt(c, 0.12f), false, 0, false);
        p.G(-0.31f, -0.44f, 0.62f, 0.2f, 0.08f, Painter.Lt(c, 0.12f), Painter.Dk(c, 0.2f));
        // Wide padded arm rests that swing round to support the arm, and the sample tray.
        foreach (float s in new[] { -1f, 1f })
        {
            Tube(p, s * 0.33f, -0.2f, s * 0.33f, 0.1f, 0.03f, Steel);
            p.G(s * 0.4f - 0.085f, -0.16f, 0.17f, 0.5f, 0.06f, H("#f4f6f8"), H("#d6dce2"), false, 3);
        }
        p.G(0.33f, 0.26f, 0.14f, 0.1f, 0.01f, H("#7fc4ff"), H("#4a9be0"), false, 1);
        for (int i = 0; i < 3; i++) p.C(0.36f + i * 0.04f, 0.31f, 0.013f, i == 1 ? H("#7e57c2") : H("#c62828"), false, false);
    }

    /// <summary>A treatment recliner: winged back, deep seat, raised leg rest and padded arms.</summary>
    private static void Recliner(Painter p, Color c)
    {
        p.Shadow(-0.34f, -0.44f, 0.68f, 0.9f, 0.1f, 7);
        p.G(-0.26f, 0.2f, 0.52f, 0.27f, 0.07f, Painter.Lt(c, 0.2f), Painter.Dk(c, 0.05f));
        p.G(-0.3f, -0.3f, 0.6f, 0.54f, 0.08f, Painter.Lt(c, 0.22f), c);
        p.G(-0.24f, -0.2f, 0.48f, 0.4f, 0.07f, Painter.Lt(c, 0.34f), Painter.Lt(c, 0.12f), false, 0, false);
        p.L(-0.22f, 0.0f, 0.22f, 0.0f, new Color(0, 0, 0, 0.1f), 0.012f);
        p.G(-0.33f, -0.45f, 0.66f, 0.22f, 0.09f, Painter.Lt(c, 0.1f), Painter.Dk(c, 0.22f));
        p.G(-0.16f, -0.41f, 0.32f, 0.13f, 0.06f, Painter.Lt(c, 0.5f), Painter.Lt(c, 0.3f), false, 0, false);
        foreach (float s in new[] { -1f, 1f })
            p.G(s * 0.34f - 0.06f, -0.24f, 0.12f, 0.48f, 0.05f, Painter.Lt(c, 0.05f), Painter.Dk(c, 0.25f), false, 2);
    }

    private static void Nebuliser(Painter p)
    {
        p.G(0.26f, -0.42f, 0.2f, 0.17f, 0.03f, H("#eef3f4"), H("#c9d6d8"), false, 2);
        p.C(0.31f, -0.335f, 0.022f, H("#43a047"), false, false);
        p.L(0.3f, -0.26f, 0.12f, -0.16f, new Color(0.7f, 0.9f, 0.88f, 0.95f), 0.014f);
        p.E(0.08f, -0.14f, 0.075f, 0.06f, new Color(0.62f, 0.88f, 0.84f, 0.85f), true);
        p.C(0.08f, -0.14f, 0.025f, H("#3d9a8f"), false, false);
    }
}
