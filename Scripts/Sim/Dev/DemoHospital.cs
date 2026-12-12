using System.Collections.Generic;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Dev;

/// <summary>
/// Builds and staffs a small working A&amp;E through the same commands the player uses. Used by the automated
/// tests and by the screenshot scenarios; it is not part of normal play.
/// </summary>
public static class DemoHospital
{
    public static List<string> Build(Simulation sim, string quality = "standard")
    {
        var log = new List<string>();
        void Room(string def, int x, int y, int w, int h)
        {
            var r = sim.Construction.BuildRoom(def, new TileRect(x, y, w, h), quality, autoFurnish: true);
            log.Add($"{def}: {(r.Ok ? "built" : "FAILED " + r.Message)}");
        }

        Room("corridor", 55, 128, 46, 2);
        // North side of the corridor.
        Room("ae_reception", 60, 122, 6, 6);
        Room("ae_waiting", 66, 120, 10, 8);
        Room("ae_triage", 76, 124, 4, 4);
        // Majors and Resus are single cubicles in rows off two short corridors running north.
        Room("corridor", 86, 119, 2, 9);
        Room("corridor", 93, 119, 2, 9);
        foreach (int y in new[] { 119, 122, 125 })
        {
            Room("ae_majors", 80, y, 6, 3);
            Room("ae_majors", 88, y, 5, 3);
        }
        Room("ae_resus", 95, 117, 6, 4);
        Room("ae_resus", 95, 121, 6, 4);
        Room("ae_majors", 95, 125, 6, 3);
        // South side, leaving a gap in the middle for the main entrance.
        Room("ae_minors_4bed", 58, 130, 6, 6);
        Room("ae_minors_cubicle", 64, 130, 3, 4);
        Room("ae_minors_cubicle", 67, 130, 3, 4);
        Room("ae_blood_room", 70, 130, 3, 4);
        Room("ae_pathology_lab", 78, 130, 4, 5);
        Room("ae_doctors_office", 82, 130, 4, 4);
        Room("ae_nurses_room", 86, 130, 4, 4);
        // The handover room and the ambulance bay are joined by a door, which has to be fitted before the
        // furniture goes in so that nothing ends up standing in the doorway.
        var handover = sim.Construction.BuildRoom("ae_handover", new TileRect(92, 130, 4, 5), quality, autoFurnish: false);
        log.Add($"ae_handover: {(handover.Ok ? "built" : "FAILED " + handover.Message)}");
        var bay = sim.Construction.BuildRoom("ae_ambulance_bay", new TileRect(96, 130, 5, 8), quality, autoFurnish: false);
        log.Add($"ae_ambulance_bay: {(bay.Ok ? "built" : "FAILED " + bay.Message)}");
        var door = sim.Construction.ToggleDoor(new EdgePos(96, 132, EdgeDir.Vertical));
        log.Add($"handover door: {(door.Ok ? "fitted" : "FAILED " + door.Message)}");
        foreach (var built in new[] { handover, bay })
        {
            if (built.Room == null) continue;
            var report = sim.Furnishing.AutoFurnish(built.Room, quality);
            foreach (var missing in report.CouldNotPlace) log.Add($"{built.Room.DefId}: FAILED could not place {missing}");
        }
        return log;
    }

    /// <summary>A day team and a slightly smaller night team, so the A&E runs around the clock.</summary>
    public static void Staff(Simulation sim)
    {
        void Hire(string shift, string role, string grade, string speciality)
        {
            var s = sim.Recruitment.HireFirst(role, grade, speciality);
            if (s != null) s.Shift = shift;
        }
        foreach (var shift in new[] { "day", "night" })
        {
            bool day = shift == "day";
            Hire(shift, "receptionist", "standard", "");
            Hire(shift, "nurse", "registered_nurse", "emergency_nursing");
            if (day) Hire(shift, "nurse", "registered_nurse", "emergency_nursing");
            Hire(shift, "nurse", "senior_nurse", "emergency_nursing");
            Hire(shift, "nurse", "junior_nurse", "emergency_nursing");
            Hire(shift, "doctor", day ? "consultant" : "doctor", "emergency_medicine");
            if (day) Hire(shift, "doctor", "doctor", "emergency_medicine");
            Hire(shift, "doctor", "junior_doctor", "emergency_medicine");
            Hire(shift, "phlebotomist", "standard", "");
            Hire(shift, "biomedical_scientist", "standard", "");
            Hire(shift, "porter", "standard", "");
            Hire(shift, "cleaner", "standard", "");
        }
        sim.Assignment.AutoAssignAll();
    }

    /// <summary>
    /// The Shared Facilities wing to the west of A&amp;E: staff room, toilets, café, waiting area and the HR and
    /// Finance offices. Unlocks the department first, as the milestones would during play.
    /// </summary>
    public static List<string> BuildShared(Simulation sim, string quality = "standard")
    {
        var log = new List<string>();
        sim.Departments.Unlock("shared");
        void Room(string def, int x, int y, int w, int h)
        {
            var r = sim.Construction.BuildRoom(def, new TileRect(x, y, w, h), quality, autoFurnish: true);
            log.Add($"{def}: {(r.Ok ? "built" : "FAILED " + r.Message)}");
        }
        Room("corridor", 39, 128, 16, 2);
        Room("shared_staff_room", 40, 123, 6, 5);
        Room("shared_hr_office", 46, 124, 5, 4);
        Room("shared_finance_office", 51, 124, 5, 4);
        Room("shared_toilet_female", 56, 125, 4, 3);
        Room("shared_cafe", 40, 130, 7, 5);
        Room("shared_waiting_area", 47, 130, 6, 5);
        Room("shared_toilet_accessible", 53, 130, 2, 3);
        Room("shared_toilet_male", 55, 130, 3, 3);
        return log;
    }

    public static void StaffShared(Simulation sim)
    {
        foreach (var role in new[] { "catering_staff", "hr_manager", "hr_officer", "finance_manager", "finance_officer" })
        {
            var s = sim.Recruitment.HireFirst(role, "standard", "");
            if (s != null) s.Shift = "day";
        }
        sim.Assignment.AutoAssignAll();
    }

    /// <summary>Radiology and Pharmacy, east of A&amp;E along an extended corridor. Unlocks both first.</summary>
    public static List<string> BuildDiagnostics(Simulation sim, string quality = "standard")
    {
        var log = new List<string>();
        sim.Departments.Unlock("radiology");
        sim.Departments.Unlock("pharmacy");
        // The demo stands in for a hospital that has saved up: scanners cost hundreds of thousands.
        if (sim.State.Finance.Balance < 1_500_000) sim.State.Finance.Balance = 1_500_000;
        void Room(string def, int x, int y, int w, int h)
        {
            var r = sim.Construction.BuildRoom(def, new TileRect(x, y, w, h), quality, autoFurnish: true);
            log.Add($"{def}: {(r.Ok ? "built" : "FAILED " + r.Message)}");
            if (r.Room != null)
                foreach (var missing in sim.Furnishing.AutoFurnish(r.Room, quality).CouldNotPlace) log.Add($"{def}: FAILED could not place {missing}");
        }
        Room("corridor", 101, 128, 24, 2);
        Room("rad_xray", 102, 123, 4, 5);
        Room("rad_ct", 106, 122, 5, 6);
        Room("rad_mri", 111, 122, 6, 6);
        Room("rad_ultrasound", 117, 124, 3, 4);
        Room("rad_reporting", 120, 124, 4, 4);
        Room("pharm_dispensary", 102, 130, 5, 5);
        Room("pharm_counter", 107, 130, 5, 5);
        return log;
    }

    public static void StaffDiagnostics(Simulation sim)
    {
        void Hire(string shift, string role, string grade, string speciality)
        {
            var s = sim.Recruitment.HireFirst(role, grade, speciality);
            if (s != null) s.Shift = shift;
        }
        foreach (var shift in new[] { "day", "night" })
        {
            Hire(shift, "radiographer", "standard", "");
            Hire(shift, "radiographer", "standard", "");
        }
        Hire("day", "radiographer", "standard", "");
        Hire("day", "sonographer", "standard", "");
        Hire("day", "doctor", "consultant", "radiology");
        Hire("day", "pharmacist", "standard", "");
        Hire("day", "pharmacy_technician", "standard", "");
        Hire("day", "pharmacy_assistant", "standard", "");
        Hire("day", "porter", "standard", "");
        sim.Assignment.AutoAssignAll();
    }
    /// <summary>Inpatient wards on an extended corridor east of the Pharmacy. Unlocks the department first.</summary>
    public static List<string> BuildInpatient(Simulation sim, string quality = "standard", bool sideRoomsOnly = false)
    {
        var log = new List<string>();
        sim.Departments.Unlock("inpatient");
        if (sim.State.Finance.Balance < 1_000_000) sim.State.Finance.Balance = 1_000_000;
        void Room(string def, int x, int y, int w, int h)
        {
            var r = sim.Construction.BuildRoom(def, new TileRect(x, y, w, h), quality, autoFurnish: true);
            log.Add($"{def}: {(r.Ok ? "built" : "FAILED " + r.Message)}");
            if (r.Room != null)
                foreach (var missing in sim.Furnishing.AutoFurnish(r.Room, quality).CouldNotPlace) log.Add($"{def}: FAILED could not place {missing}");
        }
        Room("corridor", 125, 128, 10, 2);
        Room("ward_general", 112, 130, 9, 12);
        Room("ward_side_room", 121, 130, 3, 4);
        Room("ward_side_room", 124, 130, 3, 4);
        Room("ward_bathroom", 127, 130, 3, 3);
        if (!sideRoomsOnly) Room("ward_general", 125, 122, 9, 6);
        return log;
    }

    public static void StaffInpatient(Simulation sim)
    {
        void Hire(string shift, string role, string grade, string speciality)
        {
            var s = sim.Recruitment.HireFirst(role, grade, speciality);
            if (s != null) s.Shift = shift;
        }
        foreach (var shift in new[] { "day", "night" })
        {
            bool day = shift == "day";
            Hire(shift, "nurse", "senior_nurse", "general_ward_nursing");
            Hire(shift, "nurse", "registered_nurse", "general_ward_nursing");
            if (day) Hire(shift, "nurse", "registered_nurse", "general_ward_nursing");
            Hire(shift, "doctor", day ? "consultant" : "doctor", "general_medicine");
            Hire(shift, "porter", "standard", "");
        }
        Hire("day", "cleaner", "standard", "");
        sim.Assignment.AutoAssignAll();
    }
    /// <summary>Theatres, anaesthetic room, recovery, ICU and HDU along a corridor running north from the wards.</summary>
    public static List<string> BuildSurgery(Simulation sim, string quality = "standard")
    {
        var log = new List<string>();
        sim.Departments.Unlock("surgery");
        if (sim.State.Finance.Balance < 1_500_000) sim.State.Finance.Balance = 1_500_000;
        void Room(string def, int x, int y, int w, int h)
        {
            var r = sim.Construction.BuildRoom(def, new TileRect(x, y, w, h), quality, autoFurnish: true);
            log.Add($"{def}: {(r.Ok ? "built" : "FAILED " + r.Message)}");
            if (r.Room != null)
                foreach (var missing in sim.Furnishing.AutoFurnish(r.Room, quality).CouldNotPlace) log.Add($"{def}: FAILED could not place {missing}");
        }
        Room("corridor", 135, 104, 2, 26);
        // West side: the theatre suite.
        Room("surg_recovery", 129, 104, 6, 6);
        Room("surg_anaesthetic", 131, 110, 4, 4);
        Room("surg_theatre", 128, 114, 7, 7);
        // East side: critical care.
        Room("icu_bay", 137, 104, 8, 7);
        Room("icu_side_room", 137, 111, 4, 4);
        Room("hdu_bay", 137, 115, 7, 5);
        Room("hdu_side_room", 137, 120, 4, 4);
        return log;
    }

    public static void StaffSurgery(Simulation sim)
    {
        void Hire(string shift, string role, string grade, string speciality)
        {
            var s = sim.Recruitment.HireFirst(role, grade, speciality);
            if (s != null) s.Shift = shift;
        }
        foreach (var shift in new[] { "day", "night" })
        {
            bool day = shift == "day";
            Hire(shift, "doctor", day ? "consultant" : "doctor", "general_surgery");
            Hire(shift, "doctor", day ? "consultant" : "doctor", "anaesthetics");
            Hire(shift, "scrub_technician", "standard", "");
            Hire(shift, "odp", "standard", "");
            Hire(shift, "odp", "standard", "");
            Hire(shift, "nurse", "registered_nurse", "recovery_nursing");
            Hire(shift, "nurse", "senior_nurse", "intensive_care_nursing");
            Hire(shift, "nurse", "registered_nurse", "intensive_care_nursing");
            Hire(shift, "doctor", day ? "consultant" : "doctor", "intensive_care");
            Hire(shift, "nurse", "registered_nurse", "hdu_nursing");
            Hire(shift, "porter", "standard", "");
        }
        sim.Assignment.AutoAssignAll();
    }

    /// <summary>The day surgery unit, south of the corridor east of the wards. Needs Surgery running first.</summary>
    public static List<string> BuildDaySurgery(Simulation sim, string quality = "standard")
    {
        var log = new List<string>();
        sim.Departments.Unlock("day_surgery");
        if (sim.State.Finance.Balance < 1_000_000) sim.State.Finance.Balance = 1_000_000;
        void Room(string def, int x, int y, int w, int h)
        {
            var r = sim.Construction.BuildRoom(def, new TileRect(x, y, w, h), quality, autoFurnish: true);
            log.Add($"{def}: {(r.Ok ? "built" : "FAILED " + r.Message)}");
            if (r.Room != null)
                foreach (var missing in sim.Furnishing.AutoFurnish(r.Room, quality).CouldNotPlace) log.Add($"{def}: FAILED could not place {missing}");
        }
        Room("corridor", 137, 128, 10, 2);
        Room("ds_unit", 130, 130, 5, 5);
        Room("ds_procedure", 135, 130, 4, 5);
        Room("ds_discharge", 139, 130, 5, 4);
        return log;
    }

    public static void StaffDaySurgery(Simulation sim)
    {
        foreach (var (role, grade, spec) in new[] { ("doctor", "consultant", "general_surgery"), ("nurse", "registered_nurse", "surgical_nursing") })
        {
            var s = sim.Recruitment.HireFirst(role, grade, spec);
            if (s != null) s.Shift = "day";
        }
        sim.Assignment.AutoAssignAll();
    }
    /// <summary>Outpatients west of Shared Facilities: reception and waiting room north of a new corridor, five clinics.</summary>
    public static List<string> BuildOutpatients(Simulation sim, string quality = "standard")
    {
        var log = new List<string>();
        sim.Departments.Unlock("outpatients");
        if (sim.State.Finance.Balance < 1_000_000) sim.State.Finance.Balance = 1_000_000;
        void Room(string def, int x, int y, int w, int h)
        {
            var r = sim.Construction.BuildRoom(def, new TileRect(x, y, w, h), quality, autoFurnish: true);
            log.Add($"{def}: {(r.Ok ? "built" : "FAILED " + r.Message)}");
            if (r.Room != null)
                foreach (var missing in sim.Furnishing.AutoFurnish(r.Room, quality).CouldNotPlace) log.Add($"{def}: FAILED could not place {missing}");
        }
        Room("corridor", 14, 128, 25, 2);
        Room("op_reception", 33, 123, 5, 5);
        Room("op_waiting", 24, 121, 9, 7);
        Room("clinic_general_medical", 18, 123, 6, 5);
        Room("clinic_cardiac", 14, 130, 5, 5);
        Room("clinic_fracture", 19, 130, 5, 5);
        Room("clinic_surgical", 24, 130, 5, 5);
        Room("clinic_ed_followup", 29, 130, 5, 5);
        return log;
    }

    public static void StaffOutpatients(Simulation sim)
    {
        foreach (var (role, grade, spec) in new[]
                 {
                     ("receptionist", "standard", ""), ("doctor", "consultant", "general_medicine"), ("doctor", "consultant", "cardiology"),
                     ("doctor", "consultant", "orthopaedics"), ("nurse", "registered_nurse", "outpatient_nursing"),
                     ("doctor", "consultant", "general_surgery"), ("doctor", "doctor", "emergency_medicine")
                 })
        {
            var s = sim.Recruitment.HireFirst(role, grade, spec);
            if (s != null) s.Shift = "day";
        }
        sim.Assignment.AutoAssignAll();
    }

    /// <summary>
    /// Phase 10 part 1: Cardiology, Orthopaedics, Neurology, Respiratory and the Mortuary, along a new corridor
    /// north of Shared Facilities, reached by a link corridor beside Outpatients Reception.
    /// </summary>
    public static List<string> BuildSpecialities(Simulation sim, string quality = "standard")
    {
        var log = new List<string>();
        foreach (var d in new[] { "cardiology", "neurology", "respiratory", "orthopaedics", "mortuary" }) sim.Departments.Unlock(d);
        if (sim.State.Finance.Balance < 2_000_000) sim.State.Finance.Balance = 2_000_000;
        void Room(string def, int x, int y, int w, int h)
        {
            var r = sim.Construction.BuildRoom(def, new TileRect(x, y, w, h), quality, autoFurnish: true);
            log.Add($"{def}: {(r.Ok ? "built" : "FAILED " + r.Message)}");
            if (r.Room != null)
                foreach (var missing in sim.Furnishing.AutoFurnish(r.Room, quality).CouldNotPlace) log.Add($"{def}: FAILED could not place {missing}");
        }
        Room("corridor", 38, 110, 2, 18);
        Room("corridor", 40, 110, 46, 2);
        // South side: wards, the cath lab, plaster room, physio and the Mortuary.
        Room("card_heart_ward", 40, 112, 9, 10);
        Room("card_ecg_room", 49, 112, 4, 4);
        Room("card_cath_lab", 53, 112, 7, 7);
        Room("ortho_ward", 60, 112, 9, 7);
        Room("ortho_plaster", 69, 112, 4, 4);
        Room("ortho_physio", 73, 112, 7, 6);
        Room("mortuary_storage", 80, 112, 6, 4);
        // North side: neurology and respiratory clinics and their test rooms.
        Room("neuro_clinic", 40, 105, 5, 5);
        Room("neuro_eeg", 45, 105, 4, 5);
        Room("neuro_nerve", 49, 105, 4, 5);
        Room("resp_clinic", 53, 105, 5, 5);
        Room("resp_lung_lab", 58, 105, 5, 5);
        Room("resp_sleep", 63, 105, 5, 5);
        Room("resp_nebuliser", 68, 105, 5, 5);
        return log;
    }

    public static void StaffSpecialities(Simulation sim)
    {
        void Hire(string shift, string role, string grade, string speciality)
        {
            var s = sim.Recruitment.HireFirst(role, grade, speciality);
            if (s != null) s.Shift = shift;
        }
        foreach (var shift in new[] { "day", "night" })
        {
            bool day = shift == "day";
            // Ward teams for the Heart Ward and the Orthopaedic Ward.
            Hire(shift, "nurse", "senior_nurse", "cardiology_nursing");
            Hire(shift, "nurse", "registered_nurse", "cardiology_nursing");
            Hire(shift, "doctor", day ? "consultant" : "doctor", "cardiology");
            Hire(shift, "nurse", "senior_nurse", "orthopaedic_nursing");
            Hire(shift, "nurse", "registered_nurse", "orthopaedic_nursing");
            Hire(shift, "doctor", day ? "consultant" : "doctor", "orthopaedics");
            // The cath lab runs around the clock.
            Hire(shift, "doctor", "consultant", "cardiology");
            Hire(shift, "cardiac_physiologist", "standard", "");
            Hire(shift, "porter", "standard", "");
        }
        Hire("night", "respiratory_physiologist", "standard", "");
        foreach (var (role, grade, spec) in new[]
                 {
                     ("cardiac_physiologist", "standard", ""), ("doctor", "consultant", "neurology"), ("neurophysiology_technician", "standard", ""),
                     ("neurophysiology_technician", "standard", ""), ("doctor", "consultant", "respiratory_medicine"),
                     ("respiratory_physiologist", "standard", ""), ("nurse", "registered_nurse", "respiratory_nursing"),
                     ("nurse", "registered_nurse", "orthopaedic_nursing"), ("physiotherapist", "standard", ""), ("physiotherapist", "standard", ""),
                     ("mortuary_technician", "standard", "")
                 })
            Hire("day", role, grade, spec);
        sim.Assignment.AutoAssignAll();
    }

    /// <summary>Phase 10 part 2: ENT, Gynaecology, Gastroenterology and Oncology, east along the specialities corridor.</summary>
    public static List<string> BuildSpecialities2(Simulation sim, string quality = "standard")
    {
        var log = new List<string>();
        foreach (var d in new[] { "ent", "gynaecology", "gastroenterology", "oncology" }) sim.Departments.Unlock(d);
        if (sim.State.Finance.Balance < 2_000_000) sim.State.Finance.Balance = 2_000_000;
        void Room(string def, int x, int y, int w, int h)
        {
            var r = sim.Construction.BuildRoom(def, new TileRect(x, y, w, h), quality, autoFurnish: true);
            log.Add($"{def}: {(r.Ok ? "built" : "FAILED " + r.Message)}");
            if (r.Room != null)
                foreach (var missing in sim.Furnishing.AutoFurnish(r.Room, quality).CouldNotPlace) log.Add($"{def}: FAILED could not place {missing}");
        }
        Room("corridor", 86, 110, 36, 2);
        Room("gynae_ward", 86, 112, 9, 7);
        Room("gynae_colposcopy", 95, 112, 4, 4);
        Room("gynae_clinic", 99, 112, 5, 5);
        Room("gastro_endoscopy", 104, 112, 6, 6);
        Room("gastro_clinic", 110, 112, 5, 5);
        Room("onc_chemo", 115, 112, 7, 6);
        Room("ent_clinic", 86, 105, 5, 5);
        Room("ent_audiology", 91, 105, 4, 5);
        Room("onc_clinic", 95, 105, 5, 5);
        return log;
    }

    public static void StaffSpecialities2(Simulation sim)
    {
        void Hire(string shift, string role, string grade, string speciality)
        {
            var s = sim.Recruitment.HireFirst(role, grade, speciality);
            if (s != null) s.Shift = shift;
        }
        foreach (var shift in new[] { "day", "night" })
        {
            bool day = shift == "day";
            Hire(shift, "nurse", "senior_nurse", "gynaecology_nursing");
            Hire(shift, "nurse", "registered_nurse", "gynaecology_nursing");
            Hire(shift, "doctor", day ? "consultant" : "doctor", "gynaecology");
            // Emergency endoscopy runs around the clock.
            Hire(shift, "doctor", "consultant", "gastroenterology");
            Hire(shift, "nurse", "registered_nurse", "endoscopy_nursing");
        }
        foreach (var (role, grade, spec) in new[]
                 {
                     ("doctor", "consultant", "ent"), ("doctor", "consultant", "ent"), ("audiologist", "standard", ""),
                     ("doctor", "consultant", "gynaecology"), ("nurse", "registered_nurse", "gynaecology_nursing"),
                     ("doctor", "consultant", "gastroenterology"), ("doctor", "consultant", "oncology"),
                     ("nurse", "registered_nurse", "oncology_nursing"), ("nurse", "senior_nurse", "oncology_nursing")
                 })
            Hire("day", role, grade, spec);
        sim.Assignment.AutoAssignAll();
    }

    /// <summary>
    /// Phase 10 part 3: Maternity (with its NICU and antenatal clinic), the Children's Ward and Mental Health, along a
    /// new corridor at y88 reached by extending the specialities link corridor north.
    /// </summary>
    public static List<string> BuildSpecialities3(Simulation sim, string quality = "standard")
    {
        var log = new List<string>();
        foreach (var d in new[] { "maternity", "paediatrics", "mental_health" }) sim.Departments.Unlock(d);
        if (sim.State.Finance.Balance < 2_000_000) sim.State.Finance.Balance = 2_000_000;
        void Room(string def, int x, int y, int w, int h)
        {
            var r = sim.Construction.BuildRoom(def, new TileRect(x, y, w, h), quality, autoFurnish: true);
            log.Add($"{def}: {(r.Ok ? "built" : "FAILED " + r.Message)}");
            if (r.Room != null)
                foreach (var missing in sim.Furnishing.AutoFurnish(r.Room, quality).CouldNotPlace) log.Add($"{def}: FAILED could not place {missing}");
        }
        Room("corridor", 38, 90, 2, 20);
        Room("corridor", 38, 88, 60, 2);
        // South side: the labour ward, postnatal ward and NICU, then children and mental health.
        Room("mat_assessment", 40, 90, 5, 5);
        Room("mat_delivery", 45, 90, 4, 5);
        Room("mat_delivery", 49, 90, 4, 5);
        Room("mat_postnatal", 53, 90, 10, 8);
        Room("mat_nicu", 63, 90, 5, 5);
        Room("paed_ward", 68, 90, 9, 7);
        Room("paed_clinic", 77, 90, 5, 5);
        Room("mh_ward", 82, 90, 9, 7);
        Room("mh_clinic", 91, 90, 5, 5);
        // North side: antenatal clinic and the pregnancy scan room.
        Room("mat_antenatal", 40, 83, 5, 5);
        Room("mat_scan", 45, 83, 4, 5);
        return log;
    }

    public static void StaffSpecialities3(Simulation sim)
    {
        void Hire(string shift, string role, string grade, string speciality)
        {
            var s = sim.Recruitment.HireFirst(role, grade, speciality);
            if (s != null) s.Shift = shift;
        }
        foreach (var shift in new[] { "day", "night" })
        {
            bool day = shift == "day";
            // Midwives for the assessment unit, labour ward and postnatal ward; obstetricians for the ward and caesareans.
            Hire(shift, "nurse", "senior_nurse", "maternity_nursing");
            Hire(shift, "nurse", "registered_nurse", "maternity_nursing");
            Hire(shift, "nurse", "registered_nurse", "maternity_nursing");
            Hire(shift, "nurse", "registered_nurse", "maternity_nursing");
            Hire(shift, "doctor", "consultant", "obstetrics");
            Hire(shift, "doctor", day ? "consultant" : "doctor", "obstetrics");
            // The NICU: two neonatal nurses and a neonatologist, day and night.
            Hire(shift, "nurse", "senior_nurse", "neonatal_nursing");
            Hire(shift, "nurse", "registered_nurse", "neonatal_nursing");
            Hire(shift, "doctor", day ? "consultant" : "doctor", "neonatology");
            // Children's Ward and Mental Health Ward teams.
            Hire(shift, "nurse", "senior_nurse", "paediatric_nursing");
            Hire(shift, "nurse", "registered_nurse", "paediatric_nursing");
            Hire(shift, "doctor", day ? "consultant" : "doctor", "paediatrics");
            Hire(shift, "nurse", "senior_nurse", "mental_health_nursing");
            Hire(shift, "nurse", "registered_nurse", "mental_health_nursing");
            Hire(shift, "doctor", day ? "consultant" : "doctor", "psychiatry");
            Hire(shift, "porter", "standard", "");
        }
        foreach (var (role, grade, spec) in new[]
                 {
                     ("doctor", "consultant", "obstetrics"), ("sonographer", "standard", ""), ("doctor", "consultant", "paediatrics"),
                     ("doctor", "consultant", "psychiatry"), ("psychologist", "standard", ""), ("psychologist", "standard", "")
                 })
            Hire("day", role, grade, spec);
        sim.Assignment.AutoAssignAll();
    }
}
