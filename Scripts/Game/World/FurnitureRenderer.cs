using System;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>
/// The detailed furniture and equipment art. Every item is drawn in metres around the centre of its unrotated
/// footprint (w wide, h deep), with its "wall" or head end at the top, then turned with the item. Shapes are
/// shaded as if lit from the top left of the screen, whichever way the item faces. Anything without a drawing
/// here falls back to the earlier, simpler art.
/// </summary>
public static partial class FurnitureRenderer
{
    private static Color H(string hex) => new(hex);

    private static readonly Color Steel = H("#c6ccd2"), SteelDark = H("#8b949e"), SteelLight = H("#eef1f4");
    private static readonly Color Plastic = H("#f1f3f5"), PlasticShade = H("#d9dee3"), Ink = H("#23282f");
    private static readonly Color Rubber = H("#2b2f35"), Glass = new(0.72f, 0.88f, 0.96f, 0.8f);
    private static readonly Color NhsBlue = H("#005eb8"), Oak = H("#d2b78e"), OakDark = H("#b39468");
    private static readonly Color Sharps = H("#f5c518"), Clinical = H("#f28c28");

    public static void Draw(Painter p, FurnitureDefinition def, FurnitureInstance f)
    {
        var (fw, fh) = FurnitureGeometry.Size(def, f.Rotation);
        float cx = f.X + fw / 2f, cy = f.Y + fh / 2f;
        float w = def.Width, h = def.Height;
        bool drawn = true;
        p.At(cx, cy, 90 * (f.Rotation & 3), () =>
        {
            drawn = DrawItem(p, def, w, h);
            if (!drawn) return;
            if (f.Quality == "advanced") QualityPip(p, w, h, H("#ffd54a"));
            else if (f.Quality == "basic") QualityPip(p, w, h, H("#a0622d"));
        });
        if (!drawn) FurnitureArt.Draw(p, def, f);
    }

    private static void QualityPip(Painter p, float w, float h, Color c)
    {
        p.C(-w / 2 + 0.12f, -h / 2 + 0.12f, 0.065f, Painter.Dk(c, 0.35f), false, false);
        p.C(-w / 2 + 0.12f, -h / 2 + 0.12f, 0.05f, c, false, false);
    }

    private static bool DrawItem(Painter p, FurnitureDefinition def, float w, float h)
    {
        switch (def.Id)
        {
            // Beds, trolleys and couches.
            case "trolley_bed": Trolley(p, h, H("#cfe0f0"), H("#5d6b7a"), H("#f2c21a")); break;
            case "resus_bed": Trolley(p, h, H("#f3d6d4"), H("#7b3b3b"), H("#d8372c")); GasPanel(p, 0, -h / 2 + 0.03f, 0.84f); break;
            case "handover_trolley": Stretcher(p, h); break;
            case "theatre_trolley": Trolley(p, h, H("#4db6ac"), H("#4f5d68"), Steel); break;
            case "recovery_trolley": Trolley(p, h, H("#80cbc4"), H("#4f5d68"), Steel); MiniMonitor(p, 0.36f, -h / 2 + 0.2f); break;
            case "endoscopy_trolley": Trolley(p, h, H("#ffe082"), H("#6d5a1e"), Steel); break;
            case "ward_bed": Bed(p, h, H("#5fa8d3"), H("#8494a4")); break;
            case "icu_bed": Bed(p, h, H("#f48fb1"), H("#6a4b5c")); GasPanel(p, 0, -h / 2 + 0.03f, 0.9f); PumpStack(p, 0.42f, -h / 2 + 0.34f); break;
            case "hdu_bed": Bed(p, h, H("#ce93d8"), H("#5f4b6a")); GasPanel(p, 0, -h / 2 + 0.03f, 0.9f); break;
            case "delivery_bed": DeliveryBed(p, h); break;
            case "sleep_bed": SleepBed(p, h); break;
            case "exam_couch": Couch(p, h, H("#2f6f8f"), true); break;
            case "procedure_couch": Couch(p, h, H("#3d7a6d"), true); ArmBoard(p, -0.4f, -0.05f); break;
            case "physio_plinth": Plinth(p, h); break;
            case "colposcopy_chair": ColposcopyChair(p, h); break;
            case "ultrasound_couch": p.At(-0.12f, 0, 0, () => Couch(p, h, H("#496a9c"), true)); UltrasoundMachine(p, 0.33f, -h / 2 + 0.26f); break;
            case "operating_table": OperatingTable(p, h); break;
            case "cath_table": CathTable(p, h); break;
            case "xray_table": XrayTable(p, h); break;
            case "baby_cot": BabyCot(p); break;
            case "incubator": Incubator(p); break;
            case "resuscitaire": Resuscitaire(p); break;

            // Clinical equipment.
            case "patient_monitor": RollStand(p, H("#3cff7a"), true); break;
            case "obs_machine": RollStand(p, H("#4fc3f7"), false); break;
            case "ecg_machine": EcgCart(p); break;
            case "defibrillator": CrashTrolley(p); break;
            case "oxygen_supply": OxygenStore(p); break;
            case "ventilator": Ventilator(p); break;
            case "anaesthetic_machine": AnaestheticMachine(p); break;
            case "infusion_pump": InfusionStand(p); break;
            case "eeg_machine": DeviceCart(p, H("#e6dcf3"), H("#7b3fb5"), 1); break;
            case "emg_machine": DeviceCart(p, H("#e3e8ef"), H("#4527a0"), 2); break;
            case "audiometer": DeviceCart(p, H("#e3f2fd"), H("#1565c0"), 3); break;
            case "colposcope": Colposcope(p); break;
            case "endoscopy_stack": EndoscopyStack(p); break;
            case "ctg_monitor": DeviceCart(p, H("#fce4ec"), H("#d81b60"), 4); break;
            case "supply_trolley": SupplyTrolley(p); break;
            case "medicine_trolley": MedicineTrolley(p); break;
            case "instrument_trolley": InstrumentTrolley(p); break;
            case "plaster_trolley": PlasterTrolley(p); break;
            case "medicine_cabinet": MedicineCabinet(p); break;
            case "hand_sink": HandSink(p); break;
            case "scrub_sink": ScrubSink(p, w); break;
            case "sample_fridge": SampleFridge(p); break;
            case "blood_analyser": Analyser(p); break;
            case "centrifuge": Centrifuge(p); break;
            case "lab_bench": LabBench(p, w); break;
            case "phlebotomy_chair": PhlebotomyChair(p); break;
            case "recliner": Recliner(p, H("#5d8a72")); break;
            case "chemo_chair": Recliner(p, H("#7e6bb0")); DripStand(p, 0.4f, -0.36f, H("#d1c4e9")); break;
            case "nebuliser_chair": Recliner(p, H("#4f8f96")); Nebuliser(p); break;

            // Imaging and specialist rooms.
            case "ct_scanner": Scanner(p, w, h, 0.7f, H("#f2f4f6"), H("#5c6bc0"), false); break;
            case "mri_scanner": Scanner(p, w, h, 0.72f, H("#eaf0f7"), H("#1e88e5"), true); break;
            case "scanner_console": ControlConsole(p, w, h); break;
            case "lead_screen": LeadScreen(p); break;
            case "c_arm": CArm(p, h); break;
            case "reporting_workstation": ReportingDesk(p, w, h); break;
            case "body_box": BodyBox(p, w, h); break;
            case "audiometry_booth": AudiometryBooth(p, w, h); break;
            case "parallel_bars": ParallelBars(p, h); break;
            case "body_fridge": BodyFridge(p, w, h); break;

            // Desks and counters.
            case "triage_desk": Desk(p, w, h, true); PatientChair(p, 0.45f, h / 2 + 0.3f, 180, NhsBlue); break;
            case "clinic_desk": Desk(p, w, h, true); PatientChair(p, 0.5f, h / 2 + 0.3f, 180, NhsBlue); break;
            case "office_desk": Desk(p, w, h, false); break;
            case "reception_desk": ReceptionDesk(p, w, h); break;
            case "nurses_station": NursesStation(p, w, h); break;
            case "dispensing_bench": DispensingBench(p, w, h); break;
            case "medicine_shelves": MedicineShelves(p, w, h); break;
            case "collection_counter": CollectionCounter(p, w, h); break;
            case "cafe_counter": CafeCounter(p, w, h); break;
            case "kitchenette": Kitchenette(p, w, h); break;

            // Seating, storage and the rest.
            case "waiting_chair": PatientChair(p, 0, 0, 0, H("#2f6db3")); break;
            case "visitor_chair": PatientChair(p, 0, 0, 0, H("#6f93ab")); break;
            case "sofa": Sofa(p, w, h); break;
            case "cafe_table": CafeTable(p); break;
            case "coffee_table": CoffeeTable(p); break;
            case "filing_cabinet": FilingCabinet(p); break;
            case "lockers": Lockers(p); break;
            case "bedside_locker": BedsideLocker(p); break;
            case "plant": Plant(p); break;
            case "toy_box": ToyBox(p); break;
            case "vending_machine": VendingMachine(p); break;
            case "water_cooler": WaterCooler(p); break;
            case "toilet": Toilet(p); break;
            case "shower": Shower(p); break;
            case "ambulance_parking": AmbulanceBay(p, w, h); break;
            default: return false;
        }
        return true;
    }

    // ---------------------------------------------------------------- shared parts

    /// <summary>Four castors peeping out from under the corners of something on wheels.</summary>
    private static void Castors(Painter p, float w, float h)
    {
        foreach (float sx in new[] { -1f, 1f })
        foreach (float sy in new[] { -1f, 1f })
        {
            p.C(sx * (w / 2 - 0.03f), sy * (h / 2 - 0.03f), 0.055f, Rubber, false, false);
            p.C(sx * (w / 2 - 0.03f), sy * (h / 2 - 0.03f), 0.022f, SteelDark, false, false);
        }
    }

    /// <summary>Brushed steel or white-enamel sheet: lighter at the top, with a soft shadow beneath when raised.</summary>
    private static void Metal(Painter p, float x, float y, float w, float h, float r, float blur = 0) =>
        p.G(x, y, w, h, r, SteelLight, Steel, false, blur);

    /// <summary>A round tube seen from above (rails, poles laid flat, handles): bright along its crown.</summary>
    private static void Tube(Painter p, float x1, float y1, float x2, float y2, float width, Color c)
    {
        p.L(x1, y1, x2, y2, Painter.Dk(c, 0.3f), width + 0.02f);
        p.L(x1, y1, x2, y2, c, width);
        p.L(x1, y1, x2, y2, Painter.Lt(c, 0.6f), width * 0.35f);
    }

    /// <summary>A lit display: dark bezel, glowing face and a kind of content (0 vital traces, 1 scan image, 2 text rows, 3 bars).</summary>
    private static void Display(Painter p, float x, float y, float w, float h, Color glow, int kind)
    {
        p.R(x, y, w, h, 0.02f, H("#1b1f25"));
        p.G(x + 0.015f, y + 0.015f, w - 0.03f, h - 0.03f, 0.01f, H("#16283a"), H("#0b1520"), false, 0, false);
        float ix = x + 0.03f, iw = w - 0.06f, iy = y + 0.03f, ih = h - 0.06f;
        switch (kind)
        {
            case 0:
                Trace(p, ix, iy + ih * 0.25f, iw * 0.72f, ih * 0.22f, glow);
                Trace(p, ix, iy + ih * 0.55f, iw * 0.72f, ih * 0.14f, H("#ffd740"));
                p.L(ix, iy + ih * 0.82f, ix + iw * 0.7f, iy + ih * 0.82f, H("#4dd0e1"), 0.012f);
                p.R(ix + iw * 0.78f, iy + ih * 0.1f, iw * 0.2f, ih * 0.24f, 0, glow, 0, false);
                p.R(ix + iw * 0.78f, iy + ih * 0.42f, iw * 0.2f, ih * 0.2f, 0, H("#ffd740"), 0, false);
                break;
            case 1:
                p.Poly(new[] { new Vector2(ix + iw * 0.5f, iy + ih * 0.08f), new Vector2(ix + iw * 0.9f, iy + ih * 0.9f), new Vector2(ix + iw * 0.1f, iy + ih * 0.9f) }, new Color(0.75f, 0.8f, 0.85f, 0.55f));
                p.E(ix + iw * 0.5f, iy + ih * 0.62f, iw * 0.16f, ih * 0.14f, new Color(1, 1, 1, 0.55f), false, false);
                break;
            case 2:
                for (int i = 0; i < 4; i++) p.R(ix, iy + i * ih / 4 + 0.005f, iw * (0.9f - i % 3 * 0.2f), Math.Max(0.012f, ih / 9), 0, new Color(glow, 0.85f - i * 0.12f), 0, false);
                break;
            default:
                for (int i = 0; i < 5; i++)
                {
                    float bh = ih * (0.35f + (i * 37 % 60) / 100f);
                    p.R(ix + i * iw / 5 + 0.005f, iy + ih - bh, iw / 5 - 0.012f, bh, 0, i % 2 == 0 ? glow : Painter.Lt(glow, 0.4f), 0, false);
                }
                break;
        }
        p.L(x + 0.02f, y + 0.02f, x + w * 0.45f, y + 0.02f, new Color(1, 1, 1, 0.18f), 0.012f);
    }

    /// <summary>A heartbeat-style trace: flat, a sharp spike, flat again, repeated across the width.</summary>
    private static void Trace(Painter p, float x, float y, float w, float amp, Color c)
    {
        int beats = Math.Max(1, (int)(w / 0.09f));
        float bw = w / beats;
        for (int i = 0; i < beats; i++)
        {
            float bx = x + i * bw;
            p.L(bx, y, bx + bw * 0.35f, y, c, 0.011f);
            p.L(bx + bw * 0.35f, y, bx + bw * 0.48f, y - amp, c, 0.011f);
            p.L(bx + bw * 0.48f, y - amp, bx + bw * 0.6f, y + amp * 0.45f, c, 0.011f);
            p.L(bx + bw * 0.6f, y + amp * 0.45f, bx + bw * 0.72f, y, c, 0.011f);
            p.L(bx + bw * 0.72f, y, bx + bw, y, c, 0.011f);
        }
    }

    /// <summary>A flat-screen computer facing the bottom of the drawing: monitor, keyboard and mouse.</summary>
    private static void Computer(Painter p, float x, float y, Color screen)
    {
        p.At(x, y, 0, () =>
        {
            p.E(0, -0.13f, 0.1f, 0.05f, H("#3b4149"), true, false);
            p.R(-0.27f, -0.2f, 0.54f, 0.055f, 0.012f, Ink, 2);
            p.G(-0.25f, -0.15f, 0.5f, 0.14f, 0, new Color(screen, 0.42f), new Color(screen, 0f), false, 0, false);
            p.G(-0.21f, 0.03f, 0.42f, 0.13f, 0.015f, H("#4a5059"), H("#353a42"), false, 1);
            for (int r = 0; r < 3; r++) p.L(-0.19f, 0.06f + r * 0.035f, 0.19f, 0.06f + r * 0.035f, new Color(1, 1, 1, 0.13f), 0.012f);
            p.G(0.25f, 0.05f, 0.065f, 0.1f, 0.03f, H("#50565f"), H("#30353c"), false, 1);
        });
    }

    private static void Papers(Painter p, float x, float y, float rot, bool clipboard = false)
    {
        p.At(x, y, rot, () =>
        {
            if (clipboard) p.R(-0.125f, -0.175f, 0.25f, 0.34f, 0.015f, H("#3f6aa1"), 2);
            p.R(-0.105f, -0.15f, 0.21f, 0.297f, 0.004f, Colors.White, clipboard ? 0 : 2);
            for (int i = 0; i < 6; i++) p.R(-0.08f, -0.115f + i * 0.04f, 0.1f + (i * 7 % 3) * 0.025f, 0.008f, 0, H("#aab3bd"), 0, false);
            if (clipboard) p.R(-0.05f, -0.185f, 0.1f, 0.04f, 0.01f, Steel);
        });
    }

    private static void Phone(Painter p, float x, float y)
    {
        p.G(x - 0.09f, y - 0.07f, 0.18f, 0.14f, 0.02f, H("#3a4048"), H("#24282e"), false, 2);
        p.R(x - 0.08f, y - 0.06f, 0.05f, 0.12f, 0.02f, H("#15181c"), 0, false);
        for (int i = 0; i < 6; i++) p.C(x + 0.0f + (i % 3) * 0.028f, y - 0.02f + (i / 3) * 0.035f, 0.008f, H("#9aa3ad"), false, false);
    }

    private static void Mug(Painter p, float x, float y, Color c)
    {
        p.C(x, y, 0.045f, c, true);
        p.C(x, y, 0.03f, H("#5a3a22"), false, false);
        p.L(x + 0.04f, y, x + 0.07f, y, c, 0.018f);
    }

    /// <summary>A wall-mounted alcohol gel dispenser or a glove box, seen from above as a small coloured block.</summary>
    private static void Dispenser(Painter p, float x, float y, Color c)
    {
        p.G(x - 0.05f, y - 0.035f, 0.1f, 0.07f, 0.015f, Painter.Lt(c, 0.3f), c, false, 1);
        p.C(x, y + 0.015f, 0.012f, Colors.White, false, false);
    }

    /// <summary>A yellow sharps bin with its orange lid aperture.</summary>
    private static void SharpsBin(Painter p, float x, float y, float s = 1f)
    {
        p.G(x - 0.075f * s, y - 0.075f * s, 0.15f * s, 0.15f * s, 0.025f * s, H("#ffd84a"), Sharps, false, 1);
        p.R(x - 0.045f * s, y - 0.03f * s, 0.09f * s, 0.06f * s, 0.015f * s, H("#e2571c"), 0, false);
    }

    /// <summary>A pedal bin: round, with a hinged lid in the waste-stream colour.</summary>
    private static void Bin(Painter p, float x, float y, Color lid)
    {
        p.C(x, y, 0.11f, H("#d5dade"), true);
        p.C(x, y, 0.09f, lid, false, false);
        p.C(x - 0.025f, y - 0.03f, 0.035f, new Color(1, 1, 1, 0.3f), false, false);
        p.L(x - 0.07f, y + 0.05f, x + 0.07f, y + 0.05f, Painter.Dk(lid, 0.3f), 0.012f);
    }

    /// <summary>A drip stand: five-star base, pole and a fluid bag hanging from the hook.</summary>
    private static void DripStand(Painter p, float x, float y, Color bag)
    {
        for (int i = 0; i < 5; i++)
        {
            float a = i * Mathf.Tau / 5 - 0.3f;
            p.L(x, y, x + Mathf.Cos(a) * 0.15f, y + Mathf.Sin(a) * 0.15f, SteelDark, 0.022f);
            p.C(x + Mathf.Cos(a) * 0.15f, y + Mathf.Sin(a) * 0.15f, 0.02f, Rubber, false, false);
        }
        p.G(x + 0.02f, y - 0.1f, 0.12f, 0.17f, 0.03f, Painter.Lt(bag, 0.5f), bag, false, 1);
        p.L(x + 0.08f, y + 0.07f, x + 0.1f, y + 0.2f, new Color(0.8f, 0.9f, 1f, 0.8f), 0.01f);
        p.Ball(x, y, 0.03f, Steel);
    }

    /// <summary>The bed-head services rail: oxygen (white), suction (yellow), air (black and white), sockets and a call button.</summary>
    private static void GasPanel(Painter p, float x, float y, float w)
    {
        p.G(x - w / 2, y - 0.055f, w, 0.11f, 0.02f, H("#f4f6f8"), H("#d6dce2"), false, 2);
        Color[] outlets = { Colors.White, H("#f2c400"), H("#2b2f35"), H("#1e88e5") };
        for (int i = 0; i < 4; i++)
        {
            float ox = x - w / 2 + 0.09f + i * 0.12f;
            p.C(ox, y, 0.036f, H("#aab2ba"), false, false);
            p.C(ox, y, 0.026f, outlets[i], false, false);
        }
        for (int i = 0; i < 3; i++) p.R(x + w / 2 - 0.33f + i * 0.09f, y - 0.03f, 0.07f, 0.06f, 0.008f, Colors.White);
        p.C(x + w / 2 - 0.05f, y, 0.022f, H("#e53935"), false, false);
    }

    /// <summary>A small patient monitor on a bracket.</summary>
    private static void MiniMonitor(Painter p, float x, float y)
    {
        p.G(x - 0.15f, y - 0.1f, 0.3f, 0.2f, 0.03f, Plastic, PlasticShade, false, 3);
        Display(p, x - 0.125f, y - 0.075f, 0.25f, 0.13f, H("#3cff7a"), 0);
    }

    /// <summary>Stacked syringe drivers and infusion pumps on a pole beside an intensive care bed.</summary>
    private static void PumpStack(Painter p, float x, float y)
    {
        for (int i = 0; i < 3; i++)
        {
            p.G(x - 0.09f, y - 0.14f + i * 0.1f, 0.18f, 0.085f, 0.015f, H("#eef3f8"), H("#cfd8e2"), false, i == 0 ? 2 : 0);
            p.R(x - 0.07f, y - 0.125f + i * 0.1f, 0.08f, 0.05f, 0.005f, H("#16324a"), 0, false);
            p.C(x + 0.05f, y - 0.1f + i * 0.1f, 0.014f, i == 1 ? H("#ffb300") : H("#43a047"), false, false);
        }
    }

    private static void Wheel5(Painter p, float x, float y, float r)
    {
        for (int i = 0; i < 5; i++)
        {
            float a = i * Mathf.Tau / 5 - Mathf.Pi / 2;
            p.L(x, y, x + Mathf.Cos(a) * r, y + Mathf.Sin(a) * r, H("#59616b"), 0.035f);
            p.C(x + Mathf.Cos(a) * r, y + Mathf.Sin(a) * r, 0.032f, Rubber, false, false);
        }
    }

    // ---------------------------------------------------------------- chairs used by several items

    /// <summary>A wipe-clean hospital chair: padded seat and back on a steel frame, facing the bottom of the drawing.</summary>
    public static void PatientChair(Painter p, float x, float y, float rot, Color c, bool arms = true)
    {
        p.At(x, y, rot, () =>
        {
            p.Shadow(-0.25f, -0.26f, 0.5f, 0.5f, 0.07f, 4);
            foreach (float sx in new[] { -0.23f, 0.2f })
            foreach (float sy in new[] { -0.26f, 0.2f })
                p.R(sx, sy, 0.035f, 0.05f, 0.01f, SteelDark, 0, false);
            p.G(-0.235f, -0.2f, 0.47f, 0.44f, 0.08f, Painter.Lt(c, 0.16f), Painter.Dk(c, 0.1f));
            p.G(-0.19f, -0.13f, 0.38f, 0.3f, 0.06f, Painter.Lt(c, 0.26f), Painter.Lt(c, 0.06f), false, 0, false);
            p.G(-0.25f, -0.3f, 0.5f, 0.13f, 0.055f, Painter.Lt(c, 0.05f), Painter.Dk(c, 0.26f));
            p.L(-0.2f, -0.265f, 0.2f, -0.265f, new Color(1, 1, 1, 0.22f), 0.015f);
            if (!arms) return;
            Tube(p, -0.27f, -0.2f, -0.27f, 0.17f, 0.045f, Steel);
            Tube(p, 0.27f, -0.2f, 0.27f, 0.17f, 0.045f, Steel);
        });
    }

    /// <summary>A swivel office chair on a five-star base, facing the bottom of the drawing.</summary>
    public static void OfficeChair(Painter p, float x, float y, float rot, Color? fabric = null)
    {
        var c = fabric ?? H("#343a43");
        p.At(x, y, rot, () =>
        {
            Wheel5(p, 0, 0, 0.26f);
            p.Shadow(-0.2f, -0.2f, 0.4f, 0.4f, 0.1f, 3);
            p.G(-0.21f, -0.17f, 0.42f, 0.38f, 0.11f, Painter.Lt(c, 0.18f), c);
            p.G(-0.16f, -0.11f, 0.32f, 0.26f, 0.08f, Painter.Lt(c, 0.26f), Painter.Lt(c, 0.1f), false, 0, false);
            p.G(-0.2f, -0.27f, 0.4f, 0.11f, 0.05f, Painter.Lt(c, 0.12f), Painter.Dk(c, 0.2f));
            p.R(-0.26f, -0.1f, 0.05f, 0.2f, 0.02f, Ink);
            p.R(0.21f, -0.1f, 0.05f, 0.2f, 0.02f, Ink);
        });
    }
}
