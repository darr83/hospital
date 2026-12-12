using System;
using System.Collections.Generic;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>
/// Furniture in the approved "Realistic Detailed" style, ported from the art mockups. Each item is drawn in
/// metres around the centre of its unrotated footprint, then turned with the item. Items without their own
/// drawing get a neat shadowed block in their data colour.
/// </summary>
public static class FurnitureArt
{
    private static Color H(string hex) => new(hex);

    public static void Draw(Painter p, FurnitureDefinition def, FurnitureInstance f)
    {
        var (fw, fh) = FurnitureGeometry.Size(def, f.Rotation);
        float cx = f.X + fw / 2f, cy = f.Y + fh / 2f;
        float w = def.Width, h = def.Height;
        p.At(cx, cy, 90 * (f.Rotation & 3), () =>
        {
            switch (def.Id)
            {
                case "trolley_bed": Bed(p, w, h, H("#cfe0f0"), H("#6d7b8c")); break;
                case "resus_bed": Bed(p, w, h, H("#f3d6d4"), H("#7b3b3b")); WallGases(p, 0, -h / 2 - 0.02f, 0.8f); break;
                case "exam_couch": Couch(p, h); break;
                case "handover_trolley": Stretcher(p, h); break;
                case "triage_desk": Desk(p, w, h, true); Chair(p, 0, h / 2 + 0.3f, 180, H("#2f6db3"), arms: false); break;
                case "reception_desk": Reception(p, w, h); break;
                case "office_desk": Desk(p, w, h, false); Papers(p, w / 2 - 0.3f, 0.05f, 8); break;
                case "lab_bench": LabBench(p, w, h); break;
                case "waiting_chair": Chair(p, 0, 0, 0, H("#2f6db3")); break;
                case "sofa": Sofa(p, w, h); break;
                case "phlebotomy_chair": PhlebChair(p, w, h); break;
                case "patient_monitor": Vitals(p, 0, 0); break;
                case "obs_machine": Vitals(p, 0, 0); p.R(-0.12f, 0.18f, 0.24f, 0.12f, 0.03f, H("#3c8fd6")); break;
                case "ecg_machine": Ecg(p); break;
                case "defibrillator": CrashTrolley(p); break;
                case "oxygen_supply": Oxygen(p); break;
                case "sample_fridge": Fridge(p, w, h); break;
                case "blood_analyser": Analyser(p); break;
                case "centrifuge": Centrifuge(p); break;
                case "filing_cabinet": Cabinet(p, w, h, H("#8a96a3")); break;
                case "lockers": Lockers(p, w, h); break;
                case "plant": Plant(p, 0.36f); break;
                case "hand_sink": Sink(p); break;
                case "supply_trolley": Trolley(p, 0.7f, 0.5f, H("#e5eaef")); break;
                case "medicine_cabinet": MedCabinet(p, w, h); break;
                case "toilet": Toilet(p); break;
                case "ward_bed": Bed(p, w, h, H("#5fa8d3"), H("#8a9aaa")); break;
                case "bedside_locker": Locker(p); break;
                case "visitor_chair": Chair(p, 0, 0, 0, H("#7d9fb5")); break;
                case "nurses_station": NursesStation(p, w, h); break;
                case "medicine_trolley": MedTrolley(p); break;
                case "shower": Shower(p); break;
                case "xray_table": XrayTable(p, w, h); break;
                case "lead_screen": LeadScreen(p); break;
                case "ct_scanner": Scanner(p, w, h, 0.62f, H("#eef1f4"), H("#5c6bc0")); break;
                case "mri_scanner": Scanner(p, w, h, 0.95f, H("#e8eef6"), H("#1e88e5")); break;
                case "scanner_console": Console(p, w, h); break;
                case "ultrasound_couch": UltrasoundCouch(p, w, h); break;
                case "reporting_workstation": Reporting(p, w, h); break;
                case "dispensing_bench": DispensingBench(p, w, h); break;
                case "medicine_shelves": Shelves(p, w, h); break;
                case "collection_counter": CollectionCounter(p, w, h); break;
                case "cafe_counter": CafeCounter(p, w, h); break;
                case "cafe_table": CafeTable(p); break;
                case "vending_machine": Vending(p); break;
                case "kitchenette": Kitchenette(p, w, h); break;
                case "coffee_table": CoffeeTable(p); break;
                case "water_cooler": WaterCooler(p); break;
                case "operating_table": OperatingTable(p, h); break;
                case "anaesthetic_machine": AnaestheticMachine(p); break;
                case "instrument_trolley": InstrumentTrolley(p); break;
                case "scrub_sink": ScrubSink(p, w); break;
                case "theatre_trolley": Bed(p, w, h, H("#4db6ac"), H("#5d6d7a")); break;
                case "recovery_trolley": Bed(p, w, h, H("#80cbc4"), H("#5d6d7a")); Vitals(p, 0.3f, -h / 2 + 0.25f); break;
                case "icu_bed": Bed(p, w, h, H("#f48fb1"), H("#6a4b5c")); WallGases(p, 0, -h / 2 - 0.02f, 0.8f); break;
                case "hdu_bed": Bed(p, w, h, H("#ce93d8"), H("#5f4b6a")); WallGases(p, 0, -h / 2 - 0.02f, 0.8f); break;
                case "ventilator": Ventilator(p); break;
                case "procedure_couch": Couch(p, h); p.R(-0.45f, 0.1f, 0.12f, 0.5f, 0.03f, H("#b0bec5")); break;
                case "recliner": Recliner(p); break;
                case "clinic_desk": Desk(p, w, h, true); Chair(p, 0.5f, h / 2 + 0.3f, 180, H("#2f6db3"), arms: false); break;
                case "plaster_trolley": Trolley(p, 0.8f, 0.7f, H("#eceff1")); p.R(-0.25f, -0.2f, 0.5f, 0.14f, 0.05f, Colors.White); p.R(-0.25f, 0.0f, 0.5f, 0.14f, 0.05f, H("#bbdefb")); break;
                case "cath_table": CathTable(p, h); break;
                case "c_arm": CArm(p); break;
                case "eeg_machine": Cart(p, H("#e1d5f0"), H("#6a1b9a"), true); break;
                case "emg_machine": Cart(p, H("#e3e8ef"), H("#4527a0"), false); break;
                case "body_box": BodyBox(p, w, h); break;
                case "sleep_bed": Bed(p, w, h, H("#7986cb"), H("#3f4a6b")); Vitals(p, 0.3f, -h / 2 + 0.25f); p.C(-0.25f, -h / 2 + 0.25f, 0.08f, H("#263238")); break;
                case "nebuliser_chair": Recliner(p); p.C(0.32f, -0.3f, 0.09f, H("#80cbc4")); p.L(0.32f, -0.3f, 0.1f, -0.15f, H("#b2dfdb"), 0.03f); break;
                case "parallel_bars": ParallelBars(p, w, h); break;
                case "physio_plinth": Couch(p, h); p.R(-0.28f, -0.1f, 0.56f, 0.1f, 0.02f, H("#ef6c00"), 0, false); break;
                case "body_fridge": BodyFridge(p, w, h); break;
                case "audiometry_booth": AudioBooth(p, w, h); break;
                case "audiometer": Cart(p, H("#e3f2fd"), H("#1565c0"), false); break;
                case "colposcopy_chair": Couch(p, h); p.R(-0.3f, h / 2 - 0.45f, 0.6f, 0.3f, 0.05f, H("#f48fb1"), 0, false); break;
                case "colposcope": Cart(p, H("#fce4ec"), H("#ad1457"), false); p.L(0.0f, 0.0f, -0.35f, 0.4f, H("#78909c"), 0.04f); break;
                case "endoscopy_trolley": Bed(p, w, h, H("#ffe082"), H("#6d5a1e")); break;
                case "endoscopy_stack": Cart(p, H("#eceff1"), H("#8d6e00"), false); p.L(0.2f, 0.25f, 0.45f, 0.45f, H("#263238"), 0.03f); break;
                case "chemo_chair": Recliner(p); p.L(0.38f, -0.42f, 0.38f, 0.1f, H("#b0bec5"), 0.03f); p.R(0.3f, -0.48f, 0.16f, 0.12f, 0.03f, H("#d1c4e9")); break;
                case "infusion_pump": Cart(p, H("#ede7f6"), H("#4527a0"), false); break;
                case "delivery_bed": Bed(p, w, h, H("#f8bbd0"), H("#8e4a64")); p.R(-0.36f, h / 2 - 0.42f, 0.72f, 0.1f, 0.04f, H("#ad1457"), 0, false); break;
                case "ctg_monitor": Cart(p, H("#fce4ec"), H("#d81b60"), true); p.L(-0.2f, 0.28f, 0.2f, 0.28f, H("#f5f5f5"), 0.08f); p.L(-0.18f, 0.28f, -0.08f, 0.24f, H("#d81b60"), 0.015f); p.L(-0.08f, 0.24f, 0.04f, 0.31f, H("#d81b60"), 0.015f); p.L(0.04f, 0.31f, 0.18f, 0.27f, H("#d81b60"), 0.015f); break;
                case "resuscitaire": Resuscitaire(p); break;
                case "baby_cot": BabyCot(p); break;
                case "incubator": Incubator(p); break;
                case "toy_box": ToyBox(p); break;
                default: Generic(p, def, w, h); break;
            }
            if (f.Quality == "advanced") p.C(-w / 2 + 0.12f, -h / 2 + 0.12f, 0.06f, H("#ffd54a"));
            else if (f.Quality == "basic") p.C(-w / 2 + 0.12f, -h / 2 + 0.12f, 0.06f, H("#a0622d"));
        });
    }

    private static void BabyCot(Painter p)
    {
        // A clear plastic cot on a trolley stand, with a little mattress and a sheet.
        p.R(-0.3f, -0.4f, 0.6f, 0.8f, 0.08f, H("#cfd8dc"), 5);
        p.R(-0.26f, -0.34f, 0.52f, 0.68f, 0.12f, new Color(0.86f, 0.95f, 1f, 0.9f));
        p.R(-0.21f, -0.28f, 0.42f, 0.56f, 0.1f, Colors.White, 0, false);
        p.R(-0.21f, 0.02f, 0.42f, 0.26f, 0.08f, H("#f3e5f5"), 0, false);
    }

    private static void Incubator(Painter p)
    {
        // Base unit, then the clear hood with round hand ports either side.
        p.R(-0.42f, -0.4f, 0.84f, 0.8f, 0.08f, H("#80cbc4"), 6);
        p.R(-0.36f, -0.32f, 0.72f, 0.62f, 0.16f, new Color(0.85f, 0.97f, 0.97f, 0.85f));
        p.R(-0.26f, -0.22f, 0.52f, 0.44f, 0.08f, Colors.White, 0, false);
        foreach (float x in new[] { -0.36f, 0.36f })
        {
            p.C(x, -0.1f, 0.07f, H("#4db6ac"));
            p.C(x, 0.12f, 0.07f, H("#4db6ac"));
        }
        p.R(-0.18f, 0.3f, 0.36f, 0.08f, 0.02f, H("#263238"), 0, false);
        p.C(0.12f, 0.34f, 0.02f, H("#66bb6a"), false, false);
    }

    private static void Resuscitaire(Painter p)
    {
        // An open warming cot with the radiant heater arm above it.
        p.R(-0.4f, -0.38f, 0.8f, 0.76f, 0.06f, H("#eceff1"), 5);
        p.R(-0.32f, -0.2f, 0.64f, 0.5f, 0.06f, Colors.White);
        p.R(-0.4f, -0.4f, 0.8f, 0.16f, 0.04f, H("#ffb74d"));
        p.R(-0.3f, -0.37f, 0.6f, 0.08f, 0.02f, H("#ff7043"), 0, false);
        p.C(0.28f, 0.26f, 0.05f, H("#90a4ae"));
    }

    private static void ToyBox(Painter p)
    {
        p.R(-0.4f, -0.3f, 0.8f, 0.6f, 0.06f, H("#ffb300"), 5);
        p.R(-0.34f, -0.24f, 0.68f, 0.48f, 0.04f, H("#ffe082"), 0, false);
        p.R(-0.26f, -0.16f, 0.16f, 0.16f, 0.02f, H("#e53935"));
        p.R(-0.04f, -0.1f, 0.16f, 0.16f, 0.02f, H("#1e88e5"));
        p.C(0.2f, 0.05f, 0.08f, H("#43a047"));
        p.R(-0.2f, 0.06f, 0.14f, 0.14f, 0.02f, H("#8e24aa"));
    }

    private static void CathTable(Painter p, float h)
    {
        float l = Math.Min(2.2f, h - 0.05f);
        p.R(-0.18f, -0.15f, 0.36f, 0.3f, 0.04f, H("#78909c"), 6);
        p.R(-0.32f, -l / 2, 0.64f, l, 0.08f, H("#cfd8dc"), 6);
        p.R(-0.28f, -l / 2 + 0.05f, 0.56f, l - 0.1f, 0.07f, H("#eceff1"));
        p.R(-0.2f, -l / 2 + 0.1f, 0.4f, 0.26f, 0.08f, Colors.White);
        p.R(-0.28f, -0.1f, 0.56f, 0.5f, 0.04f, H("#90caf9"), 0, false);
    }

    private static void CArm(Painter p)
    {
        p.R(-0.3f, -0.3f, 0.6f, 0.6f, 0.12f, H("#eceff1"), 6);
        p.L(-0.38f, 0.0f, 0.0f, -0.42f, H("#b0bec5"), 0.12f);
        p.L(0.0f, -0.42f, 0.38f, 0.0f, H("#b0bec5"), 0.12f);
        p.C(-0.38f, 0.0f, 0.12f, H("#546e7a"));
        p.C(0.38f, 0.0f, 0.1f, H("#c62828"));
    }

    private static void Cart(Painter p, Color body, Color accent, bool leads)
    {
        p.R(-0.3f, -0.28f, 0.6f, 0.56f, 0.06f, body, 5);
        p.R(-0.22f, -0.22f, 0.44f, 0.24f, 0.03f, H("#263238"));
        p.L(-0.18f, -0.1f, 0.18f, -0.12f, accent, 0.025f);
        p.L(-0.18f, -0.05f, 0.18f, -0.08f, Painter.Lt(accent, 0.35f), 0.02f);
        if (leads) for (int i = 0; i < 4; i++) p.L(-0.15f + i * 0.1f, 0.28f, -0.2f + i * 0.13f, 0.42f, accent, 0.015f);
        else p.C(0.14f, 0.15f, 0.06f, accent);
    }

    private static void BodyBox(Painter p, float w, float h)
    {
        p.R(-w / 2 + 0.1f, -h / 2 + 0.1f, w - 0.2f, h - 0.2f, 0.12f, new Color(0.7f, 0.85f, 0.9f, 0.55f), 6);
        p.R(-w / 2 + 0.1f, -h / 2 + 0.1f, w - 0.2f, h - 0.2f, 0.12f, H("#00897b"), 0, true);
        Chair(p, 0, 0.1f, 180, H("#26a69a"));
        p.R(w / 2 - 0.5f, -h / 2 + 0.2f, 0.3f, 0.4f, 0.04f, H("#37474f"));
    }

    private static void AudioBooth(Painter p, float w, float h)
    {
        p.R(-w / 2 + 0.06f, -h / 2 + 0.06f, w - 0.12f, h - 0.12f, 0.08f, H("#90a4ae"), 6);
        p.R(-w / 2 + 0.16f, -h / 2 + 0.16f, w - 0.32f, h - 0.32f, 0.05f, H("#cfd8dc"));
        for (float x = -w / 2 + 0.25f; x < w / 2 - 0.2f; x += 0.2f)
            for (float y = -h / 2 + 0.25f; y < h / 2 - 0.4f; y += 0.2f) p.C(x, y, 0.03f, H("#b0bec5"), false, false);
        Chair(p, 0, 0.15f, 0, H("#1565c0"), false);
        p.R(-0.35f, h / 2 - 0.12f, 0.7f, 0.08f, 0.02f, H("#e3f2fd"));
    }

    private static void ParallelBars(Painter p, float w, float h)
    {
        p.R(-w / 2 + 0.1f, -h / 2 + 0.05f, w - 0.2f, h - 0.1f, 0.04f, H("#90a4ae"), 4);
        p.L(-w / 2 + 0.12f, -h / 2 + 0.1f, -w / 2 + 0.12f, h / 2 - 0.1f, H("#cfd8dc"), 0.06f);
        p.L(w / 2 - 0.12f, -h / 2 + 0.1f, w / 2 - 0.12f, h / 2 - 0.1f, H("#cfd8dc"), 0.06f);
        for (float y = -h / 2 + 0.3f; y < h / 2; y += 0.8f) p.L(-w / 2 + 0.12f, y, w / 2 - 0.12f, y, H("#ef6c00"), 0.03f);
    }

    private static void BodyFridge(Painter p, float w, float h)
    {
        p.R(-w / 2 + 0.04f, -h / 2 + 0.06f, w - 0.08f, h - 0.12f, 0.04f, H("#b0bec5"), 6);
        p.R(-w / 2 + 0.08f, -h / 2 + 0.1f, w - 0.16f, h - 0.2f, 0.03f, H("#dfe5e8"));
        for (int i = 0; i < 3; i++)
        {
            float x = -w / 2 + 0.12f + i * (w - 0.24f) / 3f;
            p.R(x + 0.02f, -h / 2 + 0.14f, (w - 0.24f) / 3f - 0.04f, h - 0.28f, 0.02f, H("#eceff1"));
            p.R(x + (w - 0.24f) / 6f - 0.06f, h / 2 - 0.26f, 0.12f, 0.04f, 0.01f, H("#455a64"));
        }
    }

    private static void Generic(Painter p, FurnitureDefinition def, float w, float h)
    {
        var c = new Color(def.Color);
        p.R(-w / 2 + 0.08f, -h / 2 + 0.08f, w - 0.16f, h - 0.16f, 0.06f, c, 6);
        p.R(-w / 2 + 0.14f, -h / 2 + 0.14f, w - 0.28f, h - 0.28f, 0.04f, Painter.Lt(c, 0.25f), 0, false);
        if (def.Label != "") p.Text(def.Label, 0, 0, 0.26f, c.Luminance > 0.55f ? new Color(0, 0, 0, 0.75f) : Colors.White);
    }

    public static void Bed(Painter p, float w, float h, Color blanket, Color ends)
    {
        float bw = Math.Min(0.95f, w - 0.05f), l = Math.Min(2.1f, h - 0.04f);
        p.R(-bw / 2, -l / 2, bw, l, 0.08f, H("#c9ced5"), 8);
        p.R(-bw / 2 - 0.02f, -l / 2 - 0.02f, bw + 0.04f, 0.13f, 0.05f, ends);
        p.R(-bw / 2 - 0.02f, l / 2 - 0.11f, bw + 0.04f, 0.13f, 0.05f, ends);
        p.R(-bw / 2 - 0.03f, -l / 2 + 0.2f, 0.05f, 0.75f, 0.02f, H("#a2abb6"));
        p.R(bw / 2 - 0.02f, -l / 2 + 0.2f, 0.05f, 0.75f, 0.02f, H("#a2abb6"));
        p.R(-bw / 2 + 0.07f, -l / 2 + 0.12f, bw - 0.14f, l - 0.25f, 0.07f, H("#f4f6f8"));
        p.R(-0.31f, -l / 2 + 0.17f, 0.62f, 0.3f, 0.1f, Colors.White);
        p.R(-bw / 2 + 0.1f, l / 2 - 0.62f, bw - 0.2f, 0.4f, 0.05f, blanket);
        p.R(bw / 2 - 0.12f, -0.1f, 0.07f, 0.16f, 0.02f, H("#e9edf1"));
    }

    private static void Couch(Painter p, float h)
    {
        float l = Math.Min(1.9f, h - 0.08f);
        p.R(-0.35f, -l / 2, 0.7f, l, 0.06f, H("#8a96a3"), 6);
        p.R(-0.32f, -l / 2 + 0.03f, 0.64f, l - 0.06f, 0.06f, H("#2f6f8f"));
        p.R(-0.32f, -l / 2 + 0.03f, 0.64f, 0.5f, 0.06f, H("#367b9e"));
        p.R(-0.24f, -l / 2 + 0.55f, 0.48f, l - 0.7f, 0.02f, new Color(1, 1, 1, 0.92f), 0, false);
    }

    private static void Stretcher(Painter p, float h)
    {
        float l = Math.Min(2f, h - 0.05f);
        p.R(-0.32f, -l / 2, 0.64f, l, 0.08f, H("#2a2f36"), 6);
        p.R(-0.27f, -l / 2 + 0.05f, 0.54f, l - 0.1f, 0.08f, H("#f6c40e"));
        p.R(-0.24f, -l / 2 + 0.1f, 0.48f, l - 0.2f, 0.07f, H("#f4f6f8"));
        p.R(-0.2f, -l / 2 + 0.12f, 0.4f, 0.26f, 0.08f, Colors.White);
    }

    public static void Chair(Painter p, float x, float y, float rot, Color c, bool arms = true)
    {
        p.At(x, y, rot, () =>
        {
            p.R(-0.25f, -0.24f, 0.5f, 0.48f, 0.07f, c, 4);
            p.R(-0.26f, -0.3f, 0.52f, 0.12f, 0.05f, Painter.Dk(c, 0.22f));
            if (!arms) return;
            p.R(-0.3f, -0.24f, 0.06f, 0.44f, 0.03f, H("#9aa4ae"));
            p.R(0.24f, -0.24f, 0.06f, 0.44f, 0.03f, H("#9aa4ae"));
        });
    }

    private static void Sofa(Painter p, float w, float h)
    {
        var c = H("#6d5a9e");
        p.R(-w / 2 + 0.05f, -h / 2 + 0.08f, w - 0.1f, h - 0.16f, 0.1f, c, 6);
        p.R(-w / 2 + 0.05f, -h / 2 + 0.08f, w - 0.1f, 0.2f, 0.08f, Painter.Dk(c, 0.2f));
        int seats = Math.Max(1, (int)Math.Round(w));
        float sw = (w - 0.3f) / seats;
        for (int i = 0; i < seats; i++)
            p.R(-w / 2 + 0.15f + i * sw + 0.02f, -h / 2 + 0.3f, sw - 0.04f, h - 0.5f, 0.06f, Painter.Lt(c, 0.12f));
    }

    private static void Desk(Painter p, float w, float h, bool staffAtTop)
    {
        float dw = w - 0.1f, dh = Math.Min(0.8f, h - 0.1f);
        p.R(-dw / 2, -dh / 2, dw, dh, 0.03f, H("#cdb592"), 5);
        for (float i = -dh / 2 + 0.06f; i < dh / 2; i += 0.07f) p.L(-dw / 2 + 0.02f, i, dw / 2 - 0.02f, i + 0.01f, new Color(0.43f, 0.31f, 0.16f, 0.12f), 0.01f);
        p.At(-dw / 4, 0, staffAtTop ? 180 : 0, () => Workstation(p));
        if (staffAtTop) Chair(p, -dw / 4, -dh / 2 - 0.28f, 0, H("#30353d"), false);
        else Chair(p, -dw / 4, dh / 2 + 0.28f, 180, H("#30353d"), false);
        Papers(p, dw / 4, 0, -6);
    }

    private static void Workstation(Painter p)
    {
        p.R(-0.26f, -0.15f, 0.52f, 0.05f, 0.01f, H("#23272e"));
        p.R(-0.06f, -0.1f, 0.12f, 0.08f, 0.02f, H("#4a505a"));
        p.R(-0.24f, -0.1f, 0.48f, 0.2f, 0, new Color(0.47f, 0.75f, 1f, 0.22f), 0, false);
        p.R(-0.2f, 0.09f, 0.4f, 0.12f, 0.01f, H("#3a3f47"));
        p.R(0.25f, 0.1f, 0.06f, 0.09f, 0.03f, H("#3a3f47"));
    }

    private static void Papers(Painter p, float x, float y, float rot) =>
        p.At(x, y, rot, () =>
        {
            p.R(-0.105f, -0.15f, 0.21f, 0.297f, 0.005f, Colors.White, 2);
            for (int i = 0; i < 6; i++) p.R(-0.08f, -0.12f + i * 0.04f, 0.12f + (i % 3) * 0.02f, 0.008f, 0, H("#b8c0c8"), 0, false);
        });

    private static void Reception(Painter p, float w, float h)
    {
        float dh = Math.Min(0.7f, h - 0.1f);
        p.R(-w / 2 + 0.05f, -dh / 2, w - 0.1f, dh, 0.04f, H("#d2bc98"), 6);
        p.R(-w / 2 + 0.05f, dh / 2 - 0.12f, w - 0.1f, 0.12f, 0.02f, H("#005eb8"));
        p.R(-w / 2 + 0.05f, dh / 2 - 0.15f, w - 0.1f, 0.03f, 0, Colors.White, 0, false);
        p.At(-w / 4, -0.05f, 180, () => Workstation(p));
        Papers(p, w / 4, -0.05f, 4);
        p.R(w / 4 + 0.2f, -0.15f, 0.18f, 0.14f, 0.03f, H("#2e333a"));
    }

    private static void LabBench(Painter p, float w, float h)
    {
        float dh = Math.Min(0.75f, h - 0.1f);
        p.R(-w / 2 + 0.05f, -dh / 2, w - 0.1f, dh, 0.03f, H("#e9edf0"), 6);
        p.R(-w / 2 + 0.05f, -dh / 2, w - 0.1f, 0.06f, 0.02f, H("#b5bec7"));
        for (int i = 0; i < 4; i++) p.C(-w / 2 + 0.35f + i * 0.12f, 0.05f, 0.04f, i % 2 == 0 ? H("#c62828") : H("#7e57c2"));
        p.R(0.05f, -0.15f, 0.36f, 0.26f, 0.03f, H("#cfd8dc"));
        p.C(0.23f, -0.02f, 0.08f, H("#90a4ae"));
    }

    private static void PhlebChair(Painter p, float w, float h)
    {
        p.R(-0.4f, -0.55f, 0.8f, 1.1f, 0.15f, H("#4a6d8c"), 6);
        p.R(-0.32f, -0.45f, 0.64f, 0.9f, 0.12f, H("#5b84a8"));
        p.R(-0.5f, -0.2f, 0.12f, 0.6f, 0.04f, H("#e6eaee"));
        p.R(0.38f, -0.2f, 0.12f, 0.6f, 0.04f, H("#e6eaee"));
        _ = w; _ = h;
    }

    public static void Vitals(Painter p, float x, float y)
    {
        for (int i = 0; i < 5; i++)
        {
            float a = i / 5f * Mathf.Tau;
            p.L(x, y, x + Mathf.Cos(a) * 0.25f, y + Mathf.Sin(a) * 0.25f, H("#7b8590"), 0.035f);
            p.C(x + Mathf.Cos(a) * 0.25f, y + Mathf.Sin(a) * 0.25f, 0.03f, H("#2b2f35"), false, false);
        }
        p.R(x - 0.22f, y - 0.12f, 0.44f, 0.22f, 0.03f, H("#f1f3f5"), 4);
        p.R(x - 0.18f, y - 0.06f, 0.36f, 0.12f, 0.01f, H("#101418"), 0, false);
        var g = H("#3cff7a");
        float px = x - 0.17f, py = y;
        for (int i = 0; i < 16; i++)
        {
            float ny = y + (i % 6 == 2 ? -0.035f : i % 6 == 3 ? 0.02f : 0);
            p.L(px, py, x - 0.15f + i * 0.02f, ny, g, 0.008f);
            px = x - 0.15f + i * 0.02f;
            py = ny;
        }
    }

    private static void Ecg(Painter p)
    {
        p.R(-0.3f, -0.3f, 0.6f, 0.6f, 0.05f, H("#eceff1"), 5);
        p.R(-0.22f, -0.22f, 0.44f, 0.22f, 0.02f, H("#101418"), 0, false);
        for (int i = 0; i < 5; i++) p.L(-0.2f + i * 0.08f, -0.1f, -0.16f + i * 0.08f, -0.18f, H("#3cff7a"), 0.01f);
        p.R(-0.22f, 0.06f, 0.44f, 0.16f, 0.02f, Colors.White);
        for (int i = 0; i < 4; i++) p.C(-0.15f + i * 0.1f, 0.14f, 0.025f, new[] { H("#e53935"), H("#fdd835"), H("#43a047"), H("#212121") }[i], false, false);
    }

    private static void CrashTrolley(Painter p)
    {
        p.R(-0.4f, -0.3f, 0.8f, 0.6f, 0.05f, H("#d32f2f"), 6);
        p.R(-0.36f, -0.26f, 0.72f, 0.52f, 0.03f, H("#e04848"));
        p.R(-0.25f, -0.2f, 0.42f, 0.34f, 0.04f, H("#f5f5f5"));
        p.R(-0.21f, -0.16f, 0.2f, 0.12f, 0.01f, H("#1b1f24"));
        p.C(0.07f, -0.08f, 0.035f, H("#e6b800"));
        p.R(0.22f, -0.22f, 0.12f, 0.42f, 0.02f, H("#ffd54a"));
    }

    private static void Oxygen(Painter p)
    {
        p.C(0, 0, 0.2f, Colors.White, true);
        p.C(0, 0, 0.13f, H("#1b5e20"));
        p.C(0, 0, 0.05f, H("#c0c6cc"));
        WallGases(p, 0, -0.38f, 0.7f);
    }

    private static void WallGases(Painter p, float x, float y, float w)
    {
        p.R(x - w / 2, y - 0.06f, w, 0.12f, 0.02f, H("#e7ebef"), 2);
        Color[] cs = { Colors.White, H("#1b5e20"), H("#f2c400"), Colors.White, H("#1e88e5"), H("#d32f2f") };
        for (int i = 0; i < 6; i++) p.C(x - w / 2 + 0.1f + i * (w - 0.2f) / 5, y, 0.03f, cs[i], false, false);
    }

    private static void Fridge(Painter p, float w, float h)
    {
        p.R(-w / 2 + 0.1f, -h / 2 + 0.1f, w - 0.2f, h - 0.2f, 0.03f, H("#f6f7f8"), 6);
        p.R(-w / 2 + 0.15f, h / 2 - 0.24f, w - 0.3f, 0.06f, 0.02f, H("#a9b4bf"));
        p.R(-0.12f, -0.12f, 0.24f, 0.14f, 0.02f, H("#cfe8fb"));
    }

    private static void Analyser(Painter p)
    {
        p.R(-0.4f, -0.35f, 0.8f, 0.7f, 0.05f, H("#eef1f4"), 6);
        p.R(-0.32f, -0.27f, 0.36f, 0.24f, 0.02f, H("#1a2a3a"));
        p.R(-0.29f, -0.22f, 0.2f, 0.02f, 0, H("#4fd1ff"), 0, false);
        p.R(-0.29f, -0.16f, 0.26f, 0.02f, 0, H("#ffd44d"), 0, false);
        for (int i = 0; i < 6; i++) p.C(0.12f + (i % 3) * 0.08f, 0.05f + (i / 3) * 0.1f, 0.03f, H("#c62828"), false, false);
    }

    private static void Centrifuge(Painter p)
    {
        p.R(-0.32f, -0.32f, 0.64f, 0.64f, 0.08f, H("#e3e7eb"), 6);
        p.C(0, 0, 0.22f, H("#b0bec5"));
        p.C(0, 0, 0.16f, H("#78909c"));
        for (int i = 0; i < 6; i++) { float a = i / 6f * Mathf.Tau; p.C(Mathf.Cos(a) * 0.1f, Mathf.Sin(a) * 0.1f, 0.025f, H("#eceff1"), false, false); }
    }

    private static void Cabinet(Painter p, float w, float h, Color c)
    {
        p.R(-w / 2 + 0.1f, -h / 2 + 0.12f, w - 0.2f, h - 0.24f, 0.03f, c, 5);
        int drawers = 3;
        for (int i = 0; i < drawers; i++)
        {
            float y = -h / 2 + 0.18f + i * (h - 0.36f) / drawers;
            p.R(-w / 2 + 0.16f, y, w - 0.32f, (h - 0.36f) / drawers - 0.04f, 0.02f, Painter.Lt(c, 0.2f));
            p.R(-0.08f, y + 0.04f, 0.16f, 0.03f, 0.01f, H("#4a505a"), 0, false);
        }
    }

    private static void Lockers(Painter p, float w, float h)
    {
        int n = Math.Max(2, (int)Math.Round(w * 2));
        float lw = (w - 0.1f) / n;
        for (int i = 0; i < n; i++)
        {
            float x = -w / 2 + 0.05f + i * lw;
            p.R(x, -h / 2 + 0.2f, lw - 0.02f, h - 0.4f, 0.02f, H("#e8e2d6"), i == 0 ? 5 : 0);
            p.R(x + lw / 2 - 0.05f, -h / 2 + 0.3f, 0.08f, 0.03f, 0.01f, H("#8a8f98"), 0, false);
        }
    }

    public static void Plant(Painter p, float r)
    {
        p.C(0, 0, r * 0.75f, H("#7d6b5a"), true);
        Color[] leaves = { H("#3f7d3a"), H("#4f9447"), H("#5fa555"), H("#367034") };
        for (int i = 0; i < 9; i++)
        {
            float a = i / 9f * 360 + i * 17;
            int k = i;
            p.At(0, 0, a, () => p.E(r * 0.5f, 0, r * 0.55f, r * 0.17f, leaves[k % 4], false, false));
        }
        p.C(0, 0, r * 0.15f, H("#2e5e2a"), false, false);
    }

    private static void Sink(Painter p)
    {
        p.R(-0.35f, -0.25f, 0.7f, 0.5f, 0.04f, H("#e9edf1"), 5);
        p.E(0, 0.03f, 0.24f, 0.16f, H("#cfd8e0"));
        p.C(0, 0.03f, 0.03f, H("#7d8894"), false, false);
        p.R(-0.03f, -0.24f, 0.06f, 0.16f, 0.02f, H("#b0b8c1"));
        p.R(0.22f, -0.2f, 0.08f, 0.1f, 0.02f, H("#3c8fd6"));
    }

    private static void Trolley(Painter p, float w, float h, Color c)
    {
        p.R(-w / 2, -h / 2, w, h, 0.04f, c, 5);
        p.R(-w / 2 + 0.05f, -h / 2 + 0.05f, w - 0.1f, h - 0.1f, 0.02f, Painter.Lt(c, 0.3f));
        p.R(-w / 2 + 0.1f, -h / 2 + 0.1f, 0.2f, 0.14f, 0.02f, H("#90caf9"));
        p.R(-0.02f, -h / 2 + 0.1f, 0.2f, 0.14f, 0.02f, H("#a5d6a7"));
        p.R(-w / 2 + 0.1f, 0.02f, 0.35f, 0.12f, 0.02f, Colors.White);
    }

    private static void MedCabinet(Painter p, float w, float h)
    {
        p.R(-w / 2 + 0.08f, -h / 2 + 0.15f, w - 0.16f, h - 0.3f, 0.03f, H("#f2f4f6"), 5);
        p.R(-0.04f, -0.13f, 0.08f, 0.26f, 0, H("#2e7d32"), 0, false);
        p.R(-0.13f, -0.04f, 0.26f, 0.08f, 0, H("#2e7d32"), 0, false);
        p.R(w / 2 - 0.22f, -0.05f, 0.04f, 0.1f, 0.01f, H("#8a8f98"), 0, false);
    }

    // ---------------------------------------------------------------- wards

    /// <summary>A privacy curtain rail around the bed, drawn as a light dashed outline.</summary>

    // ---------------------------------------------------------------- bed spaces

    private static readonly HashSet<string> BaySpaceBeds = new() { "ward_bed", "trolley_bed", "icu_bed", "hdu_bed", "recovery_trolley" };

    /// <summary>
    /// The fittings of a bed space, drawn over the walls: curtain rails round the space (dividers drawn, the front
    /// pulled back), and for ward and trolley beds the bed-head services panel (oxygen, air, suction, sockets, call
    /// button) with a monitor on a wall arm where staff stand. Only for a bed with its head against a wall.
    /// </summary>
    public static void DrawBedSpace(Painter p, FurnitureDefinition def, FurnitureInstance f, TileRect room, int bedsInRoom)
    {
        if (!BaySpaceBeds.Contains(def.Id)) return;
        var head = FurnitureGeometry.Transform(def, f.X, f.Y, f.Rotation, 0, 0);
        var (fx, fy) = FurnitureGeometry.FootDirection(f.Rotation);
        if (room.Contains(head.X - fx, head.Y - fy)) return; // not against a wall
        var lt = FurnitureGeometry.Transform(def, f.X, f.Y, f.Rotation, -1, 0);
        var rt = FurnitureGeometry.Transform(def, f.X, f.Y, f.Rotation, 1, 0);
        bool left = room.Contains(lt.X, lt.Y), right = room.Contains(rt.X, rt.Y);
        var (fw, fh) = FurnitureGeometry.Size(def, f.Rotation);
        float h = def.Height;
        // How far the room runs from the bed head: the curtains stop short of halfway so the aisle stays open.
        int depth = 0;
        while (room.Contains(head.X + fx * depth, head.Y + fy * depth)) depth++;
        float reach = Math.Max(h + 0.15f, Math.Min(h + 0.4f, depth / 2f - 0.6f));
        p.At(f.X + fw / 2f, f.Y + fh / 2f, 90 * (f.Rotation & 3), () =>
        {
            float top = -h / 2, front = top + reach;
            if (bedsInRoom > 1)
            {
                float x0 = left ? -1.5f : -0.5f, x1 = right ? 1.5f : 0.5f;
                if (left) Curtain(p, -1.5f + 0.03f, top, -1.5f + 0.03f, front, false);
                if (right) Curtain(p, 1.5f - 0.03f, top, 1.5f - 0.03f, front, false);
                Curtain(p, x0 + 0.03f, front, x1 - 0.03f, front, true);
            }
            if (def.Id is "ward_bed" or "trolley_bed" or "recovery_trolley")
                p.At(0, top, 0, () => ServicesPanel(p, 0.95f));
            if (def.Id == "ward_bed" && right)
                p.At(1f, top, 0, () => WallMonitor(p));
        });
    }

    /// <summary>A curtain on a ceiling rail; open curtains are bunched at the ends.</summary>
    private static void Curtain(Painter p, float x1, float y1, float x2, float y2, bool open)
    {
        var a = new Vector2(x1, y1); var b = new Vector2(x2, y2);
        p.L(a.X, a.Y, b.X, b.Y, H("#8f9aa6"), 0.03f);
        var d = b - a; float len = d.Length();
        if (len < 0.01f) return;
        var u = d / len; var n = new Vector2(-u.Y, u.X);
        var c1 = H("#86bfd3"); var c2 = H("#5f9fba");
        void Fabric(float from, float to, float thick)
        {
            var pa = a + u * from; var pb = a + u * to;
            p.L(pa.X, pa.Y, pb.X, pb.Y, c1, thick);
            int folds = Math.Max(2, (int)((to - from) / 0.14f));
            for (int i = 0; i <= folds; i++)
            {
                var q = a + u * (from + (to - from) * i / folds);
                var q1 = q - n * (thick / 2); var q2 = q + n * (thick / 2);
                p.L(q1.X, q1.Y, q2.X, q2.Y, c2, 0.02f);
            }
        }
        if (open)
        {
            Fabric(0, Math.Min(0.45f, len / 2), 0.13f);
            Fabric(Math.Max(len - 0.45f, len / 2), len, 0.13f);
        }
        else Fabric(0, len, 0.08f);
    }

    /// <summary>Bed-head services on the wall (wall along y = 0, room below): oxygen flowmeter, air, suction jar, sockets, call button, and the reading light's glow.</summary>
    private static void ServicesPanel(Painter p, float len)
    {
        p.E(0, 0.55f, len * 0.45f, 0.45f, new Color(1f, 0.93f, 0.7f, 0.14f), false, false);
        p.R(-len / 2, 0.02f, len, 0.17f, 0.03f, H("#eef1f3"), 3);
        p.R(-len / 2 + 0.03f, 0.05f, len - 0.06f, 0.03f, 0.01f, H("#cfd6dc"), 0, false);
        p.C(-len / 2 + 0.2f, 0.12f, 0.065f, Colors.White);
        p.C(-len / 2 + 0.2f, 0.12f, 0.04f, H("#1b8e3a"), false, false);
        p.R(-len / 2 + 0.16f, 0.17f, 0.08f, 0.12f, 0.03f, new Color(0.75f, 0.92f, 0.8f, 0.95f));
        p.C(-len / 2 + 0.38f, 0.12f, 0.04f, H("#263238"), false, false);
        p.C(-len / 2 + 0.38f, 0.12f, 0.02f, Colors.White, false, false);
        p.C(len / 2 - 0.22f, 0.13f, 0.07f, H("#f2c400"));
        p.C(len / 2 - 0.22f, 0.13f, 0.035f, H("#fff3b0"), false, false);
        for (int i = 0; i < 3; i++) p.R(-0.18f + i * 0.13f, 0.08f, 0.09f, 0.07f, 0.01f, Colors.White);
        p.C(len / 2 - 0.42f, 0.11f, 0.03f, H("#e53935"), false, false);
    }

    /// <summary>A patient monitor on a wall arm (wall along y = 0).</summary>
    private static void WallMonitor(Painter p)
    {
        p.L(0, 0.02f, 0, 0.2f, H("#7b8590"), 0.04f);
        p.C(0, 0.04f, 0.04f, H("#9aa4ae"), false, false);
        p.R(-0.2f, 0.16f, 0.4f, 0.27f, 0.03f, H("#eef1f4"), 4);
        p.R(-0.17f, 0.19f, 0.34f, 0.19f, 0.01f, H("#0e1216"), 0, false);
        var g = H("#3cff7a");
        float px = -0.16f, py = 0.25f;
        for (int i = 0; i < 12; i++)
        {
            float ny = 0.25f + (i % 6 == 2 ? -0.04f : i % 6 == 3 ? 0.025f : 0);
            float nx = -0.16f + (i + 1) * 0.02f;
            p.L(px, py, nx, ny, g, 0.012f);
            px = nx; py = ny;
        }
        p.L(-0.16f, 0.31f, 0.0f, 0.31f, H("#4fc3f7"), 0.012f);
        p.L(-0.16f, 0.345f, 0.0f, 0.345f, H("#ffeb3b"), 0.012f);
        p.R(0.05f, 0.22f, 0.1f, 0.05f, 0.01f, g, 0, false);
        p.R(0.05f, 0.3f, 0.1f, 0.05f, 0.01f, H("#4fc3f7"), 0, false);
    }

    private static void Locker(Painter p)
    {
        p.R(-0.32f, -0.32f, 0.64f, 0.64f, 0.05f, H("#d8c3a0"), 5);
        p.R(-0.26f, -0.26f, 0.52f, 0.24f, 0.03f, H("#e9dcc2"));
        p.R(-0.08f, 0.08f, 0.16f, 0.04f, 0.01f, H("#7a6a55"), 0, false);
        p.C(0.12f, -0.14f, 0.07f, H("#90caf9")); // water jug
        p.R(-0.2f, -0.2f, 0.14f, 0.1f, 0.02f, Colors.White, 0, false); // get-well card
    }

    private static void NursesStation(Painter p, float w, float h)
    {
        var top = H("#e7edf2");
        p.R(-w / 2 + 0.06f, -h / 2 + 0.08f, w - 0.12f, h - 0.24f, 0.08f, top, 6);
        p.R(-w / 2 + 0.06f, -h / 2 + 0.08f, w - 0.12f, 0.1f, 0.05f, H("#2e86ab"));
        p.At(-w / 4, 0.02f, 180, () => Workstation(p));
        Papers(p, w / 4, 0.02f, 4);
        p.C(w / 4 + 0.22f, -0.12f, 0.06f, H("#e53935")); // call bell panel light
        Chair(p, -w / 4, h / 2 - 0.02f, 180, H("#30353d"), false);
    }

    private static void MedTrolley(Painter p)
    {
        p.R(-0.34f, -0.3f, 0.68f, 0.6f, 0.05f, H("#4f8a6b"), 5);
        p.R(-0.3f, -0.26f, 0.6f, 0.2f, 0.03f, H("#6fae8b"));
        for (int i = 0; i < 3; i++) p.R(-0.26f + i * 0.18f, 0.0f, 0.14f, 0.2f, 0.02f, H("#e8f3ec"), 0, false);
        p.R(-0.04f, -0.22f, 0.08f, 0.12f, 0.02f, H("#ffd54a"), 0, false); // lock
    }

    /// <summary>Shower tray seen from above, with the head on the wall at the top and a curtain at the front.</summary>
    private static void Shower(Painter p)
    {
        p.R(-0.44f, -0.44f, 0.88f, 0.86f, 0.06f, H("#dbe9f0"), 4);
        p.R(-0.38f, -0.38f, 0.76f, 0.74f, 0.05f, H("#eef6fa"));
        p.C(0, 0.0f, 0.06f, H("#9aa6b2"));
        p.R(-0.06f, -0.44f, 0.12f, 0.08f, 0.02f, H("#b0bec5"), 0, false);
        p.C(0, -0.32f, 0.08f, H("#cfd8dc"));
        for (float x = -0.42f; x < 0.42f; x += 0.12f) p.R(x, 0.36f, 0.08f, 0.06f, 0.02f, H("#7fb3d5"), 0, false);
    }

    // ---------------------------------------------------------------- shared facilities

    /// <summary>Cistern against the wall at the top, the bowl facing the user below.</summary>
    private static void Toilet(Painter p)
    {
        p.R(-0.4f, -0.44f, 0.8f, 0.86f, 0.03f, new Color(0.35f, 0.42f, 0.5f, 0.1f), 0, false); // cubicle floor shade
        p.R(-0.46f, -0.46f, 0.04f, 0.9f, 0.01f, H("#9aa6b2"), 0, false); // partition
        p.R(-0.22f, -0.42f, 0.44f, 0.18f, 0.04f, H("#f4f6f8"), 5);
        p.C(0, -0.33f, 0.035f, H("#b8c2cc"), false, false);
        p.E(0, 0.02f, 0.19f, 0.25f, H("#f7f9fa"), true);
        p.E(0, 0.04f, 0.12f, 0.17f, H("#cfe3ef"), false, false);
        p.R(-0.2f, -0.24f, 0.4f, 0.06f, 0.02f, H("#dfe5ea"), 0, false);
    }

    private static void CafeCounter(Painter p, float w, float h)
    {
        float dh = Math.Min(0.75f, h - 0.1f);
        p.R(-w / 2 + 0.05f, -dh / 2, w - 0.1f, dh, 0.05f, H("#7a4b2a"), 6);
        p.R(-w / 2 + 0.08f, -dh / 2 + 0.04f, w - 0.16f, dh - 0.2f, 0.04f, H("#e8dccb"));
        p.R(-w / 2 + 0.05f, dh / 2 - 0.14f, w - 0.1f, 0.14f, 0.03f, H("#c26a1b"));
        // Coffee machine, till and a cake display.
        p.R(-w / 2 + 0.2f, -dh / 2 + 0.08f, 0.55f, 0.32f, 0.04f, H("#3a3f47"));
        p.C(-w / 2 + 0.34f, -dh / 2 + 0.24f, 0.06f, H("#c0c6cd"), false, false);
        p.C(-w / 2 + 0.6f, -dh / 2 + 0.24f, 0.06f, H("#c0c6cd"), false, false);
        p.R(-0.15f, -dh / 2 + 0.1f, 0.3f, 0.22f, 0.03f, H("#2e333a"));
        p.R(-0.1f, -dh / 2 + 0.13f, 0.2f, 0.08f, 0.01f, H("#8fd18a"), 0, false);
        p.R(w / 2 - 0.95f, -dh / 2 + 0.07f, 0.7f, 0.36f, 0.06f, new Color(0.8f, 0.92f, 1f, 0.55f));
        for (int i = 0; i < 4; i++) p.C(w / 2 - 0.82f + i * 0.15f, -dh / 2 + 0.25f, 0.055f, i % 2 == 0 ? H("#c98a4b") : H("#e5b36b"), false, false);
        for (int i = 0; i < 3; i++) p.C(-0.55f + i * 0.12f, dh / 2 - 0.3f, 0.045f, Colors.White, false);
    }

    private static void CafeTable(Painter p)
    {
        var seat = H("#b5562b");
        Chair(p, -0.3f, 0, 270, seat, arms: false);
        Chair(p, 0.3f, 0, 90, seat, arms: false);
        p.C(0, 0, 0.26f, H("#d9b98d"), true);
        p.C(0, 0, 0.2f, H("#e6cba5"), false, false);
        p.C(-0.06f, -0.04f, 0.045f, Colors.White, false);
        p.C(0.08f, 0.05f, 0.045f, Colors.White, false);
    }

    /// <summary>Glass front facing the user below.</summary>
    private static void Vending(Painter p)
    {
        p.R(-0.42f, -0.4f, 0.84f, 0.72f, 0.04f, H("#c62828"), 8);
        p.R(-0.36f, -0.34f, 0.5f, 0.6f, 0.03f, new Color(0.78f, 0.9f, 1f, 0.85f));
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 3; c++)
                p.R(-0.33f + c * 0.15f, -0.31f + r * 0.14f, 0.11f, 0.09f, 0.02f, (r + c) % 3 == 0 ? H("#ffb300") : (r + c) % 3 == 1 ? H("#43a047") : H("#1e88e5"), 0, false);
        p.R(0.18f, -0.3f, 0.18f, 0.22f, 0.02f, H("#263238"));
        p.R(0.21f, -0.26f, 0.12f, 0.06f, 0.01f, H("#80deea"), 0, false);
        p.R(-0.3f, 0.27f, 0.44f, 0.06f, 0.02f, H("#3e0f0f"), 0, false);
    }

    private static void Kitchenette(Painter p, float w, float h)
    {
        float dh = Math.Min(0.65f, h - 0.1f);
        p.R(-w / 2 + 0.04f, -h / 2 + 0.05f, w - 0.08f, dh, 0.03f, H("#eceff1"), 6);
        p.R(-w / 2 + 0.04f, -h / 2 + 0.05f, w - 0.08f, 0.06f, 0.01f, H("#90a4ae"), 0, false);
        p.R(-w / 2 + 0.15f, -h / 2 + 0.16f, 0.5f, 0.34f, 0.05f, H("#cfd8dc"));
        p.E(-w / 2 + 0.4f, -h / 2 + 0.33f, 0.17f, 0.11f, H("#b0bec5"), false, false);
        p.R(-0.05f, -h / 2 + 0.14f, 0.42f, 0.3f, 0.03f, H("#37474f"));
        p.R(0.0f, -h / 2 + 0.18f, 0.28f, 0.2f, 0.02f, H("#263238"), 0, false);
        p.C(w / 2 - 0.3f, -h / 2 + 0.3f, 0.1f, H("#e53935"), false);
        p.C(w / 2 - 0.55f, -h / 2 + 0.42f, 0.05f, Colors.White, false);
        p.C(w / 2 - 0.45f, -h / 2 + 0.45f, 0.05f, H("#ffcc80"), false);
    }

    private static void CoffeeTable(Painter p)
    {
        p.R(-0.36f, -0.26f, 0.72f, 0.52f, 0.06f, H("#a1887f"), 6);
        p.R(-0.32f, -0.22f, 0.64f, 0.44f, 0.05f, H("#bcaaa4"), 0, false);
        Papers(p, -0.1f, 0, 12);
        p.C(0.17f, 0.06f, 0.06f, Colors.White, false);
    }

    private static void WaterCooler(Painter p)
    {
        p.R(-0.2f, -0.2f, 0.4f, 0.4f, 0.05f, H("#eceff1"), 5);
        p.C(0, -0.02f, 0.16f, new Color(0.56f, 0.79f, 0.98f, 0.9f));
        p.C(-0.05f, -0.07f, 0.05f, new Color(1, 1, 1, 0.6f), false, false);
        p.R(-0.1f, 0.12f, 0.08f, 0.05f, 0.01f, H("#1e88e5"), 0, false);
        p.R(0.02f, 0.12f, 0.08f, 0.05f, 0.01f, H("#e53935"), 0, false);
    }

    // ---------------------------------------------------------------- radiology and pharmacy

    private static void XrayTable(Painter p, float w, float h)
    {
        float l = h - 0.15f;
        p.R(-0.42f, -l / 2, 0.84f, l, 0.06f, H("#9aa6b2"), 6);
        p.R(-0.36f, -l / 2 + 0.05f, 0.72f, l - 0.1f, 0.05f, H("#e9eef2"));
        p.R(-0.3f, -l / 2 + 0.12f, 0.6f, 0.28f, 0.08f, Colors.White);
        // Overhead tube on its ceiling arm.
        p.R(0.12f, -0.3f, 0.5f, 0.08f, 0.02f, H("#78909c"), 0, false);
        p.R(-0.2f, -0.42f, 0.4f, 0.34f, 0.06f, H("#cfd8dc"), 4);
        p.R(-0.12f, -0.34f, 0.24f, 0.18f, 0.03f, H("#37474f"));
        p.C(0, -0.25f, 0.05f, H("#ffca28"), false, false);
    }

    private static void LeadScreen(Painter p)
    {
        p.R(-0.4f, -0.12f, 0.8f, 0.24f, 0.03f, H("#78909c"), 4);
        p.R(-0.3f, -0.08f, 0.6f, 0.12f, 0.02f, new Color(0.7f, 0.85f, 0.95f, 0.8f));
        p.C(-0.35f, 0.1f, 0.05f, H("#37474f"), false, false);
        p.C(0.35f, 0.1f, 0.05f, H("#37474f"), false, false);
    }

    /// <summary>A gantry ring at the top with the couch sliding through it.</summary>
    private static void Scanner(Painter p, float w, float h, float bore, Color body, Color trim)
    {
        float gh = Math.Min(1.3f, h * 0.45f);
        float top = -h / 2 + 0.08f;
        // Couch.
        p.R(-0.32f, top + gh * 0.4f, 0.64f, h - gh * 0.4f - 0.12f, 0.08f, H("#b0bec5"), 5);
        p.R(-0.26f, top + gh * 0.45f, 0.52f, h - gh * 0.45f - 0.2f, 0.07f, H("#f4f6f8"));
        // Gantry.
        p.R(-w / 2 + 0.06f, top, w - 0.12f, gh, 0.25f, body, 8);
        p.R(-w / 2 + 0.06f, top + gh - 0.12f, w - 0.12f, 0.12f, 0.04f, trim, 0, false);
        p.E(0, top + gh / 2, bore * 0.5f, gh * 0.32f, H("#cfd8dc"), false);
        p.E(0, top + gh / 2, bore * 0.36f, gh * 0.22f, H("#263238"), false, false);
        p.R(-w / 2 + 0.2f, top + 0.08f, 0.3f, 0.1f, 0.02f, H("#4caf50"), 0, false);
    }

    private static void Console(Painter p, float w, float h)
    {
        p.R(-w / 2 + 0.05f, -h / 2 + 0.1f, w - 0.1f, h - 0.3f, 0.04f, H("#cfd8dc"), 5);
        for (int i = 0; i < 2; i++)
        {
            float x = -w / 4 + i * w / 2;
            p.R(x - 0.3f, -h / 2 + 0.14f, 0.6f, 0.06f, 0.01f, H("#212121"));
            p.R(x - 0.26f, -h / 2 + 0.2f, 0.52f, 0.18f, 0, new Color(0.47f, 0.75f, 1f, 0.35f), 0, false);
        }
        Chair(p, 0, h / 2 - 0.1f, 180, H("#30353d"), false);
    }

    private static void UltrasoundCouch(Painter p, float w, float h)
    {
        Couch(p, h);
        p.R(0.18f, -h / 2 + 0.05f, 0.3f, 0.36f, 0.05f, H("#eceff1"), 4);
        p.R(0.22f, -h / 2 + 0.09f, 0.22f, 0.14f, 0.02f, H("#263238"));
        p.E(0.33f, -h / 2 + 0.16f, 0.07f, 0.04f, H("#90caf9"), false, false);
        p.C(0.24f, -h / 2 + 0.33f, 0.04f, H("#5c6bc0"), false, false);
    }

    private static void Reporting(Painter p, float w, float h)
    {
        p.R(-w / 2 + 0.05f, -h / 2 + 0.1f, w - 0.1f, h - 0.3f, 0.03f, H("#5d6d7e"), 5);
        for (int i = 0; i < 2; i++)
        {
            float x = -0.42f + i * 0.84f;
            p.R(x - 0.36f, -h / 2 + 0.14f, 0.72f, 0.06f, 0.01f, H("#111111"));
            p.R(x - 0.33f, -h / 2 + 0.2f, 0.66f, 0.22f, 0, new Color(0.85f, 0.88f, 0.92f, 0.5f), 0, false);
            p.E(x, -h / 2 + 0.31f, 0.1f, 0.07f, new Color(1, 1, 1, 0.65f), false, false);
        }
        Chair(p, 0, h / 2 - 0.1f, 180, H("#30353d"), false);
    }

    private static void DispensingBench(Painter p, float w, float h)
    {
        p.R(-w / 2 + 0.04f, -h / 2 + 0.08f, w - 0.08f, h - 0.3f, 0.03f, H("#eef3ee"), 5);
        p.R(-w / 2 + 0.04f, -h / 2 + 0.08f, w - 0.08f, 0.05f, 0, H("#0e8a6b"), 0, false);
        for (int i = 0; i < 5; i++)
            p.R(-w / 2 + 0.2f + i * 0.17f, -h / 2 + 0.18f, 0.12f, 0.16f, 0.02f, i % 2 == 0 ? Colors.White : H("#c8e6c9"));
        p.R(w / 2 - 0.6f, -h / 2 + 0.15f, 0.45f, 0.3f, 0.02f, H("#37474f"));
        Chair(p, 0, h / 2 - 0.05f, 180, H("#30353d"), false);
    }

    private static void Shelves(Painter p, float w, float h)
    {
        p.R(-w / 2 + 0.04f, -h / 2 + 0.06f, w - 0.08f, h - 0.4f, 0.02f, H("#cfd8dc"), 5);
        var colours = new[] { H("#ef9a9a"), H("#90caf9"), H("#fff59d"), H("#a5d6a7"), Colors.White, H("#ce93d8") };
        for (int row = 0; row < 2; row++)
            for (int i = 0; i < 9; i++)
                p.R(-w / 2 + 0.1f + i * (w - 0.2f) / 9, -h / 2 + 0.1f + row * 0.24f, (w - 0.2f) / 9 - 0.02f, 0.2f, 0.01f, colours[(i + row * 2) % colours.Length], 0, false);
    }

    private static void CollectionCounter(Painter p, float w, float h)
    {
        float dh = Math.Min(0.7f, h - 0.1f);
        p.R(-w / 2 + 0.05f, -dh / 2, w - 0.1f, dh, 0.04f, H("#d7e8d0"), 6);
        p.R(-w / 2 + 0.05f, dh / 2 - 0.12f, w - 0.1f, 0.12f, 0.02f, H("#0e8a6b"));
        p.Text("Rx", -w / 4, -0.05f, 0.22f, H("#0e8a6b"));
        p.R(0.1f, -0.2f, 0.3f, 0.22f, 0.03f, Colors.White);
        p.R(0.14f, -0.16f, 0.1f, 0.12f, 0.02f, H("#a5d6a7"), 0, false);
    }

    private static void OperatingTable(Painter p, float h)
    {
        float l = Math.Min(2f, h - 0.1f);
        p.E(0, 0, 0.5f, 0.12f, new Color(0, 0, 0, 0.08f), false, false);
        p.R(-0.12f, -0.15f, 0.24f, 0.3f, 0.04f, H("#78909c"), 6);
        p.R(-0.3f, -l / 2, 0.6f, l, 0.06f, H("#455a64"), 8);
        p.R(-0.27f, -l / 2 + 0.03f, 0.54f, l - 0.06f, 0.05f, H("#26a69a"));
        p.R(-0.27f, -l / 2 + 0.03f, 0.54f, 0.32f, 0.05f, H("#2bbbad"));
        p.R(-0.5f, -0.1f, 0.2f, 0.08f, 0.02f, H("#90a4ae"));
        p.R(0.3f, -0.1f, 0.2f, 0.08f, 0.02f, H("#90a4ae"));
        p.C(0, -l / 2 - 0.02f, 0.06f, H("#eceff1"));
    }

    private static void AnaestheticMachine(Painter p)
    {
        p.R(-0.4f, -0.38f, 0.8f, 0.76f, 0.06f, H("#e0f2f1"), 7);
        p.R(-0.34f, -0.32f, 0.68f, 0.28f, 0.03f, H("#263238"));
        p.L(-0.3f, -0.2f, -0.1f, -0.12f, H("#69f0ae"), 0.02f);
        p.L(-0.1f, -0.12f, 0.1f, -0.25f, H("#69f0ae"), 0.02f);
        p.L(0.1f, -0.25f, 0.3f, -0.16f, H("#ffd740"), 0.02f);
        p.C(-0.2f, 0.15f, 0.07f, H("#1e88e5"));
        p.C(0f, 0.15f, 0.07f, Colors.White);
        p.C(0.2f, 0.15f, 0.07f, H("#43a047"));
        p.L(0.3f, 0.3f, 0.48f, 0.5f, H("#90a4ae"), 0.03f);
    }

    private static void InstrumentTrolley(Painter p)
    {
        p.R(-0.4f, -0.3f, 0.8f, 0.6f, 0.03f, H("#cfd8dc"), 5);
        p.R(-0.36f, -0.26f, 0.72f, 0.52f, 0.02f, H("#4fc3f7"));
        for (int i = 0; i < 5; i++)
            p.L(-0.28f + i * 0.13f, -0.16f, -0.28f + i * 0.13f, 0.14f, H("#eceff1"), 0.025f);
    }

    private static void ScrubSink(Painter p, float w)
    {
        p.R(-w / 2 + 0.05f, -0.35f, w - 0.1f, 0.6f, 0.04f, H("#eceff1"), 5);
        foreach (float x in new[] { -w / 4, w / 4 })
        {
            p.E(x, 0f, 0.28f, 0.18f, H("#cfd8dc"));
            p.C(x, 0f, 0.03f, H("#78909c"), false, false);
            p.R(x - 0.03f, -0.33f, 0.06f, 0.18f, 0.02f, H("#b0bec5"));
        }
    }

    private static void Ventilator(Painter p)
    {
        p.R(-0.32f, -0.36f, 0.64f, 0.72f, 0.06f, H("#f3e5f5"), 7);
        p.R(-0.26f, -0.3f, 0.52f, 0.3f, 0.03f, H("#212121"));
        p.L(-0.22f, -0.12f, -0.08f, -0.12f, H("#4dd0e1"), 0.02f);
        p.L(-0.08f, -0.12f, -0.02f, -0.26f, H("#4dd0e1"), 0.02f);
        p.L(-0.02f, -0.26f, 0.06f, -0.12f, H("#4dd0e1"), 0.02f);
        p.L(0.06f, -0.12f, 0.22f, -0.12f, H("#4dd0e1"), 0.02f);
        p.C(0f, 0.18f, 0.1f, H("#ba68c8"));
        p.L(0.25f, 0.3f, 0.48f, 0.5f, H("#b0bec5"), 0.03f);
    }

    private static void Recliner(Painter p)
    {
        p.R(-0.34f, -0.4f, 0.68f, 0.8f, 0.1f, H("#5d7f6b"), 6);
        p.R(-0.28f, -0.36f, 0.56f, 0.24f, 0.08f, H("#7fa88d"));
        p.R(-0.26f, -0.1f, 0.52f, 0.42f, 0.06f, H("#8fb89d"));
        p.R(-0.36f, -0.2f, 0.08f, 0.5f, 0.03f, H("#4a6b57"));
        p.R(0.28f, -0.2f, 0.08f, 0.5f, 0.03f, H("#4a6b57"));
    }
}
