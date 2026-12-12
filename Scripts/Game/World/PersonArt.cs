using System;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>What a person wears, NHS uniform colours for staff and everyday clothes for patients.</summary>
public sealed record Outfit(Color Top, Color Legs, Color? Trim = null, bool Steth = false, Color? Tie = null, bool HiVis = false, bool Lanyard = false);

/// <summary>Top-down people from the approved art: shoulders, arms, head and hair, facing +y at rotation 0.</summary>
public static class PersonArt
{
    private static readonly Color[] Skin = { new("#f1c9a5"), new("#e0ac85"), new("#c68863"), new("#8d5a3b"), new("#5e3b26"), new("#f4d3b8") };
    private static readonly Color[] Hair = { new("#2a1d14"), new("#4b3020"), new("#8a5a30"), new("#c79a5a"), new("#1a1a1a"), new("#9a9a9a"), new("#d8c08a"), new("#5a2d1a") };
    private static readonly Color[] Civvy =
    {
        new("#c0392b"), new("#2e86c1"), new("#8e44ad"), new("#16a085"), new("#d35400"), new("#7f8c8d"), new("#2c3e50"),
        new("#e9c46a"), new("#e76f51"), new("#457b9d"), new("#6d597a"), new("#b5838d"), new("#3d5a80"), new("#a3b18a")
    };
    private static readonly Color[] CivvyLegs = { new("#2f3e5c"), new("#3b3b3b"), new("#5a6b7d"), new("#6b5a48") };

    private static int Hash(int id, int salt) => (int)((uint)(id * 2654435761u + salt * 40503u) >> 8);
    public static Color SkinFor(int id) => Skin[Hash(id, 1) % Skin.Length];
    public static Color HairFor(int id) => Hair[Hash(id, 2) % Hair.Length];
    public static Outfit Civilian(int id) => new(Civvy[Hash(id, 3) % Civvy.Length], CivvyLegs[Hash(id, 4) % CivvyLegs.Length]);

    public static Outfit Staff(string roleId, string gradeId) => roleId switch
    {
        "nurse" => gradeId switch
        {
            "senior_nurse" => new(new Color("#132f66"), new Color("#132f66"), Colors.White),
            "junior_nurse" => new(new Color("#7fb3e0"), new Color("#24364f"), Colors.White),
            _ => new(new Color("#1d4f9e"), new Color("#1d4f9e"), Colors.White)
        },
        "doctor" => gradeId == "consultant"
            ? new(new Color("#e9eef5"), new Color("#2c3442"), Steth: true, Tie: new Color("#2b4a7a"))
            : new(new Color("#6e1f3d"), new Color("#6e1f3d"), Steth: true),
        "porter" => new(new Color("#3a3f47"), new Color("#2a2d33"), HiVis: true),
        "receptionist" or "senior_receptionist" => new(new Color("#2b3e63"), new Color("#2c2c34"), Lanyard: true),
        "phlebotomist" => new(new Color("#5b9a8b"), new Color("#24364f"), Colors.White),
        "biomedical_scientist" => new(new Color("#f4f6f8"), new Color("#3b4a5c"), Lanyard: true),
        "cleaner" => new(new Color("#7a5aa8"), new Color("#3a3046")),
        _ => new(new Color("#4a6d8c"), new Color("#2c3442"), Lanyard: true)
    };

    /// <summary>Draws a person at (x, y) metres, facing rotDeg (0 faces down the screen).</summary>
    public static void Draw(Painter p, float x, float y, float rotDeg, Outfit o, Color skin, Color hair, bool sitting, bool gown = false, float walk = 0, float scale = 1)
    {
        p.At(x, y, rotDeg, scale, () =>
        {
            if (sitting)
            {
                p.R(-0.17f, 0.02f, 0.15f, 0.36f, 0.06f, o.Legs);
                p.R(0.02f, 0.02f, 0.15f, 0.36f, 0.06f, o.Legs);
                p.R(-0.17f, 0.33f, 0.14f, 0.1f, 0.04f, new Color("#2b2b2b"));
                p.R(0.03f, 0.33f, 0.14f, 0.1f, 0.04f, new Color("#2b2b2b"));
            }
            else if (walk != 0)
            {
                p.R(-0.14f, 0.05f * walk, 0.11f, 0.17f, 0.05f, new Color("#2b2b2b"));
                p.R(0.03f, -0.05f * walk, 0.11f, 0.17f, 0.05f, new Color("#2b2b2b"));
            }
            p.E(-0.24f, 0.02f + 0.06f * walk, 0.065f, 0.13f, o.Top);
            p.E(0.24f, 0.02f - 0.06f * walk, 0.065f, 0.13f, o.Top);
            p.C(-0.25f, 0.14f + 0.06f * walk, 0.045f, skin, false, false);
            p.C(0.25f, 0.14f - 0.06f * walk, 0.045f, skin, false, false);
            p.E(0, 0, 0.23f, 0.135f, o.Top, shadow: true);
            if (o.Trim is { } trim) p.L(-0.13f, 0.06f, 0.13f, 0.06f, trim, 0.02f);
            if (o.HiVis)
            {
                p.R(-0.2f, -0.03f, 0.4f, 0.05f, 0, new Color("#d7f20a"), 0, false);
                p.R(-0.2f, -0.015f, 0.4f, 0.02f, 0, new Color("#c8c8c8"), 0, false);
            }
            if (o.Tie is { } tie) p.R(-0.015f, 0.05f, 0.03f, 0.08f, 0, tie, 0, false);
            if (o.Steth)
            {
                p.L(-0.15f, 0.04f, 0, 0.1f, new Color("#1c1c1c"), 0.018f);
                p.L(0, 0.1f, 0.15f, 0.04f, new Color("#1c1c1c"), 0.018f);
                p.C(0.1f, 0.1f, 0.025f, new Color("#c0c6cc"), false, false);
            }
            if (o.Lanyard)
            {
                p.L(-0.09f, 0.04f, 0, 0.09f, new Color("#005eb8"), 0.018f);
                p.L(0, 0.09f, 0.09f, 0.04f, new Color("#005eb8"), 0.018f);
            }
            if (gown)
                for (float i = -0.15f; i < 0.16f; i += 0.06f) p.C(i, 0.0f, 0.012f, new Color(1, 1, 1, 0.45f), false, false);
            p.C(0, 0.02f, 0.105f, skin);
            p.C(0, -0.025f, 0.09f, hair, false, false);
        });
    }

    /// <summary>How big to draw a patient of this age: small children at about two thirds of adult size.</summary>
    public static float ScaleForAge(int age) => age >= 16 ? 1f : age >= 11 ? 0.85f : age >= 5 ? 0.74f : 0.64f;

    /// <summary>A newborn swaddled in a blanket (pink or blue), at local (x, y) metres.</summary>
    public static void Baby(Painter p, float x, float y, Color skin, bool girl)
    {
        var blanket = girl ? new Color("#f8bbd0") : new Color("#bbdefb");
        p.E(x, y + 0.03f, 0.1f, 0.15f, blanket, shadow: true);
        p.L(x - 0.08f, y + 0.02f, x + 0.08f, y + 0.08f, blanket.Darkened(0.15f), 0.015f);
        p.C(x, y - 0.1f, 0.062f, skin);
        p.C(x, y - 0.13f, 0.045f, new Color(blanket.Lightened(0.35f)), false, false);
    }

    /// <summary>A patient lying in bed: gown, head on the pillow and a blanket. Bed-local metres, head towards -y.</summary>
    public static void InBed(Painter p, float bedLength, Color skin, Color hair, Color blanket)
    {
        float top = -bedLength / 2;
        // Shoulders in a hospital gown, the head on the pillow, then the blanket over the body with the arms out on top.
        p.E(0, top + 0.57f, 0.25f, 0.12f, new Color("#a9c9e8"));
        p.C(0, top + 0.35f, 0.1f, skin);
        p.C(0, top + 0.3f, 0.085f, hair, false, false);
        p.G(-0.37f, top + 0.67f, 0.74f, bedLength - 0.85f, 0.07f, Painter.Lt(blanket, 0.25f), Painter.Dk(blanket, 0.08f));
        p.G(-0.16f, top + 0.8f, 0.32f, bedLength - 1.1f, 0.14f, new Color(1, 1, 1, 0.22f), new Color(1, 1, 1, 0.04f), false, 0, false);
        p.L(-0.37f, top + 0.775f, 0.37f, top + 0.775f, new Color(0, 0, 0, 0.14f), 0.015f);
        p.G(-0.375f, top + 0.63f, 0.75f, 0.13f, 0.04f, Colors.White, new Color("#e6ebf0"));
        p.E(-0.25f, top + 0.8f, 0.045f, 0.14f, skin, false, false);
        p.E(0.25f, top + 0.8f, 0.045f, 0.14f, skin, false, false);
    }
}
