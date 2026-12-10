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

    public static void Staff(Simulation sim)
    {
        sim.Recruitment.HireFirst("receptionist", "standard", "");
        sim.Recruitment.HireFirst("nurse", "registered_nurse", "emergency_nursing");
        sim.Recruitment.HireFirst("nurse", "registered_nurse", "emergency_nursing");
        sim.Recruitment.HireFirst("nurse", "senior_nurse", "emergency_nursing");
        sim.Recruitment.HireFirst("nurse", "junior_nurse", "emergency_nursing");
        sim.Recruitment.HireFirst("doctor", "consultant", "emergency_medicine");
        sim.Recruitment.HireFirst("doctor", "doctor", "emergency_medicine");
        sim.Recruitment.HireFirst("doctor", "junior_doctor", "emergency_medicine");
        sim.Recruitment.HireFirst("phlebotomist", "standard", "");
        sim.Recruitment.HireFirst("biomedical_scientist", "standard", "");
        sim.Recruitment.HireFirst("porter", "standard", "");
        sim.Assignment.AutoAssignAll();
    }
}
