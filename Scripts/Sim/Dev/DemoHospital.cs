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
        Room("ae_majors", 80, 120, 8, 8);
        Room("ae_resus", 88, 121, 6, 7);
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
        Room("ward_general", 112, 130, 9, 6);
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
}
