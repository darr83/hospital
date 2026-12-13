using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Inpatient;
using BlueprintHospital.Sim.Medical;
using BlueprintHospital.Sim.Outpatients;
using BlueprintHospital.Sim.Patients;

namespace BlueprintHospital.Sim.Management;

/// <summary>The A&amp;E board: who is in the department by red, amber and green, cubicles, ward beds, ambulances and targets.</summary>
public sealed class AeBoard
{
    /// <summary>Red (triage 1-2), amber (3) and green (4-5): in the department, waiting for a cubicle, longest wait in minutes.</summary>
    public int[] InDepartment = new int[3], Waiting = new int[3], LongestWaitMinutes = new int[3];
    public int Total, AwaitingTriage, AmbulancesWaiting, AwaitingBed;
    public (int Used, int Total) Resus, Majors, Minors, WardBeds;
    /// <summary>Share of this month's A&amp;E attendances that left within 4 hours (1 when none yet).</summary>
    public double FourHour = 1;
    public int FourHourAttendances;
    public double AverageWaitMinutes, DiagnosisAccuracy = 1;
    public int DiagnosesMade;
    public List<string> Closed = new();
}

public sealed record WardLine(string Name, int Beds, int Used, double AverageStayDays, string Level);

public sealed class InpatientBoard
{
    /// <summary>Admitted patients by NEWS2 band: green 0-4, amber 5-6, red 7+ (index 0 red, 1 amber, 2 green).</summary>
    public int[] Bands = new int[3];
    public int Admitted, AwaitingBed, GoingHomeToday, ForTheatre;
    public double AverageStayDays, LongestStayDays;
    public List<WardLine> Wards = new();
}

public sealed record ClinicLine(string Name, int Booked, int Seen, bool Running, int MinutesLate);

public sealed class ClinicBoard
{
    public int Waiting, InClinic, Seen, BookedToday, DidNotAttend, StillToArrive, LongestWaitMinutes;
    public double AverageWaitMinutes, SeenOnTimeShare = 1, IncomeToday;
    public bool Open;
    public List<ClinicLine> Clinics = new();
}

/// <summary>
/// Read-only summaries of the hospital for the overview boards on the HUD (A&amp;E, Inpatients, Clinics) and the
/// pressure level on the top bar. Nothing here changes the simulation.
/// </summary>
public static class Boards
{
    /// <summary>0 red, 1 amber, 2 green for a triage category (1-2 red, 3 amber, 4-5 green); -1 not triaged.</summary>
    public static int Rag(int triageCategory) => triageCategory switch { 1 or 2 => 0, 3 => 1, 4 or 5 => 2, _ => -1 };

    private static bool InAe(Patient p) =>
        p.AppointmentId == 0 && !p.Elective && !p.IsBaby && p.AeLeftAt == 0 && NhsContractSystem.IsAeState(p.State)
        && p.State is not (PatientState.Deceased or PatientState.BeingRemoved or PatientState.Leaving)
        && !(p.State >= PatientState.MatArriving && p.State <= PatientState.BabyToMum);

    public static AeBoard Ae(Simulation sim)
    {
        var b = new AeBoard();
        long now = sim.State.TimeSeconds;
        foreach (var p in sim.State.Patients.Where(InAe))
        {
            b.Total++;
            if (p.State == PatientState.AwaitingBed) b.AwaitingBed++;
            if (p.State is PatientState.AtAmbulanceBay or PatientState.ToHandover) b.AmbulancesWaiting++;
            int rag = Rag(p.TriageCategory);
            if (rag < 0)
            {
                if (p.State is PatientState.WaitingTriage or PatientState.ToTriage or PatientState.QueueReception or PatientState.ToReception
                    or PatientState.ToDesk or PatientState.CheckingIn) b.AwaitingTriage++;
                continue;
            }
            b.InDepartment[rag]++;
            if (p.State == PatientState.WaitingTreatment)
            {
                b.Waiting[rag]++;
                b.LongestWaitMinutes[rag] = Math.Max(b.LongestWaitMinutes[rag], (int)((now - (p.TriagedAt > 0 ? p.TriagedAt : p.ArrivedAt)) / 60));
            }
        }

        foreach (var room in sim.RoomsWithFunction("treatment", operationalOnly: true))
        {
            var def = sim.Db.Rooms[room.DefId];
            if (def.DepartmentId != "ae") continue;
            int total = 0, used = 0;
            foreach (var f in sim.FurnitureIn(room.Id))
            {
                if (!sim.Db.Furniture[f.DefId].Tags.Contains(def.CapacityTag)) continue;
                total++;
                if (f.OccupantId != 0) used++;
            }
            if (room.DefId.Contains("resus")) b.Resus = (b.Resus.Used + used, b.Resus.Total + total);
            else if (room.DefId.Contains("majors")) b.Majors = (b.Majors.Used + used, b.Majors.Total + total);
            else b.Minors = (b.Minors.Used + used, b.Minors.Total + total);
        }

        var beds = sim.Inpatient.Beds("ward");
        b.WardBeds = (beds.Count(x => x.Bed.OccupantId != 0), beds.Count);

        var month = sim.State.Contract.Current;
        b.FourHourAttendances = month.AeAttendances;
        if (month.AeAttendances > 0) b.FourHour = month.AeWithin4h / (double)month.AeAttendances;
        var st = sim.State.Stats;
        b.AverageWaitMinutes = st.AverageWaitMinutes;
        b.DiagnosesMade = st.DiagnosesMade;
        if (st.DiagnosesMade > 0) b.DiagnosisAccuracy = st.DiagnosesCorrect / (double)st.DiagnosesMade;
        if (!sim.Departments.IsOperational("ae")) b.Closed.Add("A&E is not open yet");
        return b;
    }

    public static InpatientBoard Inpatients(Simulation sim)
    {
        var b = new InpatientBoard();
        long now = sim.State.TimeSeconds;
        double secondsLeftToday = SimulationClock.SecondsPerDay - now % SimulationClock.SecondsPerDay;
        var stays = new List<double>();

        var counts = new Dictionary<string, int>();
        foreach (var group in sim.Inpatient.Beds(null).GroupBy(x => x.Room.Id).OrderBy(g => g.First().Room.Id))
        {
            var room = group.First().Room;
            string name = sim.Db.Rooms[room.DefId].Name;
            counts[name] = counts.GetValueOrDefault(name) + 1;
            var patients = group.Select(x => sim.PatientById(x.Bed.OccupantId)).Where(p => p != null && InpatientSystem.IsWardState(p.State)).ToList();
            var roomStays = patients.Where(p => p!.AdmittedAt > 0).Select(p => (now - p!.AdmittedAt) / (double)SimulationClock.SecondsPerDay).ToList();
            b.Wards.Add(new WardLine(name, group.Count(), group.Count(x => x.Bed.OccupantId != 0), roomStays.Count > 0 ? roomStays.Average() : 0, group.First().Level));
        }
        // Number the wards only where there is more than one of a kind ("General Ward 1", "General Ward 2").
        var seen = new Dictionary<string, int>();
        for (int i = 0; i < b.Wards.Count; i++)
        {
            var w = b.Wards[i];
            if (counts[w.Name] < 2) continue;
            seen[w.Name] = seen.GetValueOrDefault(w.Name) + 1;
            b.Wards[i] = w with { Name = $"{w.Name} {seen[w.Name]}" };
        }

        foreach (var p in sim.State.Patients)
        {
            if (p.State == PatientState.AwaitingBed) b.AwaitingBed++;
            if (p.State is >= PatientState.AwaitingTheatre and <= PatientState.InRecovery) b.ForTheatre++;
            if (!InpatientSystem.IsWardState(p.State) || p.AdmittedAt == 0) continue;
            b.Admitted++;
            stays.Add((now - p.AdmittedAt) / (double)SimulationClock.SecondsPerDay);
            int news = Vitals.For(p, now)?.News2 ?? 0;
            b.Bands[2 - Vitals.Band(news)]++;
            double daysLeft = p.WardDaysNeeded * (1 - Math.Clamp(p.RecoveryProgress, 0, 100) / 100);
            if (p.RecoveryProgress >= 100 || daysLeft * SimulationClock.SecondsPerDay <= secondsLeftToday) b.GoingHomeToday++;
        }
        if (stays.Count > 0)
        {
            b.AverageStayDays = stays.Average();
            b.LongestStayDays = stays.Max();
        }
        return b;
    }

    public static ClinicBoard Clinics(Simulation sim)
    {
        var b = new ClinicBoard { Open = sim.Outpatients.Open };
        long now = sim.State.TimeSeconds;
        int today = sim.Clock.Day;
        var appts = sim.Outpatients.AppointmentsOn(today).ToList();
        var waits = new List<double>();
        int onTime = 0;
        foreach (var a in appts)
        {
            if (a.Status is AppointmentStatus.Cancelled or AppointmentStatus.Rescheduled) continue;
            b.BookedToday++;
            switch (a.Status)
            {
                case AppointmentStatus.Scheduled: b.StillToArrive++; break;
                case AppointmentStatus.CheckedIn or AppointmentStatus.Waiting:
                    b.Waiting++;
                    if (a.CheckedInAt > 0) b.LongestWaitMinutes = Math.Max(b.LongestWaitMinutes, (int)((now - a.CheckedInAt) / 60));
                    break;
                case AppointmentStatus.InConsultation: b.InClinic++; break;
                case AppointmentStatus.Completed: b.Seen++; break;
                case AppointmentStatus.DidNotAttend: b.DidNotAttend++; break;
            }
            if (a.SeenAt > 0 && a.CheckedInAt > 0)
            {
                waits.Add((a.SeenAt - a.CheckedInAt) / 60.0);
                if (a.SeenAt <= a.StartsAt + 600) onTime++;
            }
        }
        if (waits.Count > 0)
        {
            b.AverageWaitMinutes = waits.Average();
            b.SeenOnTimeShare = onTime / (double)waits.Count;
        }
        foreach (var group in appts.Where(a => a.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.Rescheduled)).GroupBy(a => a.ClinicId).OrderBy(g => g.Key))
        {
            string name = sim.Db.Clinics.TryGetValue(group.Key, out var c) ? c.Name : group.Key;
            int late = group.Where(a => a.Status is AppointmentStatus.CheckedIn or AppointmentStatus.Waiting && now > a.StartsAt)
                .Select(a => (int)((now - a.StartsAt) / 60)).DefaultIfEmpty(0).Max();
            b.Clinics.Add(new ClinicLine(name, group.Count(), group.Count(a => a.Status == AppointmentStatus.Completed), sim.Outpatients.ClinicOpen(group.Key), late));
        }
        b.IncomeToday = sim.State.Finance.Today.IncomeByDept.GetValueOrDefault("outpatients");
        return b;
    }

    /// <summary>
    /// How stretched the hospital is today, 1 (steady) to 4 (extreme), in the spirit of the NHS OPEL levels:
    /// A&amp;E waits and crowding, patients waiting for ward beds, and how full the wards are.
    /// </summary>
    public static (int Level, string Reason) Pressure(Simulation sim)
    {
        var ae = Ae(sim);
        int points = 0;
        var reasons = new List<string>();
        int waiting = ae.Waiting.Sum();
        int longest = ae.LongestWaitMinutes.Max();
        if (waiting >= 4 || longest >= 120) { points++; reasons.Add($"{waiting} waiting for a cubicle"); }
        if (waiting >= 10 || longest >= 240) points++;
        if (ae.Waiting[0] > 0) { points++; reasons.Add("red patients waiting"); }
        if (ae.AwaitingBed > 0) { points++; reasons.Add($"{ae.AwaitingBed} waiting for a ward bed"); }
        if (ae.WardBeds.Total > 0 && ae.WardBeds.Used >= ae.WardBeds.Total) { points++; reasons.Add("wards full"); }
        if (ae.AmbulancesWaiting >= 2) { points++; reasons.Add($"{ae.AmbulancesWaiting} ambulances waiting"); }
        int level = points switch { 0 => 1, 1 or 2 => 2, 3 or 4 => 3, _ => 4 };
        return (level, reasons.Count == 0 ? "Steady: patients are flowing well" : string.Join(", ", reasons));
    }
}
