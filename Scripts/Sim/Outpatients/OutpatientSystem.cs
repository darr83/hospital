using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Outpatients;

public enum ReferralSource { GP, AE, Ward, Clinic, Specialist }
public enum ReferralUrgency { Routine, Urgent, VeryUrgent }
public enum AppointmentType { New, FollowUp }
public enum AppointmentStatus { Scheduled, CheckedIn, Waiting, InConsultation, Completed, Cancelled, DidNotAttend, Rescheduled }

/// <summary>A request for a clinic appointment: on the waiting list until the scheduler books it.</summary>
public sealed class OutpatientReferral
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public string Gender { get; set; } = "";
    public string ClinicId { get; set; } = "";
    public ReferralSource Source { get; set; }
    public ReferralUrgency Urgency { get; set; }
    public AppointmentType Type { get; set; }
    public string IllnessId { get; set; } = "";
    public string Reason { get; set; } = "";
    public long ReferredAt { get; set; }
    /// <summary>Not to be booked before this day (follow-ups wait a set gap).</summary>
    public int EarliestDay { get; set; }
    public int Reschedules { get; set; }
}

/// <summary>One slot on a clinic calendar.</summary>
public sealed class Appointment
{
    public int Id { get; set; }
    public int ReferralId { get; set; }
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public string Gender { get; set; } = "";
    public string ClinicId { get; set; } = "";
    public ReferralSource Source { get; set; }
    public ReferralUrgency Urgency { get; set; }
    public AppointmentType Type { get; set; }
    public string IllnessId { get; set; } = "";
    public string Reason { get; set; } = "";
    public long ReferredAt { get; set; }
    public int Reschedules { get; set; }
    public int Day { get; set; }
    /// <summary>Minutes after midnight.</summary>
    public int Start { get; set; }
    public int Minutes { get; set; }
    public int RoomId { get; set; }
    public int DoctorId { get; set; }
    public AppointmentStatus Status { get; set; }
    public int PatientId { get; set; }
    public long CheckedInAt { get; set; }
    public long SeenAt { get; set; }
    public string Outcome { get; set; } = "";
    public long StartsAt => (Day - 1) * (long)SimulationClock.SecondsPerDay + Start * 60L;
}

/// <summary>A night booked in a Sleep Study Room.</summary>
public sealed class SleepBooking
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public string Gender { get; set; } = "";
    public string ClinicId { get; set; } = "";
    public string IllnessId { get; set; } = "";
    public int Night { get; set; }
    public bool Arrived { get; set; }
}

public sealed class OutpatientState
{
    public List<SleepBooking> SleepBookings { get; set; } = new();
    public List<OutpatientReferral> Referrals { get; set; } = new();
    public List<Appointment> Appointments { get; set; } = new();
    public int LastPlannedDay { get; set; }
    /// <summary>Clinic investigations done, by investigation id.</summary>
    public Dictionary<string, int> TestCounts { get; set; } = new();
}

/// <summary>
/// Outpatients: GP referrals and follow-up requests go on clinic waiting lists; the scheduler books them into
/// clinic calendars (one doctor per clinic room, inside session hours, never double-booked); patients come in on
/// the day, check in at Outpatients Reception, wait in the Outpatients Waiting Room and see the doctor, who
/// discharges them, books a follow-up, lists them for surgery or refers them on.
/// </summary>
public sealed class OutpatientSystem
{
    private readonly Simulation _sim;
    public OutpatientSystem(Simulation sim) => _sim = sim;

    private OutpatientState St => _sim.State.Outpatients;
    private OutpatientSettings Cfg => _sim.Db.Outpatients;
    private AEFlowSystem AE => _sim.AEFlow;
    private long Now => _sim.State.TimeSeconds;
    private int Today => _sim.Clock.Day;
    public const string Dept = "outpatients";

    public static bool IsOutpatientTask(TaskType t) => t is TaskType.BookFollowUp or TaskType.OpCheckIn or TaskType.OpConsult or TaskType.OpTest or TaskType.SleepStudySetup;
    public static bool IsOutpatientState(PatientState s) => s >= PatientState.OpArriving && s <= PatientState.OpSleepStudy;

    public bool Open => _sim.Departments.IsOperational(Dept);

    /// <summary>The clinic has at least one working room, so appointments can be booked with it.</summary>
    public bool ClinicOpen(string clinicId) => Open && _sim.Db.Clinics.TryGetValue(clinicId, out var c) && ClinicRooms(c).Any();

    private IEnumerable<Room> ClinicRooms(ClinicDefinition c) =>
        _sim.State.Rooms.Where(r => r.DefId == c.RoomId && r.Status == RoomStatus.Operational);

    /// <summary>The day-shift doctor stationed in a clinic room (0 when there is none).</summary>
    private StaffMember? RoomDoctor(Room room)
    {
        string role = ClinicOfRoom(room)?.RoleId ?? "doctor";
        return _sim.State.Staff.FirstOrDefault(s => s.RoomId == room.Id && s.Shift == "day" && s.RoleId == role && s.EmploymentStatus == "Employed");
    }

    /// <summary>The clinician who runs a clinic room (doctor, or physiotherapist for physio).</summary>
    public StaffMember? Clinician(Room room) => RoomDoctor(room);

    public ClinicDefinition? ClinicOfRoom(Room room) => _sim.Db.Clinics.Values.FirstOrDefault(c => c.RoomId == room.DefId);

    private bool DoctorAbsentToday(StaffMember d) => d.Duty == StaffDuty.Sick || d.SickUntil > Now;

    private static string UrgencyKey(ReferralUrgency u) => u switch
    {
        ReferralUrgency.VeryUrgent => "very_urgent", ReferralUrgency.Urgent => "urgent", _ => "routine"
    };

    public static string UrgencyName(ReferralUrgency u) => u switch
    {
        ReferralUrgency.VeryUrgent => "Very urgent", ReferralUrgency.Urgent => "Urgent", _ => "Routine"
    };

    public static string SourceName(ReferralSource s) => s switch
    {
        ReferralSource.GP => "GP", ReferralSource.AE => "A&E", ReferralSource.Ward => "Ward", ReferralSource.Clinic => "Clinic follow-up",
        _ => "Specialist"
    };

    public static string StatusName(AppointmentStatus s) => s switch
    {
        AppointmentStatus.CheckedIn => "Checked in", AppointmentStatus.InConsultation => "In consultation",
        AppointmentStatus.DidNotAttend => "Did not attend", _ => s.ToString()
    };

    // ---------------------------------------------------------------- referrals

    /// <summary>Adds a referral to a clinic's waiting list and tries to book it straight away.</summary>
    public OutpatientReferral AddReferral(string name, int age, string gender, string clinicId, ReferralSource source, ReferralUrgency urgency,
        AppointmentType type, string illnessId, string reason, int earliestDay = 0)
    {
        var r = new OutpatientReferral
        {
            Id = _sim.State.AllocateId(), Name = name, Age = age, Gender = gender, ClinicId = clinicId, Source = source, Urgency = urgency,
            Type = type, IllnessId = illnessId, Reason = reason, ReferredAt = Now, EarliestDay = earliestDay
        };
        St.Referrals.Add(r);
        _sim.State.Stats.OpReferrals++;
        TrySchedule(r);
        return r;
    }

    private void GpReferrals()
    {
        var names = _sim.Db.Names;
        foreach (var c in _sim.Db.Clinics.Values.OrderBy(c => c.Id))
        {
            if (c.GpReferralsPerDay <= 0 || !ClinicOpen(c.Id)) continue;
            var illnesses = c.ReferralIllnesses.Where(i => IllnessAvailable(_sim.Db.Illnesses[i])).ToList();
            if (illnesses.Count == 0) continue;
            double expected = c.GpReferralsPerDay * ClinicRooms(c).Count() * _sim.Arrivals.DemandMultiplier;
            int n = (int)Math.Floor(expected) + (_sim.Rng.Chance(expected - Math.Floor(expected)) ? 1 : 0);
            for (int i = 0; i < n; i++)
            {
                var illness = _sim.Db.Illnesses[_sim.Rng.Pick(illnesses)];
                string sex = c.Gender != "" ? c.Gender : illness.Gender;
                bool female = sex == "" ? _sim.Rng.Chance(0.5) : sex == "Female";
                var first = female ? names.FemaleFirstNames : names.MaleFirstNames;
                if (first.Count == 0) first = names.FirstNames;
                string reason = c.Reasons.Count > 0 && _sim.Rng.Chance(0.5) ? _sim.Rng.Pick(c.Reasons) : illness.Name;
                double roll = _sim.Rng.NextDouble();
                var urgency = roll < Cfg.UrgencyMix.GetValueOrDefault("very_urgent", 0.08) ? ReferralUrgency.VeryUrgent
                    : roll < Cfg.UrgencyMix.GetValueOrDefault("very_urgent", 0.08) + Cfg.UrgencyMix.GetValueOrDefault("urgent", 0.22) ? ReferralUrgency.Urgent
                    : ReferralUrgency.Routine;
                AddReferral($"{_sim.Rng.Pick(first)} {_sim.Rng.Pick(names.LastNames)}", _sim.Rng.Range(c.AgeMin > 0 ? c.AgeMin : 18, (c.AgeMax > 0 ? c.AgeMax : 89) + 1), female ? "Female" : "Male",
                    c.Id, ReferralSource.GP, urgency, AppointmentType.New, illness.Id, reason);
            }
        }
    }

    /// <summary>Electives only come in once Day Surgery can do them; everything else is always available.</summary>
    private bool IllnessAvailable(IllnessDefinition i) => !i.Elective || _sim.Surgery.ElectivesOpen;

    // ---------------------------------------------------------------- scheduling

    private IEnumerable<(int start, int end)> Sessions() =>
        Cfg.Sessions.Where(s => s.Count >= 4).Select(s => (s[0] * 60 + s[1], s[2] * 60 + s[3]));

    private int LengthFor(ClinicDefinition c, AppointmentType t) => t == AppointmentType.New ? c.NewMinutes : c.FollowUpMinutes;

    /// <summary>
    /// Finds the earliest free slot for a referral: in a working clinic room of the right clinic whose day doctor is
    /// employed, inside a session, not overlapping another appointment in that room. Routine referrals leave the next
    /// few days free for urgent ones.
    /// </summary>
    public bool TrySchedule(OutpatientReferral r)
    {
        if (!_sim.Db.Clinics.TryGetValue(r.ClinicId, out var c) || !ClinicOpen(c.Id)) return false;
        int len = LengthFor(c, r.Type);
        int nowMinute = _sim.Clock.Hour * 60 + _sim.Clock.Minute;
        int first = Math.Max(Today + Cfg.EarliestDays.GetValueOrDefault(UrgencyKey(r.Urgency), 0), r.EarliestDay);
        var rooms = ClinicRooms(c).Select(room => (room, doctor: RoomDoctor(room))).Where(x => x.doctor != null).ToList();
        if (rooms.Count == 0) return false;
        for (int day = first; day <= Today + Cfg.HorizonDays; day++)
        {
            (Room room, StaffMember doc, int start)? best = null;
            long dayStart = (day - 1) * (long)SimulationClock.SecondsPerDay;
            foreach (var (room, doctor) in rooms)
            {
                // Not with a doctor who is off sick that day.
                if (doctor!.SickUntil > dayStart + 9 * 3600L || (day == Today && DoctorAbsentToday(doctor))) continue;
                var booked = St.Appointments.Where(a => a.RoomId == room.Id && a.Day == day && a.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.Rescheduled))
                    .Select(a => (a.Start, End: a.Start + a.Minutes)).OrderBy(a => a.Start).ToList();
                foreach (var (sStart, sEnd) in Sessions())
                {
                    int t = sStart;
                    if (day == Today) t = Math.Max(t, RoundUp(nowMinute + 45, 5));
                    while (t + len <= sEnd)
                    {
                        var clash = booked.FirstOrDefault(b => b.Start < t + len && t < b.End);
                        if (clash == default) break;
                        t = clash.End;
                    }
                    if (t + len > sEnd) continue;
                    if (best == null || t < best.Value.start) best = (room, doctor!, t);
                    break;
                }
            }
            if (best == null) continue;
            var a = new Appointment
            {
                Id = _sim.State.AllocateId(), ReferralId = r.Id, Name = r.Name, Age = r.Age, Gender = r.Gender, ClinicId = r.ClinicId,
                Source = r.Source, Urgency = r.Urgency, Type = r.Type, IllnessId = r.IllnessId, Reason = r.Reason, ReferredAt = r.ReferredAt,
                Reschedules = r.Reschedules, Day = day, Start = best.Value.start, Minutes = len, RoomId = best.Value.room.Id,
                DoctorId = best.Value.doc.Id, Status = AppointmentStatus.Scheduled
            };
            St.Appointments.Add(a);
            St.Referrals.Remove(r);
            _sim.State.Stats.OpBooked++;
            return true;
        }
        return false;
    }

    private static int RoundUp(int v, int step) => (v + step - 1) / step * step;

    private void ScheduleWaitingList()
    {
        foreach (var r in St.Referrals.OrderByDescending(r => r.Urgency).ThenBy(r => r.ReferredAt).ToList()) TrySchedule(r);
    }

    /// <summary>At the start of the day: clinics whose room or doctor is gone or off sick are rescheduled.</summary>
    private void CheckTodaysClinics()
    {
        foreach (var a in St.Appointments.Where(a => a.Day == Today && a.Status == AppointmentStatus.Scheduled).ToList())
        {
            var room = _sim.RoomById(a.RoomId);
            var doctor = _sim.State.Staff.FirstOrDefault(s => s.Id == a.DoctorId);
            bool ok = room != null && room.Status == RoomStatus.Operational && doctor != null && doctor.RoomId == a.RoomId && !DoctorAbsentToday(doctor);
            if (ok) continue;
            if (doctor == null || doctor.RoomId != a.RoomId)
            {
                // Another doctor now runs that room: they take the list over.
                var replacement = room == null ? null : RoomDoctor(room);
                if (replacement != null && !DoctorAbsentToday(replacement) && room!.Status == RoomStatus.Operational) { a.DoctorId = replacement.Id; continue; }
            }
            Reschedule(a, "the clinic was cancelled");
        }
    }

    private void Reschedule(Appointment a, string why)
    {
        a.Status = AppointmentStatus.Rescheduled;
        a.Outcome = $"Rescheduled: {why}";
        _sim.State.Stats.OpCancelledByHospital++;
        var r = new OutpatientReferral
        {
            Id = _sim.State.AllocateId(), Name = a.Name, Age = a.Age, Gender = a.Gender, ClinicId = a.ClinicId, Source = a.Source,
            Urgency = a.Urgency, Type = a.Type, IllnessId = a.IllnessId, Reason = a.Reason, ReferredAt = a.ReferredAt,
            Reschedules = a.Reschedules + 1, EarliestDay = Today + 1
        };
        St.Referrals.Add(r);
        TrySchedule(r);
    }

    // ---------------------------------------------------------------- minute update

    public void UpdateMinute()
    {
        // A&E nurses booking follow-ups work even before the department exists (they fall back to a request letter).
        foreach (var p in _sim.State.Patients)
            if (p.State == PatientState.BookingFollowUp && _sim.Tasks.ById(p.TaskId) == null) CreateBookingTask(p);

        // Sleep studies run overnight, outside clinic hours.
        SpawnSleepers();
        foreach (var p in _sim.State.Patients.ToList())
        {
            if (p.State == PatientState.OpToSleepStudy) UpdateToSleep(p);
            else if (p.State == PatientState.OpSleepStudy) UpdateSleeping(p);
        }
        if (!Open) return;
        if (_sim.Clock.Hour >= 6 && St.LastPlannedDay != Today)
        {
            St.LastPlannedDay = Today;
            CheckTodaysClinics();
            GpReferrals();
            ScheduleWaitingList();
            WaitingListReputation();
            // Old history is trimmed so saves stay small.
            St.Appointments.RemoveAll(a => a.Day < Today - 14);
        }
        SpawnArrivals();
        foreach (var p in _sim.State.Patients.ToList())
        {
            switch (p.State)
            {
                case PatientState.OpArriving: UpdateArriving(p); break;
                case PatientState.OpQueue: UpdateQueue(p); break;
                case PatientState.OpCheckingIn: if (_sim.Tasks.ById(p.TaskId) == null) { ReleaseDesk(p); p.State = PatientState.OpQueue; } break;
                case PatientState.OpToWaiting: UpdateToWaiting(p); break;
                case PatientState.OpWaiting: UpdateWaiting(p); break;
                case PatientState.OpToClinic: UpdateToClinic(p); break;
                case PatientState.OpConsulting: if (_sim.Tasks.ById(p.TaskId) == null) CreateConsult(p); break;
                case PatientState.OpToTest: UpdateToTest(p); break;
                case PatientState.OpTest: if (_sim.Tasks.ById(p.TaskId) == null) CreateTest(p); break;
            }
        }
        CloseClinics();
    }

    private void WaitingListReputation()
    {
        int breaches = St.Referrals.Count(r => (Now - r.ReferredAt) / (double)SimulationClock.SecondsPerDay > Cfg.TargetDays.GetValueOrDefault(UrgencyKey(r.Urgency), 18))
                     + St.Appointments.Count(a => a.Status == AppointmentStatus.Scheduled
                         && (a.StartsAt - a.ReferredAt) / (double)SimulationClock.SecondsPerDay > Cfg.TargetDays.GetValueOrDefault(UrgencyKey(a.Urgency), 18) && a.Day >= Today);
        if (breaches > 0) _sim.State.Reputation = Math.Max(0, _sim.State.Reputation - Math.Min(2, 0.1 * breaches));
    }

    // ---------------------------------------------------------------- the visit

    private void SpawnArrivals()
    {
        foreach (var a in St.Appointments.Where(a => a.Day == Today && a.Status == AppointmentStatus.Scheduled && a.PatientId == 0).ToList())
        {
            // Each appointment gets its own arrival time, from the id so it stays the same after a reload.
            int early = Cfg.ArriveEarlyMinutesMin + a.Id % Math.Max(1, Cfg.ArriveEarlyMinutesMax - Cfg.ArriveEarlyMinutesMin + 1);
            if (a.Id % 10 == 0) early = -10; // a few run late
            if (Now < a.StartsAt - early * 60L) continue;
            if (_sim.Rng.Chance(Cfg.DidNotAttendChance))
            {
                a.Status = AppointmentStatus.DidNotAttend;
                a.Outcome = "Did not attend";
                _sim.State.Stats.OpDidNotAttend++;
                // Most people who miss an appointment are offered one more.
                if (a.Reschedules == 0 && _sim.Rng.Chance(0.7))
                    AddReferral(a.Name, a.Age, a.Gender, a.ClinicId, a.Source, a.Urgency, a.Type, a.IllnessId, a.Reason, Today + 1).Reschedules = 1;
                continue;
            }
            Spawn(a);
        }
    }

    private void Spawn(Appointment a)
    {
        var illness = _sim.Db.Illnesses.GetValueOrDefault(a.IllnessId) ?? _sim.Db.Illnesses.Values.First();
        var p = new Patient
        {
            Id = _sim.State.AllocateId(), Name = a.Name, Age = a.Age, Gender = a.Gender, IllnessId = illness.Id, Severity = "mild",
            Condition = 90, ArrivalSource = ArrivalSource.OutpatientAppointment, AttendanceCharged = true, DepartmentId = Dept,
            AppointmentId = a.Id, Standing = true
        };
        if (a.Type == AppointmentType.FollowUp) { p.DiagnosisIllnessId = illness.Id; p.DiagnosisConfidence = 1; }
        _sim.Arrivals.RollSymptoms(p, illness);
        p.KnownSymptoms.AddRange(p.TrueSymptoms.Where(s => _sim.Db.Symptoms[s].Kind == "reported"));
        var e = _sim.SiteEntrance;
        _sim.Movement.Place(p, new TilePos(e.X + _sim.Rng.Range(-2, 3), e.Y));
        p.State = PatientState.OpArriving;
        p.ArrivedAt = Now;
        p.StateSince = Now;
        var clinic = _sim.Db.Clinics[a.ClinicId];
        string kind = a.Type == AppointmentType.New ? "new" : "follow-up";
        p.History.Add(new HistoryEntry { Time = Now, Text = $"Arrived for a {kind} {clinic.Name} appointment at {Hhmm(a.Start)} ({SourceName(a.Source)} referral: {a.Reason})" });
        _sim.State.Patients.Add(p);
        _sim.Events.Publish(new PatientArrivedEvent(p.Id));
        a.PatientId = p.Id;
    }

    private static string Hhmm(int minutes) => $"{minutes / 60:00}:{minutes % 60:00}";

    private Appointment? ApptOf(Patient p) => p.AppointmentId == 0 ? null : St.Appointments.FirstOrDefault(a => a.Id == p.AppointmentId);

    private FurnitureDefinition Def(FurnitureInstance f) => _sim.Db.Furniture[f.DefId];

    private TilePos UserTile(FurnitureInstance f) => FurnitureGeometry.AccessTile(Def(f), f, "user") ?? new TilePos(f.X, f.Y);

    private void UpdateArriving(Patient p)
    {
        if (p.HasTarget && !p.Stuck) return;
        var reception = _sim.RoomsWithFunction("op_reception", operationalOnly: true).FirstOrDefault();
        if (reception == null) { CancelVisit(p, "Outpatients Reception was closed"); return; }
        if (_sim.Grid.RoomIdAt(p.Tile.X, p.Tile.Y) == reception.Id || p.Stuck)
        {
            p.State = PatientState.OpQueue;
            p.StateSince = Now;
            p.RoomId = reception.Id;
            return;
        }
        var spot = _sim.FindStandingTile(reception);
        if (spot.HasValue) AE.Walk(p, spot.Value);
    }

    private void UpdateQueue(Patient p)
    {
        if (p.HasTarget) return;
        var desk = _sim.FurnitureById(p.FurnitureId);
        if (desk == null)
        {
            // Next free reception desk with its receptionist at it.
            foreach (var room in _sim.RoomsWithFunction("op_reception", operationalOnly: true))
            {
                desk = _sim.FurnitureIn(room.Id).FirstOrDefault(f => f.OccupantId == 0 && Def(f).Tags.Contains("reception_desk"));
                if (desk != null) break;
            }
            if (desk == null) return;
            // Earliest arrival first.
            var ahead = _sim.State.Patients.Any(o => o.State == PatientState.OpQueue && o.FurnitureId == 0 && o.ArrivedAt < p.ArrivedAt);
            if (ahead) return;
            desk.OccupantId = p.Id;
            p.FurnitureId = desk.Id;
            AE.Walk(p, UserTile(desk));
            return;
        }
        if (p.Tile != UserTile(desk) && !p.Stuck) { AE.Walk(p, UserTile(desk)); return; }
        var task = _sim.Tasks.Create(TaskType.OpCheckIn, p.Id, Cfg.CheckInMinutes, 3, p.Tile, stationRoomId: desk.RoomId, stationFurnitureId: desk.Id);
        p.TaskId = task.Id;
        p.State = PatientState.OpCheckingIn;
        p.StateSince = Now;
    }

    private void ReleaseDesk(Patient p)
    {
        var f = _sim.FurnitureById(p.FurnitureId);
        if (f != null && f.OccupantId == p.Id) f.OccupantId = 0;
        p.FurnitureId = 0;
    }

    private void UpdateToWaiting(Patient p)
    {
        if (p.HasTarget && !p.Stuck) return;
        var seat = _sim.FurnitureById(p.FurnitureId);
        if (seat != null && (p.Tile == new TilePos(seat.X, seat.Y) || p.Stuck))
        {
            p.Standing = false;
            p.State = PatientState.OpWaiting;
            p.StateSince = Now;
            return;
        }
        if (seat == null)
        {
            var room = _sim.RoomsWithFunction("op_waiting", operationalOnly: true).FirstOrDefault();
            if (room == null) { p.State = PatientState.OpWaiting; return; }
            seat = _sim.FurnitureIn(room.Id).Where(f => f.OccupantId == 0 && Def(f).Tags.Contains("seat"))
                .OrderBy(f => Math.Abs(f.X - p.Tile.X) + Math.Abs(f.Y - p.Tile.Y)).FirstOrDefault();
            p.RoomId = room.Id;
            if (seat == null)
            {
                // No seat: stands, and minds.
                p.SatisfactionAdjust -= 6;
                var spot = _sim.FindStandingTile(room);
                if (spot.HasValue) AE.Walk(p, spot.Value);
                p.Standing = true;
                p.State = PatientState.OpWaiting;
                p.StateSince = Now;
                return;
            }
            seat.OccupantId = p.Id;
            p.FurnitureId = seat.Id;
        }
        AE.Walk(p, new TilePos(seat.X, seat.Y));
    }

    private void UpdateWaiting(Patient p)
    {
        var a = ApptOf(p);
        if (a == null) { CancelVisit(p, "the appointment was lost"); return; }
        if (p.Standing && !p.HasTarget && p.FurnitureId == 0 && _sim.Clock.Minute % 5 == 0) { p.State = PatientState.OpToWaiting; return; }
        if (Now < a.StartsAt - 10 * 60L) return;
        var room = _sim.RoomById(a.RoomId);
        if (room == null || room.Status != RoomStatus.Operational) { CancelVisit(p, "the clinic room was closed"); return; }
        // One patient in the room at a time.
        if (_sim.State.Patients.Any(o => o.Id != p.Id && o.State is PatientState.OpToClinic or PatientState.OpConsulting
                                        && ApptOf(o)?.RoomId == room.Id)) return;
        var doctor = _sim.State.Staff.FirstOrDefault(s => s.Id == a.DoctorId);
        if (doctor == null || doctor.RoomId != room.Id) doctor = RoomDoctor(room);
        if (doctor == null || !doctor.Available || doctor.TaskId != 0 || !_sim.StaffBehaviour.IsAtPost(doctor)) return;
        a.DoctorId = doctor.Id;
        var desk = _sim.FurnitureIn(room.Id).FirstOrDefault(f => Def(f).Tags.Contains("clinic_desk"));
        if (desk == null) return;
        long waited = (Now - Math.Max(a.StartsAt, a.CheckedInAt)) / 60;
        if (waited > 0)
        {
            _sim.State.Stats.OpClinicWaitMinutes += waited;
            if (waited > Cfg.LongWaitMinutes) p.SatisfactionAdjust -= Math.Min(25, (waited - Cfg.LongWaitMinutes) / 5.0);
        }
        _sim.State.Stats.OpClinicWaitSamples++;
        ReleaseDesk(p);
        p.Standing = true;
        p.State = PatientState.OpToClinic;
        p.StateSince = Now;
        p.RoomId = room.Id;
        AE.Walk(p, UserTile(desk));
        AE.Log(p, $"Called in to see {doctor.Name}{(waited > 5 ? $" ({waited} min after the appointment time)" : "")}");
    }

    private void UpdateToClinic(Patient p)
    {
        if (p.HasTarget && !p.Stuck) return;
        CreateConsult(p);
    }

    private void CreateConsult(Patient p)
    {
        var a = ApptOf(p);
        var room = a == null ? null : _sim.RoomById(a.RoomId);
        if (a == null || room == null) { CancelVisit(p, "the clinic room was closed"); return; }
        var desk = _sim.FurnitureIn(room.Id).FirstOrDefault(f => Def(f).Tags.Contains("clinic_desk"));
        if (desk == null) { CancelVisit(p, "the clinic room was closed"); return; }
        var task = _sim.Tasks.Create(TaskType.OpConsult, p.Id, a.Minutes, 3, p.Tile, stationRoomId: room.Id, stationFurnitureId: desk.Id, roleId: _sim.Db.Clinics[a.ClinicId].RoleId);
        p.TaskId = task.Id;
        p.State = PatientState.OpConsulting;
        p.StateSince = Now;
        a.Status = AppointmentStatus.InConsultation;
    }

    /// <summary>Clinics end for the day: anyone not yet seen is sent home and rebooked; the rest of the day's list is closed off.</summary>
    private void CloseClinics()
    {
        if (_sim.Clock.Hour * 60 + _sim.Clock.Minute != Cfg.ClinicCloseHour * 60 + Cfg.ClinicCloseMinute) return;
        foreach (var p in _sim.State.Patients.Where(p => p.State is PatientState.OpArriving or PatientState.OpQueue or PatientState.OpCheckingIn
                                                          or PatientState.OpToWaiting or PatientState.OpWaiting).ToList())
            CancelVisit(p, "the clinic ran out of time");
        foreach (var a in St.Appointments.Where(a => a.Day == Today && a.Status == AppointmentStatus.Scheduled && a.PatientId == 0).ToList())
            Reschedule(a, "the clinic ran out of time");
    }

    private void CancelVisit(Patient p, string why)
    {
        var a = ApptOf(p);
        if (a != null && a.Status is not (AppointmentStatus.Completed or AppointmentStatus.Rescheduled)) Reschedule(a, why);
        p.SatisfactionAdjust -= 20;
        AE.Log(p, $"Sent home without being seen: {why}. A new appointment will be sent");
        _sim.Events.Publish(new AlertEvent($"{p.Name}'s clinic appointment was cancelled: {why}", AlertLevel.Warning));
        ReleaseDesk(p);
        AE.SendHome(p);
    }

    // ---------------------------------------------------------------- tasks

    public void OnTaskStarted(WorkTask task, StaffMember staff) { }

    public void OnTaskCompleted(WorkTask task, StaffMember staff)
    {
        var p = _sim.PatientById(task.PatientId);
        if (p == null) return;
        if (p.TaskId == task.Id) p.TaskId = 0;
        switch (task.Type)
        {
            case TaskType.BookFollowUp: BookFromAE(p, staff); break;
            case TaskType.OpCheckIn:
            {
                var a = ApptOf(p);
                ReleaseDesk(p);
                if (a == null) { CancelVisit(p, "the appointment was lost"); break; }
                a.Status = AppointmentStatus.Waiting;
                a.CheckedInAt = Now;
                AE.Log(p, $"Checked in at Outpatients Reception by {staff.Name}");
                p.State = PatientState.OpToWaiting;
                p.StateSince = Now;
                break;
            }
            case TaskType.OpConsult: Consulted(p, staff); break;
            case TaskType.OpTest: TestDone(p, staff); break;
            case TaskType.SleepStudySetup:
            {
                var bed = _sim.FurnitureById(p.NextFurnitureId);
                if (bed == null) { AE.SendHome(p); break; }
                AE.HopOnto(p, bed);
                p.TreatmentFurnitureId = bed.Id;
                p.NextFurnitureId = 0;
                // Home after breakfast the next morning.
                long dayStart = (Today - 1) * (long)SimulationClock.SecondsPerDay;
                p.SleepUntil = dayStart + (_sim.Clock.Hour >= 12 ? SimulationClock.SecondsPerDay : 0) + 6 * 3600L + 30 * 60;
                p.State = PatientState.OpSleepStudy;
                p.StateSince = Now;
                AE.Log(p, $"Wired up to the sleep monitors by {staff.Name}");
                break;
            }
        }
    }

    private void Consulted(Patient p, StaffMember doctor)
    {
        var a = ApptOf(p);
        if (a == null) { AE.SendHome(p); return; }
        var clinic = _sim.Db.Clinics[a.ClinicId];
        a.Status = AppointmentStatus.Completed;
        a.SeenAt = Now;
        a.DoctorId = doctor.Id;
        var st = _sim.State.Stats;
        st.OpAttended++;
        if (a.Type == AppointmentType.New)
        {
            st.OpNewSeen++;
            _sim.Contract.OnRttClockStop((Now - a.ReferredAt) / (double)SimulationClock.SecondsPerDay, TargetDays(a.Urgency));
        }
        else st.OpFollowUpsSeen++;
        if (a.Type == AppointmentType.New)
        {
            st.OpReferralWaitDays += (a.StartsAt - a.ReferredAt) / (double)SimulationClock.SecondsPerDay;
            st.OpReferralWaitSamples++;
        }
        _sim.Finance.Earn(FinanceCategory.OutpatientActivity, a.Type == AppointmentType.New ? Cfg.NewTariff : Cfg.FollowUpTariff, Dept);
        var illness = _sim.Db.Illnesses.GetValueOrDefault(a.IllnessId);
        if (illness != null) { p.DiagnosisIllnessId = illness.Id; p.DiagnosisConfidence = 1; }

        string outcome = PickOutcome(clinic, a, illness);
        switch (outcome)
        {
            case "followUp":
                AddReferral(a.Name, a.Age, a.Gender, clinic.Id, ReferralSource.Clinic, ReferralUrgency.Routine, AppointmentType.FollowUp,
                    a.IllnessId, a.Reason, Today + clinic.FollowUpDays);
                st.OpFollowUpsBooked++;
                a.Outcome = $"Follow-up in about {clinic.FollowUpDays} days";
                break;
            case "listForSurgery":
                _sim.Surgery.AddToWaitingList(a.Name, a.Age, a.Gender, illness!.Id, Now);
                st.OpListedForSurgery++;
                a.Outcome = $"Listed for {_sim.Db.Procedures[illness.Surgery!.Procedure].Name}";
                break;
            case "investigate":
                var inv = AvailableInvestigations(clinic).Select(id => _sim.Db.Investigations[id]).ToList();
                var test = inv[_sim.Rng.Range(0, inv.Count)];
                if (test.Overnight)
                {
                    int night = BookSleepStudy(a, test);
                    a.Outcome = $"Booked for an {test.Name.ToLowerInvariant()} on day {night}";
                    break;
                }
                a.Outcome = $"Sent for {test.Name.ToLowerInvariant()} today";
                AE.Log(p, $"Seen by {doctor.Name} in the {clinic.Name}: {a.Outcome.ToLowerInvariant()}");
                p.SatisfactionAdjust += 5;
                SendForTest(p, test, clinic);
                return;
            case "refer":
                var to = clinic.ReferTo.Where(ClinicOpen).ToList();
                var target = _sim.Db.Clinics[_sim.Rng.Pick(to)];
                AddReferral(a.Name, a.Age, a.Gender, target.Id, ReferralSource.Specialist, ReferralUrgency.Routine, AppointmentType.New,
                    target.ReferralIllnesses.Count > 0 ? _sim.Rng.Pick(target.ReferralIllnesses) : a.IllnessId, $"Referred by {clinic.Name}");
                st.OpOnwardReferrals++;
                a.Outcome = $"Referred to the {target.Name}";
                break;
            default:
                st.OpDischarged++;
                a.Outcome = "Discharged back to the GP";
                break;
        }
        AE.Log(p, $"Seen by {doctor.Name} in the {clinic.Name}: {a.Outcome.ToLowerInvariant()}");
        p.SatisfactionAdjust += 5;
        p.Outcome = outcome == "discharge" ? PatientOutcome.Recovered : PatientOutcome.FollowUpArranged;
        p.Satisfaction = _sim.Outcomes.FinalSatisfaction(p);
        AE.SendHome(p);
    }

    private string PickOutcome(ClinicDefinition c, Appointment a, IllnessDefinition? illness)
    {
        if (a.Type == AppointmentType.FollowUp)
            return _sim.Rng.Chance(Cfg.FollowUpDischargeChance) ? "discharge" : "followUp";
        var options = c.Outcomes.Where(kv => kv.Value > 0 && kv.Key switch
        {
            "listForSurgery" => illness?.Surgery != null && illness.Elective && _sim.Surgery.ElectivesOpen,
            "refer" => c.ReferTo.Any(ClinicOpen),
            "investigate" => AvailableInvestigations(c).Any(),
            _ => true
        }).ToList();
        if (options.Count == 0) return "discharge";
        // A surgical patient who has the condition is listed far more often than not.
        return _sim.Rng.PickWeighted(options, kv => kv.Key == "listForSurgery" ? kv.Value * 1.5 : kv.Value).Key;
    }

    // ---------------------------------------------------------------- follow-ups from A&E and the wards

    /// <summary>A&amp;E has decided on a clinic follow-up: true when a nurse will book it (the patient waits on their bed).</summary>
    public bool StartAEBooking(Patient p, string clinicId)
    {
        if (!ClinicOpen(clinicId)) return false;
        p.BookingClinicId = clinicId;
        AE.SetState(p, PatientState.BookingFollowUp);
        CreateBookingTask(p);
        return true;
    }

    private void CreateBookingTask(Patient p)
    {
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        var tile = bed != null ? AE.BedsideTile(bed) : p.Tile;
        var task = _sim.Tasks.Create(TaskType.BookFollowUp, p.Id, Cfg.AeBookingMinutes, 4, tile, departmentId: "ae", staffKind: "nurse");
        p.TaskId = task.Id;
    }

    private void BookFromAE(Patient p, StaffMember nurse)
    {
        var clinicId = p.BookingClinicId;
        var clinic = _sim.Db.Clinics.GetValueOrDefault(clinicId);
        bool correct = p.DiagnosisIllnessId == p.IllnessId;
        if (clinic != null)
        {
            var urgency = p.DiagnosisIllnessId is "fractured_ankle" or "fractured_wrist" || p.TriageCategory <= 2 ? ReferralUrgency.Urgent : ReferralUrgency.Routine;
            var r = AddReferral(p.Name, p.Age, p.Gender, clinic.Id, ReferralSource.AE, urgency, AppointmentType.New, p.DiagnosisIllnessId,
                $"A&E follow-up: {_sim.Db.Illnesses[p.DiagnosisIllnessId].Name}");
            var appt = St.Appointments.FirstOrDefault(a => a.ReferralId == r.Id);
            _sim.State.Stats.OpAeBookings++;
            AE.Log(p, appt != null
                ? $"{nurse.Name} booked a {clinic.Name} appointment for day {appt.Day} at {Hhmm(appt.Start)}"
                : $"{nurse.Name} added them to the {clinic.Name} waiting list (no free appointment yet)");
        }
        if (!correct) _sim.Outcomes.ScheduleBounceBack(p);
        AE.Finish(p, PatientOutcome.FollowUpArranged, paid: true);
    }

    /// <summary>A ward or post-op discharge: the ward books a clinic follow-up when the illness has one.</summary>
    public void OnWardDischarge(Patient p, IllnessDefinition? illness)
    {
        if (illness == null || illness.WardFollowUpClinic == "" || !ClinicOpen(illness.WardFollowUpClinic)) return;
        if (!_sim.Rng.Chance(Cfg.WardFollowUpChance)) return;
        var clinic = _sim.Db.Clinics[illness.WardFollowUpClinic];
        AddReferral(p.Name, p.Age, p.Gender, clinic.Id, ReferralSource.Ward, ReferralUrgency.Urgent, AppointmentType.FollowUp, illness.Id,
            $"After a hospital stay: {illness.Name}", Today + Math.Max(3, clinic.FollowUpDays / 2));
        _sim.State.Stats.OpWardBookings++;
        AE.Log(p, $"{clinic.Name} follow-up requested");
    }

    /// <summary>Leaves the reception desk or seat (died, or sent home some other way).</summary>
    public void Release(Patient p)
    {
        if (!IsOutpatientState(p.State)) return;
        ReleaseDesk(p);
        foreach (var id in new[] { p.NextFurnitureId, p.TreatmentFurnitureId })
            if (_sim.FurnitureById(id) is { } f && f.OccupantId == p.Id) f.OccupantId = 0;
    }

    // ---------------------------------------------------------------- tests in specialist rooms

    private IEnumerable<string> AvailableInvestigations(ClinicDefinition c) =>
        c.Investigations.Where(id => _sim.Db.Investigations.TryGetValue(id, out var inv)
            && _sim.State.Rooms.Any(r => r.DefId == inv.RoomId && r.Status == RoomStatus.Operational
                                         && (inv.Overnight || _sim.State.Staff.Any(s => s.RoomId == r.Id && s.Shift == "day"))));

    private void SendForTest(Patient p, InvestigationDefinition test, ClinicDefinition clinic)
    {
        var room = _sim.State.Rooms.Where(r => r.DefId == test.RoomId && r.Status == RoomStatus.Operational)
            .OrderBy(r => _sim.State.Patients.Count(o => o.State is PatientState.OpToTest or PatientState.OpTest && o.RoomId == r.Id)).First();
        p.InvestigationId = test.Id;
        p.InvestigationClinicId = clinic.Id;
        p.RoomId = room.Id;
        p.State = PatientState.OpToTest;
        p.StateSince = Now;
        // Sit or lie on the test furniture when it is free (a chemo chair, the endoscopy trolley), otherwise stand.
        var seat = test.PatientTag == "" ? null : _sim.FurnitureIn(room.Id)
            .FirstOrDefault(f => f.OccupantId == 0 && _sim.Db.Furniture[f.DefId].Tags.Contains(test.PatientTag));
        if (seat != null)
        {
            seat.OccupantId = p.Id;
            p.TreatmentFurnitureId = seat.Id;
            AE.Walk(p, AE.BedsideTile(seat));
            return;
        }
        var spot = _sim.FindStandingTile(room);
        if (spot.HasValue) AE.Walk(p, spot.Value);
    }

    private void UpdateToTest(Patient p)
    {
        if (p.HasTarget && !p.Stuck) return;
        CreateTest(p);
    }

    private void CreateTest(Patient p)
    {
        var room = _sim.RoomById(p.RoomId);
        var test = _sim.Db.Investigations.GetValueOrDefault(p.InvestigationId);
        if (room == null || test == null || room.Status != RoomStatus.Operational)
        {
            AE.Log(p, "The test room was closed: the test will be rebooked at the next appointment");
            AE.SendHome(p);
            return;
        }
        var target = p.Tile;
        if (_sim.FurnitureById(p.TreatmentFurnitureId) is { } seat && seat.OccupantId == p.Id)
        {
            AE.HopOnto(p, seat);
            target = AE.BedsideTile(seat);
        }
        var task = _sim.Tasks.Create(TaskType.OpTest, p.Id, test.Minutes, 3, target, stationRoomId: room.Id);
        p.TaskId = task.Id;
        p.State = PatientState.OpTest;
        p.StateSince = Now;
    }

    private void TestDone(Patient p, StaffMember staff)
    {
        var test = _sim.Db.Investigations[p.InvestigationId];
        var room = _sim.RoomById(p.RoomId);
        string dept = room == null ? Dept : _sim.Db.Rooms[room.DefId].DepartmentId;
        _sim.Finance.Earn(FinanceCategory.OutpatientActivity, test.Tariff, dept);
        foreach (var m in test.Medicines) _sim.Pharmacy.UseWardDose(dept, m);
        _sim.State.Stats.OpTests++;
        St.TestCounts[test.Id] = St.TestCounts.GetValueOrDefault(test.Id) + 1;
        if (_sim.FurnitureById(p.TreatmentFurnitureId) is { } used && used.OccupantId == p.Id) used.OccupantId = 0;
        p.TreatmentFurnitureId = 0;
        AE.Log(p, $"{test.Name} by {staff.Name}: {test.ResultText.ToLowerInvariant()}");
        ResultsFollowUp(p.Name, p.Age, p.Gender, p.InvestigationClinicId, p.IllnessId, test);
        p.Outcome = PatientOutcome.FollowUpArranged;
        p.Satisfaction = _sim.Outcomes.FinalSatisfaction(p);
        AE.SendHome(p);
    }

    private void ResultsFollowUp(string name, int age, string gender, string clinicId, string illnessId, InvestigationDefinition test)
    {
        if (!test.FollowUp || !_sim.Db.Clinics.TryGetValue(clinicId, out var clinic)) return;
        AddReferral(name, age, gender, clinic.Id, ReferralSource.Clinic, ReferralUrgency.Routine, AppointmentType.FollowUp, illnessId,
            $"Results: {test.Name}", Today + 3);
        _sim.State.Stats.OpFollowUpsBooked++;
    }

    /// <summary>Books the first night with a free monitored bed; returns the day number.</summary>
    private int BookSleepStudy(Appointment a, InvestigationDefinition test)
    {
        int beds = _sim.State.Rooms.Where(r => r.DefId == test.RoomId && r.Status == RoomStatus.Operational)
            .Sum(r => _sim.FurnitureIn(r.Id).Count(f => _sim.Db.Furniture[f.DefId].Tags.Contains("sleep_bed")));
        int night = Today + 1;
        while (St.SleepBookings.Count(b => b.Night == night) >= Math.Max(1, beds)) night++;
        St.SleepBookings.Add(new SleepBooking
        {
            Id = _sim.State.AllocateId(), Name = a.Name, Age = a.Age, Gender = a.Gender, ClinicId = a.ClinicId, IllnessId = a.IllnessId, Night = night
        });
        return night;
    }

    public IReadOnlyList<SleepBooking> SleepBookings => St.SleepBookings;

    private void SpawnSleepers()
    {
        if (_sim.Clock.Hour != 21 || _sim.Clock.Minute != 0) return;
        foreach (var b in St.SleepBookings.Where(b => b.Night == Today && !b.Arrived).ToList())
        {
            b.Arrived = true;
            var bed = _sim.State.Rooms.Where(r => r.DefId == "resp_sleep" && r.Status == RoomStatus.Operational)
                .SelectMany(r => _sim.FurnitureIn(r.Id)).FirstOrDefault(f => f.OccupantId == 0 && Def(f).Tags.Contains("sleep_bed"));
            if (bed == null) { b.Night = Today + 1; b.Arrived = false; continue; }
            var illness = _sim.Db.Illnesses.GetValueOrDefault(b.IllnessId) ?? _sim.Db.Illnesses.Values.First();
            var p = new Patient
            {
                Id = _sim.State.AllocateId(), Name = b.Name, Age = b.Age, Gender = b.Gender, IllnessId = illness.Id, Severity = "mild", Condition = 90,
                ArrivalSource = ArrivalSource.OutpatientAppointment, AttendanceCharged = true, DepartmentId = "respiratory",
                InvestigationId = "sleep_study", InvestigationClinicId = b.ClinicId, NextFurnitureId = bed.Id, RoomId = bed.RoomId
            };
            bed.OccupantId = p.Id;
            var e = _sim.SiteEntrance;
            _sim.Movement.Place(p, new TilePos(e.X + _sim.Rng.Range(-2, 3), e.Y));
            p.State = PatientState.OpToSleepStudy;
            p.ArrivedAt = Now;
            p.StateSince = Now;
            p.History.Add(new HistoryEntry { Time = Now, Text = "Arrived for an overnight sleep study" });
            _sim.State.Patients.Add(p);
            _sim.Events.Publish(new PatientArrivedEvent(p.Id));
            St.SleepBookings.Remove(b);
            AE.Walk(p, AE.BedsideTile(bed));
        }
    }

    private void UpdateToSleep(Patient p)
    {
        if (p.HasTarget && !p.Stuck) return;
        if (_sim.Tasks.ById(p.TaskId) != null) return;
        var bed = _sim.FurnitureById(p.NextFurnitureId);
        if (bed == null) { AE.SendHome(p); return; }
        var task = _sim.Tasks.Create(TaskType.SleepStudySetup, p.Id, _sim.Db.Investigations["sleep_study"].Minutes, 3, AE.BedsideTile(bed), stationRoomId: bed.RoomId);
        p.TaskId = task.Id;
    }

    private void UpdateSleeping(Patient p)
    {
        if (Now < p.SleepUntil) return;
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (bed != null && bed.OccupantId == p.Id) bed.OccupantId = 0;
        p.TreatmentFurnitureId = 0;
        var test = _sim.Db.Investigations["sleep_study"];
        _sim.Finance.Earn(FinanceCategory.OutpatientActivity, test.Tariff, "respiratory");
        _sim.State.Stats.OpTests++;
        St.TestCounts[test.Id] = St.TestCounts.GetValueOrDefault(test.Id) + 1;
        AE.Log(p, "Sleep study finished: recording sent to the respiratory team");
        ResultsFollowUp(p.Name, p.Age, p.Gender, p.InvestigationClinicId, p.IllnessId, test);
        p.Outcome = PatientOutcome.FollowUpArranged;
        p.Satisfaction = _sim.Outcomes.FinalSatisfaction(p);
        AE.SendHome(p);
    }

    // ---------------------------------------------------------------- capacity and reporting

    /// <summary>Appointment minutes a clinic can offer on a normal day (rooms with a day doctor × session time).</summary>
    public int CapacityMinutes(ClinicDefinition c) =>
        ClinicRooms(c).Count(r => RoomDoctor(r) != null) * Sessions().Sum(s => s.end - s.start);

    /// <summary>New-patient slots per day if the whole day were new appointments.</summary>
    public int CapacitySlots(ClinicDefinition c) => CapacityMinutes(c) / Math.Max(1, c.NewMinutes);

    public double Utilisation(ClinicDefinition c, int day)
    {
        int cap = CapacityMinutes(c);
        if (cap == 0) return 0;
        int used = St.Appointments.Where(a => a.ClinicId == c.Id && a.Day == day && a.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.Rescheduled))
            .Sum(a => a.Minutes);
        return Math.Min(1, used / (double)cap);
    }

    public IEnumerable<Appointment> AppointmentsOn(int day) => St.Appointments.Where(a => a.Day == day).OrderBy(a => a.Start).ThenBy(a => a.RoomId);

    public IReadOnlyList<OutpatientReferral> WaitingList => St.Referrals;

    public double WaitDays(OutpatientReferral r) => (Now - r.ReferredAt) / (double)SimulationClock.SecondsPerDay;

    public double TargetDays(ReferralUrgency u) => Cfg.TargetDays.GetValueOrDefault(UrgencyKey(u), 18);

    public List<string> Summary()
    {
        var st = _sim.State.Stats;
        var today = AppointmentsOn(Today).ToList();
        var lines = new List<string>
        {
            $"Today: {today.Count(a => a.Status != AppointmentStatus.Rescheduled)} appointments, {today.Count(a => a.Status == AppointmentStatus.Waiting)} waiting, " +
            $"{today.Count(a => a.Status == AppointmentStatus.InConsultation)} in consultation, {today.Count(a => a.Status == AppointmentStatus.Completed)} seen, " +
            $"{today.Count(a => a.Status == AppointmentStatus.DidNotAttend)} did not attend",
            $"Waiting list: {St.Referrals.Count} not yet booked; {St.Appointments.Count(a => a.Status == AppointmentStatus.Scheduled && a.Day > Today)} booked for later days",
            $"Seen: {st.OpAttended} ({st.OpNewSeen} new, {st.OpFollowUpsSeen} follow-up). Average wait from referral {(st.OpReferralWaitSamples == 0 ? 0 : st.OpReferralWaitDays / st.OpReferralWaitSamples):0.0} days; " +
            $"in clinic {(st.OpClinicWaitSamples == 0 ? 0 : (double)st.OpClinicWaitMinutes / st.OpClinicWaitSamples):0} min",
            $"Referrals: {st.OpReferrals} (A&E {st.OpAeBookings}, wards {st.OpWardBookings}). Listed for surgery {st.OpListedForSurgery}, referred on {st.OpOnwardReferrals}, " +
            $"discharged {st.OpDischarged}. Did not attend {st.OpDidNotAttend}; cancelled by the hospital {st.OpCancelledByHospital}"
        };
        return lines;
    }

    public List<string> PatientLines(Patient p)
    {
        var lines = new List<string>();
        if (p.InvestigationId != "" && _sim.Db.Investigations.TryGetValue(p.InvestigationId, out var test))
        {
            string where = _sim.Db.Rooms.TryGetValue(test.RoomId, out var rd) ? rd.Name : "";
            lines.Add(p.State == PatientState.OpSleepStudy
                ? $"{test.Name} in the {where}: monitored overnight until {Hhmm((int)(p.SleepUntil % SimulationClock.SecondsPerDay / 60))}"
                : $"Sent for {test.Name.ToLowerInvariant()} in the {where} ({test.Minutes} min)");
        }
        var a = ApptOf(p);
        if (a == null) return lines;
        var clinic = _sim.Db.Clinics[a.ClinicId];
        var doctor = _sim.State.Staff.FirstOrDefault(s => s.Id == a.DoctorId);
        lines.Add($"{clinic.Name}, {(a.Type == AppointmentType.New ? "new patient" : "follow-up")}, {Hhmm(a.Start)} ({a.Minutes} min){(doctor != null ? $" with {doctor.Name}" : "")}");
        lines.Add($"{UrgencyName(a.Urgency)} {SourceName(a.Source)} referral: {a.Reason}. Waited {(a.StartsAt - a.ReferredAt) / (double)SimulationClock.SecondsPerDay:0} days for this appointment");
        lines.Add($"Status: {StatusName(a.Status)}{(a.Outcome != "" ? $". {a.Outcome}" : "")}");
        return lines;
    }
}
