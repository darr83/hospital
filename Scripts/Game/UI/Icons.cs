using System.Collections.Generic;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// Line icons for the interface (Lucide, drawn from SVG at runtime), plus the icon and colour of each
/// department and room. Textures are drawn at twice their on-screen size and shown with linear filtering,
/// so they stay crisp when the window is scaled.
/// </summary>
public static partial class Icons
{
    /// <summary>Textures are drawn at this multiple of their size on screen.</summary>
    public const int Oversample = 2;

    private static readonly Dictionary<string, Texture2D> Cache = new();

    // ---------------------------------------------------------------- departments and rooms

    private static readonly Dictionary<string, (string Icon, string Color, string Short)> Departments = new()
    {
        ["foundations"] = ("brick-wall", "#6b7785", "Foundations"),
        ["ae"] = ("ambulance", "#da291c", "A&E"),
        ["shared"] = ("coffee", "#005eb8", "Shared"),
        ["radiology"] = ("radiation", "#7c3aed", "Radiology"),
        ["pharmacy"] = ("pill", "#009639", "Pharmacy"),
        ["inpatient"] = ("bed", "#0072ce", "Wards"),
        ["surgery"] = ("syringe", "#00a499", "Surgery & ICU"),
        ["day_surgery"] = ("sun", "#ed8b00", "Day Surgery"),
        ["outpatients"] = ("stethoscope", "#41b6e6", "Outpatients"),
        ["cardiology"] = ("heart", "#e0245e", "Cardiology"),
        ["neurology"] = ("brain", "#ae2573", "Neurology"),
        ["respiratory"] = ("lungs", "#3a7dbf", "Respiratory"),
        ["orthopaedics"] = ("bone", "#8a6d3b", "Orthopaedics"),
        ["ent"] = ("ear", "#d5672a", "ENT"),
        ["gynaecology"] = ("venus", "#c2418f", "Gynaecology"),
        ["gastroenterology"] = ("stomach", "#b7791f", "Gastro"),
        ["oncology"] = ("ribbon", "#6d28d9", "Oncology"),
        ["maternity"] = ("baby", "#e86fa8", "Maternity"),
        ["paediatrics"] = ("toy-brick", "#f2a900", "Paediatrics"),
        ["mental_health"] = ("heart-handshake", "#2e9e8f", "Mental Health"),
        ["mortuary"] = ("flower-2", "#4b5563", "Mortuary"),
    };

    private static readonly Dictionary<string, string> Rooms = new()
    {
        ["corridor"] = "footprints",
        ["ae_reception"] = "concierge-bell", ["ae_waiting"] = "armchair", ["ae_triage"] = "clipboard-list",
        ["ae_minors_cubicle"] = "bandage", ["ae_minors_4bed"] = "bed-double", ["ae_majors"] = "bed", ["ae_resus"] = "heart-pulse",
        ["ae_blood_room"] = "droplet", ["ae_pathology_lab"] = "microscope", ["ae_doctors_office"] = "stethoscope",
        ["ae_nurses_room"] = "briefcase-medical", ["ae_ambulance_bay"] = "ambulance", ["ae_handover"] = "hand-helping",
        ["ds_unit"] = "bed-single", ["ds_procedure"] = "syringe", ["ds_discharge"] = "door-open",
        ["ward_general"] = "bed", ["ward_side_room"] = "bed-single", ["ward_bathroom"] = "shower-head",
        ["op_reception"] = "concierge-bell", ["op_waiting"] = "armchair", ["clinic_general_medical"] = "stethoscope",
        ["clinic_cardiac"] = "heart", ["clinic_fracture"] = "bone", ["clinic_surgical"] = "scissors", ["clinic_ed_followup"] = "calendar-check",
        ["pharm_dispensary"] = "pill", ["pharm_counter"] = "shopping-bag",
        ["rad_xray"] = "scan", ["rad_ct"] = "scan-line", ["rad_mri"] = "magnet", ["rad_ultrasound"] = "audio-waveform", ["rad_reporting"] = "monitor",
        ["shared_staff_room"] = "sofa", ["shared_toilet_male"] = "mars", ["shared_toilet_female"] = "venus",
        ["shared_toilet_accessible"] = "accessibility", ["shared_cafe"] = "coffee", ["shared_waiting_area"] = "armchair",
        ["shared_hr_office"] = "id-card", ["shared_finance_office"] = "pound-sterling",
        ["card_ecg_room"] = "activity", ["card_cath_lab"] = "heart-pulse", ["card_heart_ward"] = "bed",
        ["neuro_clinic"] = "brain", ["neuro_eeg"] = "brain-circuit", ["neuro_nerve"] = "zap",
        ["resp_clinic"] = "stethoscope", ["resp_lung_lab"] = "gauge", ["resp_sleep"] = "moon", ["resp_nebuliser"] = "wind",
        ["ortho_ward"] = "bed", ["ortho_plaster"] = "bandage", ["ortho_physio"] = "dumbbell",
        ["mortuary_storage"] = "flower-2",
        ["ent_clinic"] = "ear", ["ent_audiology"] = "headphones",
        ["gynae_clinic"] = "venus", ["gynae_colposcopy"] = "microscope", ["gynae_ward"] = "bed",
        ["gastro_clinic"] = "stethoscope", ["gastro_endoscopy"] = "scan-eye",
        ["onc_clinic"] = "ribbon", ["onc_chemo"] = "droplets",
        ["mat_assessment"] = "clipboard-plus", ["mat_delivery"] = "baby", ["mat_postnatal"] = "bed-double",
        ["mat_nicu"] = "shield-plus", ["mat_antenatal"] = "calendar-heart", ["mat_scan"] = "audio-waveform",
        ["paed_ward"] = "bed", ["paed_clinic"] = "toy-brick",
        ["mh_ward"] = "bed", ["mh_clinic"] = "message-circle",
        ["surg_theatre"] = "scissors", ["surg_anaesthetic"] = "syringe", ["surg_recovery"] = "bed",
        ["icu_bay"] = "activity", ["icu_side_room"] = "door-closed", ["hdu_bay"] = "heart-pulse", ["hdu_side_room"] = "door-closed",
    };

    public static string DepartmentIcon(string id) => Departments.TryGetValue(id, out var d) ? d.Icon : "hospital";

    public static Color DepartmentColor(string id) => Departments.TryGetValue(id, out var d) ? new Color(d.Color) : Ui.Accent;

    /// <summary>A short name that fits under a department button.</summary>
    public static string DepartmentShortName(string id, string fallback) => Departments.TryGetValue(id, out var d) ? d.Short : fallback;

    public static string RoomIcon(string roomId, string departmentId) =>
        Rooms.TryGetValue(roomId, out var icon) ? icon : DepartmentIcon(departmentId == "" ? "foundations" : departmentId);

    // ---------------------------------------------------------------- textures

    /// <summary>A plain line icon in one colour. Size is the size on screen.</summary>
    public static Texture2D Get(string name, int size, Color color)
    {
        string key = $"{name}|{size}|{color.ToHtml()}";
        if (Cache.TryGetValue(key, out var cached)) return cached;
        int px = size * Oversample;
        string svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='{px}' height='{px}' viewBox='0 0 24 24' fill='none' " +
                     $"stroke='#{color.ToHtml(false)}' stroke-width='2' stroke-linecap='round' stroke-linejoin='round'>{Body(name)}</svg>";
        return Cache[key] = Render(svg);
    }

    /// <summary>
    /// An icon on a filled shape: a circle (department buttons) or a rounded square (room cards).
    /// Ring draws an outer ring in the background colour, used to mark the selected button; padded leaves
    /// the same margin without the ring, so both versions line up.
    /// </summary>
    public static Texture2D Tile(string name, int size, Color fg, Color bg, bool circle, float iconScale = 0.5f, bool ring = false, bool padded = false)
    {
        string key = $"tile|{name}|{size}|{fg.ToHtml()}|{bg.ToHtml()}|{circle}|{iconScale}|{ring}|{padded}";
        if (Cache.TryGetValue(key, out var cached)) return cached;
        int px = size * Oversample;
        // Work in a 48-unit box so the 24-unit icon can be scaled and centred.
        float inset = ring || padded ? 6f : 0f;
        float shapeSize = 48 - inset * 2;
        string shape = circle
            ? $"<circle cx='24' cy='24' r='{shapeSize / 2:0.##}' fill='{Css(bg)}'/>"
            : $"<rect x='{inset}' y='{inset}' width='{shapeSize}' height='{shapeSize}' rx='{shapeSize * 0.24f:0.##}' fill='{Css(bg)}'/>";
        if (ring) shape = $"<circle cx='24' cy='24' r='22.5' fill='none' stroke='{Css(bg)}' stroke-width='3'/>" + shape;
        float s = shapeSize * iconScale / 24f;
        float offset = 24 - 12 * s;
        string svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='{px}' height='{px}' viewBox='0 0 48 48'>{shape}" +
                     $"<g transform='translate({offset:0.###} {offset:0.###}) scale({s:0.###})' fill='none' stroke='{Css(fg)}' " +
                     $"stroke-width='2' stroke-linecap='round' stroke-linejoin='round'>{Body(name)}</g></svg>";
        return Cache[key] = Render(svg);
    }

    private static string Css(Color c) => c.A >= 0.999f ? $"#{c.ToHtml(false)}" : $"rgba({(int)(c.R * 255)},{(int)(c.G * 255)},{(int)(c.B * 255)},{c.A:0.###})";

    private static string Body(string name) => Svg.TryGetValue(name, out var body) ? body : Svg["circle-help"];

    private static Texture2D Render(string svg)
    {
        var image = new Image();
        var err = image.LoadSvgFromString(svg);
        if (err != Error.Ok) GD.PrintErr("Icon failed to draw: ", err);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Makes a control draw its icons with smooth (linear) filtering, since they are drawn larger than shown.</summary>
    public static T Smooth<T>(T control) where T : CanvasItem
    {
        control.TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps;
        return control;
    }
}
