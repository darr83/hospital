using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Dev;
using BlueprintHospital.Sim.Management;
using BlueprintHospital.Sim.Medical;

namespace BlueprintHospital.Tests;

/// <summary>The overview boards (A&amp;E, Inpatients, Clinics), the pressure level and the derived vital signs.</summary>
public static class BoardTests
{
    private static Simulation Hospital(ulong seed)
    {
        var sim = Simulation.NewGame(TestRunner.LoadDb(), seed);
        DemoHospital.Build(sim); DemoHospital.Staff(sim);
        DemoHospital.BuildShared(sim); DemoHospital.StaffShared(sim);
        DemoHospital.BuildDiagnostics(sim); DemoHospital.StaffDiagnostics(sim);
        DemoHospital.BuildInpatient(sim); DemoHospital.StaffInpatient(sim);
        DemoHospital.BuildOutpatients(sim); DemoHospital.StaffOutpatients(sim);
        return sim;
    }

    [Test]
    public static void Boards_AddUpWhileTheHospitalRuns()
    {
        var sim = Hospital(901);
        sim.RunMinutes(30 * 60);
        var ae = Boards.Ae(sim);
        Check.True(ae.Resus.Total > 0 && ae.Majors.Total > 0 && ae.Minors.Total > 0, "A&E has cubicles of each kind");
        Check.True(ae.Resus.Used <= ae.Resus.Total && ae.Minors.Used <= ae.Minors.Total, "cubicles in use never exceed cubicles");
        Check.True(ae.InDepartment.Sum() + ae.AwaitingTriage <= ae.Total, "RAG counts and triage queue fit in the department total");
        Check.True(ae.FourHourAttendances > 0 && ae.FourHour is >= 0 and <= 1, "4-hour performance measured");
        Check.True(ae.WardBeds.Total > 0 && ae.WardBeds.Used <= ae.WardBeds.Total, "ward beds counted");

        var ip = Boards.Inpatients(sim);
        Check.True(ip.Wards.Count > 0, "wards listed");
        Check.Equal(ip.Admitted, ip.Bands.Sum(), "every admitted patient has a NEWS2 band");
        Check.True(ip.Wards.Sum(w => w.Used) <= ip.Wards.Sum(w => w.Beds), "ward beds in use never exceed beds");

        var cl = Boards.Clinics(sim);
        Check.True(cl.Waiting + cl.InClinic + cl.Seen + cl.DidNotAttend + cl.StillToArrive <= cl.BookedToday, "clinic counts fit in the day's bookings");

        var (level, reason) = Boards.Pressure(sim);
        Check.True(level is >= 1 and <= 4 && reason.Length > 0, "pressure level 1 to 4 with a reason");
    }

    [Test]
    public static void Vitals_FollowFindingsAndScoreNews2()
    {
        var sim = Hospital(902);
        sim.RunMinutes(8 * 60);
        long now = sim.State.TimeSeconds;
        var withObs = sim.State.Patients.Where(p => p.ObsDone).ToList();
        Check.True(withObs.Count > 0, "some patients have had obs");
        foreach (var p in withObs)
        {
            var v = Vitals.For(p, now);
            if (v == null) continue;
            Check.Equal(v.HeartRate * 1000 + v.News2, Vitals.For(p, now)!.HeartRate * 1000 + Vitals.For(p, now)!.News2, "obs are steady within the half hour");
            if (p.KnownSymptoms.Contains("fever")) Check.True(v.Temperature > 38.0, "fever shows as a high temperature");
            if (p.KnownSymptoms.Contains("low_spo2")) Check.True(v.SpO2 <= 95, "low oxygen shows as low SpO2");
            Check.True(v.News2 is >= 0 and <= 20, "NEWS2 in range");
        }
        var none = sim.State.Patients.FirstOrDefault(p => !p.ObsDone);
        if (none != null) Check.True(Vitals.For(none, now) == null, "no obs before they are taken");

        var sick = new VitalSigns(135, 85, 50, 28, 89, 39.4, 6, true, 0, System.Array.Empty<int>());
        Check.Equal(3 + 3 + 3 + 3 + 2 + 3, Vitals.Score(sick).Sum(), "NEWS2 part scores for a very sick patient");
        var well = new VitalSigns(72, 125, 78, 16, 98, 36.8, 0, false, 0, System.Array.Empty<int>());
        Check.Equal(0, Vitals.Score(well).Sum(), "NEWS2 zero for normal obs");
    }
}
