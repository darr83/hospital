using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Patients;

namespace BlueprintHospital.Sim.Specialities;

/// <summary>
/// Reporting for the specialist departments (Cardiology, Neurology, Respiratory, Orthopaedics). Their work is
/// done by the shared systems: clinics and tests by Outpatients, the cath lab and hip operations by Surgery, and
/// their wards by Inpatients. This gathers it per department for the Departments screen.
/// </summary>
public sealed class SpecialistDepartments
{
    private readonly Simulation _sim;
    public SpecialistDepartments(Simulation sim) => _sim = sim;

    public static readonly string[] Ids = { "cardiology", "neurology", "respiratory", "orthopaedics", "ent", "gynaecology", "gastroenterology", "oncology",
        "maternity", "paediatrics", "mental_health" };

    public bool IsSpecialist(string deptId) => Ids.Contains(deptId);

    public List<string> Summary(string deptId)
    {
        var lines = new List<string>();
        var st = _sim.State.Stats;
        // Wards run by the department.
        var beds = _sim.Inpatient.Beds().Where(b => _sim.Db.Rooms[b.Room.DefId].DepartmentId == deptId).ToList();
        bool groupWard = beds.Any(b => _sim.Db.Rooms[b.Room.DefId].PatientGroup != "");
        if (beds.Count > 0 && groupWard)
            lines.Add($"Ward beds: {beds.Count(b => b.Patient != null)} of {beds.Count} in use (only for {(deptId == "paediatrics" ? "children" : deptId == "maternity" ? "new mums" : "mental health patients")})");
        else if (beds.Count > 0)
        {
            int mine = beds.Count(b => b.Patient != null && _sim.Db.Illnesses.TryGetValue(b.Patient.DiagnosisIllnessId, out var i) && i.Ward?.Department == deptId);
            int used = beds.Count(b => b.Patient != null);
            lines.Add($"Ward beds: {used} of {beds.Count} in use ({mine} with {_sim.Db.Departments[deptId].Name.ToLowerInvariant()} conditions, {used - mine} outliers from other wards)");
            var elsewhere = _sim.State.Patients.Count(p => p.State == PatientState.OnWard && _sim.Db.Illnesses.TryGetValue(p.DiagnosisIllnessId, out var i)
                && i.Ward?.Department == deptId && _sim.RoomById(p.RoomId) is { } r && _sim.Db.Rooms[r.DefId].DepartmentId != deptId);
            if (elsewhere > 0) lines.Add($"Their patients on other wards (no specialist bed free): {elsewhere}");
        }
        // Clinic tests done in the department's rooms.
        var tests = _sim.Db.Investigations.Values.Where(t => _sim.Db.Rooms.TryGetValue(t.RoomId, out var r) && r.DepartmentId == deptId).ToList();
        if (tests.Count > 0)
            lines.Add("Tests done: " + string.Join(", ", tests.Select(t => $"{t.Name} {_sim.State.Outpatients.TestCounts.GetValueOrDefault(t.Id)}")));
        // Clinics run in the department's rooms.
        foreach (var c in _sim.Db.Clinics.Values.Where(c => _sim.Db.Rooms.TryGetValue(c.RoomId, out var r) && r.DepartmentId == deptId))
            lines.Add($"{c.Name}: {(_sim.Outpatients.ClinicOpen(c.Id) ? "open" : "not open (needs its room and clinician)")}, {_sim.State.Outpatients.Referrals.Count(r => r.ClinicId == c.Id)} waiting to be booked");
        if (deptId == "cardiology")
        {
            bool lab = _sim.RoomsWithFunction("cath_lab", operationalOnly: true).Any();
            lines.Add($"Cath lab: {(lab ? "open day and night" : "not open")}. Primary PCI (stents) done: {st.PciProcedures}. Heart attacks that missed the lab: {st.PciMissed}");
        }
        if (deptId == "gastroenterology")
        {
            bool unit = _sim.RoomsWithFunction("endoscopy", operationalOnly: true).Any();
            lines.Add($"Endoscopy: {(unit ? "open day and night" : "not open")}. Emergency endoscopies for bleeding: {st.EmergencyEndoscopies}. Bleeds that could not wait: {st.EndoscopyMissed}");
        }
        if (deptId == "oncology")
        {
            int cycles = _sim.State.Outpatients.TestCounts.GetValueOrDefault("chemotherapy");
            int onWard = _sim.State.Patients.Count(p => p.IllnessId == "neutropenic_sepsis" && p.State == PatientState.OnWard);
            lines.Add($"Chemotherapy cycles given: {cycles}. Patients in with neutropenic sepsis now: {onWard}");
        }
        if (deptId is "ent" or "gynaecology")
        {
            var procs = _sim.Db.Procedures.Values.Where(p => p.SpecialityId == deptId).Select(p => p.Name).ToList();
            bool surgeon = _sim.State.Staff.Any(s => s.RoomId == 0 && s.SpecialityId == deptId && _sim.Db.Roles[s.RoleId].Kind == "doctor");
            lines.Add($"Operations: {string.Join(", ", procs)}. {(surgeon ? "Done by this department's own surgeons." : "No surgeon on the floor team: the general surgeons step in.")}");
        }
        if (deptId == "maternity") lines.AddRange(_sim.Maternity.Summary());
        if (deptId == "paediatrics")
        {
            int kids = _sim.State.Patients.Count(p => p.Age < 18 && p.MotherId == 0 && p.State < PatientState.Leaving);
            lines.Add($"Children seen in A&E since Paediatrics opened: {st.ChildAttendances}. Children in the hospital now: {kids}");
        }
        if (deptId == "mental_health")
            lines.Add($"Therapy sessions with the psychologists on the ward: {st.TherapySessions}");
        if (deptId == "orthopaedics")
        {
            int hips = _sim.State.Patients.Count(p => p.IllnessId == "fractured_hip" && p.State == PatientState.OnWard);
            lines.Add($"Physiotherapy sessions on the wards: {st.PhysioSessions}. Hip fracture patients on the wards now: {hips}");
        }
        return lines;
    }
}
