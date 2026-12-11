using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Outpatients;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// Outpatient management: today's clinics at a glance, the clinic calendars (day or week, with clinic, doctor,
/// room and status filters), the referral waiting lists, and clinic performance.
/// </summary>
public partial class OutpatientsWindow : GameWindow
{
    private readonly Simulation _sim;
    private readonly RichTextLabel _text = Ui.Rich(470);
    private readonly Dictionary<string, Button> _tabs = new();
    private readonly HBoxContainer _calendarBar = Ui.HBox(6);
    private readonly OptionButton _clinic = new(), _doctor = new(), _room = new(), _status = new();
    private readonly Label _dayLabel = Ui.Label("", 14);
    private string _tab = "overview";
    private int _day;
    private bool _week;
    private readonly List<string> _clinicIds = new();
    private readonly List<int> _doctorIds = new(), _roomIds = new();

    private static readonly (string Id, string Name, string Tip)[] Tabs =
    {
        ("overview", "Overview", "Today's clinics and the waiting list"),
        ("calendar", "Clinic calendar", "Appointments by day or week"),
        ("referrals", "Referrals", "Referrals waiting for an appointment"),
        ("performance", "Performance", "Utilisation, capacity and waiting times"),
    };

    public OutpatientsWindow(Simulation sim) : base("Outpatients", new Vector2(1000, 640))
    {
        _sim = sim;
        _day = sim.Clock.Day;
        var bar = Ui.HBox(6);
        foreach (var (id, name, tip) in Tabs)
        {
            string tab = id;
            var b = Ui.Button(name, () => ShowTab(tab), tip);
            b.ToggleMode = true;
            _tabs[id] = b;
            bar.AddChild(b);
        }
        Body.AddChild(bar);

        _calendarBar.AddChild(Ui.Button("◀", () => { _day = System.Math.Max(1, _day - (_week ? 7 : 1)); Refresh(); }, "Earlier"));
        _calendarBar.AddChild(_dayLabel);
        _calendarBar.AddChild(Ui.Button("▶", () => { _day += _week ? 7 : 1; Refresh(); }, "Later"));
        _calendarBar.AddChild(Ui.Button("Today", () => { _day = _sim.Clock.Day; Refresh(); }, "Back to today"));
        var weekBtn = Ui.Button("Week", () => { }, "Switch between a day and a week view");
        weekBtn.ToggleMode = true;
        weekBtn.Toggled += on => { _week = on; Refresh(); };
        _calendarBar.AddChild(weekBtn);

        _clinic.AddItem("All clinics");
        _clinicIds.Add("");
        foreach (var c in sim.Db.Clinics.Values.OrderBy(c => c.Name)) { _clinic.AddItem(c.Name); _clinicIds.Add(c.Id); }
        _doctor.AddItem("All doctors");
        _doctorIds.Add(0);
        var clinicRooms = sim.Db.Clinics.Values.Select(c => c.RoomId).ToHashSet();
        foreach (var r in sim.State.Rooms.Where(r => clinicRooms.Contains(r.DefId)))
        {
            _room.AddItem($"{sim.Db.Rooms[r.DefId].Name} {RoomLabel(r.Id).Replace("Room ", "")}");
            _roomIds.Add(r.Id);
            foreach (var s in sim.State.Staff.Where(s => s.RoomId == r.Id && s.RoleId == (sim.Outpatients.ClinicOfRoom(r)?.RoleId ?? "doctor")))
            {
                _doctor.AddItem(s.Name);
                _doctorIds.Add(s.Id);
            }
        }
        _room.AddItem("All rooms");
        _roomIds.Add(0);
        _room.Select(_roomIds.Count - 1);
        _status.AddItem("Any status");
        foreach (var st in System.Enum.GetValues<AppointmentStatus>()) _status.AddItem(OutpatientSystem.StatusName(st));
        foreach (var o in new[] { _clinic, _doctor, _room, _status })
        {
            o.ItemSelected += _ => Refresh();
            _calendarBar.AddChild(o);
        }
        Body.AddChild(_calendarBar);
        Body.AddChild(_text);
        ShowTab("overview");
    }

    public string CurrentTab => _tab;

    /// <summary>"Room 2" style label: the room's number among clinic rooms of the same kind.</summary>
    private string RoomLabel(int roomId)
    {
        var room = _sim.RoomById(roomId);
        if (room == null) return "-";
        int n = _sim.State.Rooms.Where(r => r.DefId == room.DefId).OrderBy(r => r.Id).ToList().FindIndex(r => r.Id == roomId) + 1;
        return $"Room {n}";
    }

    public void ShowTab(string id)
    {
        _tab = id;
        foreach (var (key, b) in _tabs) b.SetPressedNoSignal(key == id);
        _calendarBar.Visible = id == "calendar";
        Refresh();
    }

    public override void Refresh()
    {
        var sb = new System.Text.StringBuilder();
        if (!_sim.Departments.IsUnlocked(OutpatientSystem.Dept))
            sb.Append("Outpatients has not unlocked yet. See the Departments screen for its milestones.\n");
        else if (!_sim.Outpatients.Open)
            sb.Append($"[color={Ui.Hex(Ui.Warn)}]Outpatients is not operational: build an Outpatients Reception (with a receptionist) and an Outpatients Waiting Room, then clinic rooms with a doctor of the right speciality.[/color]\n\n");
        switch (_tab)
        {
            case "calendar": Calendar(sb); break;
            case "referrals": Referrals(sb); break;
            case "performance": Performance(sb); break;
            default: Overview(sb); break;
        }
        string text = sb.ToString();
        if (_text.Text != text) _text.Text = text;
    }

    private void Overview(System.Text.StringBuilder sb)
    {
        var st = _sim.State.Stats;
        var today = _sim.Outpatients.AppointmentsOn(_sim.Clock.Day).ToList();
        int Count(AppointmentStatus s) => today.Count(a => a.Status == s);
        sb.Append("[b]Today[/b]\n[table=2]");
        void Row(string k, string v) => sb.Append($"[cell]{k}   [/cell][cell]{v}[/cell]");
        Row("Appointments today", today.Count(a => a.Status is not (AppointmentStatus.Rescheduled or AppointmentStatus.Cancelled)).ToString());
        Row("Still to arrive", Count(AppointmentStatus.Scheduled).ToString());
        Row("Checked in and waiting", Count(AppointmentStatus.Waiting).ToString());
        Row("In consultation", Count(AppointmentStatus.InConsultation).ToString());
        Row("Completed", Count(AppointmentStatus.Completed).ToString());
        Row("Did not attend", Count(AppointmentStatus.DidNotAttend).ToString());
        Row("Rescheduled by the hospital", Count(AppointmentStatus.Rescheduled).ToString());
        sb.Append("[/table]\n\n[b]Waiting list[/b]\n[table=2]");
        var list = _sim.Outpatients.WaitingList;
        Row("Awaiting an appointment", list.Count.ToString());
        Row("Booked for later days", _sim.State.Outpatients.Appointments.Count(a => a.Status == AppointmentStatus.Scheduled && a.Day > _sim.Clock.Day).ToString());
        Row("GP referrals received", (st.OpReferrals - st.OpAeBookings - st.OpWardBookings - st.OpFollowUpsBooked - st.OpOnwardReferrals).ToString());
        Row("Average wait, referral to appointment", st.OpReferralWaitSamples == 0 ? "-" : $"{st.OpReferralWaitDays / st.OpReferralWaitSamples:0.0} days");
        Row("Average wait in clinic", st.OpClinicWaitSamples == 0 ? "-" : $"{(double)st.OpClinicWaitMinutes / st.OpClinicWaitSamples:0} min");
        sb.Append("[/table]\n\n[b]Since opening[/b]\n");
        foreach (var line in _sim.Outpatients.Summary().Skip(2)) sb.Append(line + "\n");
    }

    private void Calendar(System.Text.StringBuilder sb)
    {
        int from = _day, to = _week ? _day + 6 : _day;
        _dayLabel.Text = _week ? $"  Days {from} to {to}  " : $"  Day {from}{(from == _sim.Clock.Day ? " (today)" : "")}  ";
        string clinic = _clinicIds[System.Math.Max(0, _clinic.Selected)];
        int doctor = _doctorIds[System.Math.Max(0, _doctor.Selected)];
        int room = _roomIds[System.Math.Max(0, _room.Selected)];
        int status = _status.Selected - 1;
        var appts = _sim.State.Outpatients.Appointments
            .Where(a => a.Day >= from && a.Day <= to && (clinic == "" || a.ClinicId == clinic) && (doctor == 0 || a.DoctorId == doctor)
                        && (room == 0 || a.RoomId == room) && (status < 0 || (int)a.Status == status))
            .OrderBy(a => a.Day).ThenBy(a => a.Start).ThenBy(a => a.RoomId).ToList();
        if (appts.Count == 0) { sb.Append($"[color={Ui.Hex(Ui.Muted)}]No appointments match.[/color]\n"); return; }
        if (_week)
        {
            sb.Append("[table=4][cell][b]Day[/b]   [/cell][cell][b]Booked[/b]   [/cell][cell][b]Urgent[/b]   [/cell][cell][b]By clinic[/b][/cell]");
            foreach (var g in appts.GroupBy(a => a.Day))
            {
                var by = string.Join(", ", g.GroupBy(a => a.ClinicId).Select(c => $"{_sim.Db.Clinics[c.Key].Name.Replace(" Clinic", "")} {c.Count()}"));
                sb.Append($"[cell]Day {g.Key}   [/cell][cell]{g.Count()}   [/cell][cell]{g.Count(a => a.Urgency != ReferralUrgency.Routine)}   [/cell][cell]{by}[/cell]");
            }
            sb.Append("[/table]\n");
            return;
        }
        sb.Append("[table=8][cell][b]Time[/b]  [/cell][cell][b]Patient[/b]  [/cell][cell][b]Clinic[/b]  [/cell][cell][b]Type[/b]  [/cell][cell][b]Referral[/b]  [/cell][cell][b]Doctor[/b]  [/cell][cell][b]Room[/b]  [/cell][cell][b]Status[/b][/cell]");
        foreach (var a in appts.Take(80))
        {
            var doc = _sim.State.Staff.FirstOrDefault(s => s.Id == a.DoctorId);
            string urgency = a.Urgency == ReferralUrgency.Routine ? "" : $" [color={Ui.Hex(a.Urgency == ReferralUrgency.VeryUrgent ? Ui.Bad : Ui.Warn)}]{OutpatientSystem.UrgencyName(a.Urgency)}[/color]";
            var col = a.Status switch
            {
                AppointmentStatus.Completed => Ui.Good, AppointmentStatus.DidNotAttend or AppointmentStatus.Rescheduled or AppointmentStatus.Cancelled => Ui.Bad,
                AppointmentStatus.Waiting or AppointmentStatus.InConsultation => Ui.Accent, _ => Ui.Muted
            };
            sb.Append($"[cell]{a.Start / 60:00}:{a.Start % 60:00}  [/cell][cell]{a.Name} (#{a.Id})  [/cell][cell]{_sim.Db.Clinics[a.ClinicId].Name.Replace(" Clinic", "")}  [/cell]");
            sb.Append($"[cell]{(a.Type == AppointmentType.New ? "New" : "Follow-up")} {a.Minutes}m  [/cell][cell]{OutpatientSystem.SourceName(a.Source)}{urgency}  [/cell]");
            sb.Append($"[cell]{doc?.Name ?? "-"}  [/cell][cell]{RoomLabel(a.RoomId)}  [/cell][cell][color={Ui.Hex(col)}]{OutpatientSystem.StatusName(a.Status)}[/color][/cell]");
        }
        sb.Append("[/table]\n");
        if (appts.Count > 80) sb.Append($"[color={Ui.Hex(Ui.Muted)}]…and {appts.Count - 80} more. Use the filters to narrow the list.[/color]\n");
    }

    private void Referrals(System.Text.StringBuilder sb)
    {
        var list = _sim.Outpatients.WaitingList;
        var booked = _sim.State.Outpatients.Appointments.Where(a => a.Status == AppointmentStatus.Scheduled).ToList();
        sb.Append("[b]By clinic[/b]\n[table=6][cell][b]Clinic[/b]   [/cell][cell][b]Awaiting[/b]   [/cell][cell][b]Booked[/b]   [/cell][cell][b]GP[/b]   [/cell][cell][b]A&E[/b]   [/cell][cell][b]Urgent[/b][/cell]");
        foreach (var c in _sim.Db.Clinics.Values.OrderBy(c => c.Name))
        {
            var w = list.Where(r => r.ClinicId == c.Id).ToList();
            var b = booked.Where(a => a.ClinicId == c.Id).ToList();
            sb.Append($"[cell]{c.Name}   [/cell][cell]{w.Count}   [/cell][cell]{b.Count}   [/cell][cell]{w.Count(r => r.Source == ReferralSource.GP) + b.Count(a => a.Source == ReferralSource.GP)}   [/cell]");
            sb.Append($"[cell]{w.Count(r => r.Source == ReferralSource.AE) + b.Count(a => a.Source == ReferralSource.AE)}   [/cell][cell]{w.Count(r => r.Urgency != ReferralUrgency.Routine) + b.Count(a => a.Urgency != ReferralUrgency.Routine)}[/cell]");
        }
        sb.Append("[/table]\n\n[b]Awaiting an appointment[/b]\n");
        if (list.Count == 0) { sb.Append($"[color={Ui.Hex(Ui.Good)}]Every referral has an appointment.[/color]\n"); return; }
        sb.Append("[table=5][cell][b]Patient[/b]   [/cell][cell][b]Clinic[/b]   [/cell][cell][b]From[/b]   [/cell][cell][b]Urgency[/b]   [/cell][cell][b]Waiting[/b][/cell]");
        foreach (var r in list.OrderByDescending(r => r.Urgency).ThenBy(r => r.ReferredAt).Take(60))
        {
            double days = _sim.Outpatients.WaitDays(r);
            var col = days > _sim.Outpatients.TargetDays(r.Urgency) ? Ui.Bad : Ui.Good;
            sb.Append($"[cell]{r.Name}   [/cell][cell]{_sim.Db.Clinics[r.ClinicId].Name}   [/cell][cell]{OutpatientSystem.SourceName(r.Source)}   [/cell]");
            sb.Append($"[cell]{OutpatientSystem.UrgencyName(r.Urgency)}   [/cell][cell][color={Ui.Hex(col)}]{days:0.0} days[/color] (target {_sim.Outpatients.TargetDays(r.Urgency):0})[/cell]");
        }
        sb.Append("[/table]\n");
    }

    private void Performance(System.Text.StringBuilder sb)
    {
        int today = _sim.Clock.Day;
        sb.Append("[table=6][cell][b]Clinic[/b]   [/cell][cell][b]Rooms[/b]   [/cell][cell][b]New slots/day[/b]   [/cell][cell][b]Booked today[/b]   [/cell][cell][b]Next 7 days[/b]   [/cell][cell][b]Seen (all time)[/b][/cell]");
        foreach (var c in _sim.Db.Clinics.Values.OrderBy(c => c.Name))
        {
            int rooms = _sim.State.Rooms.Count(r => r.DefId == c.RoomId);
            double u = _sim.Outpatients.Utilisation(c, today);
            double week = Enumerable.Range(today + 1, 7).Average(d => _sim.Outpatients.Utilisation(c, d));
            int seen = _sim.State.Outpatients.Appointments.Count(a => a.ClinicId == c.Id && a.Status == AppointmentStatus.Completed);
            sb.Append($"[cell]{c.Name}   [/cell][cell]{rooms}   [/cell][cell]{_sim.Outpatients.CapacitySlots(c)}   [/cell]");
            sb.Append($"[cell]{Ui.Bar(u, u > 0.9 ? Ui.Warn : Ui.Good, 8)} {u:P0}   [/cell][cell]{Ui.Bar(week, week > 0.9 ? Ui.Warn : Ui.Good, 8)} {week:P0}   [/cell][cell]{seen}[/cell]");
        }
        sb.Append("[/table]\n\n[b]Doctors[/b]\n");
        foreach (var c in _sim.Db.Clinics.Values.OrderBy(c => c.Name))
            foreach (var r in _sim.State.Rooms.Where(r => r.DefId == c.RoomId))
            {
                var doc = _sim.State.Staff.FirstOrDefault(s => s.RoomId == r.Id && s.RoleId == c.RoleId && s.Shift == "day");
                int minutes = _sim.State.Outpatients.Appointments.Where(a => a.RoomId == r.Id && a.Day == today && a.Status is not (AppointmentStatus.Rescheduled or AppointmentStatus.Cancelled)).Sum(a => a.Minutes);
                sb.Append($"{c.Name}, {RoomLabel(r.Id).ToLowerInvariant()}: {(doc == null ? $"[color={Ui.Hex(Ui.Bad)}]no day doctor[/color]" : doc.Name)}, {minutes} min booked today\n");
            }
        var st = _sim.State.Stats;
        sb.Append("\n[b]Waiting times[/b]\n");
        sb.Append($"Average referral to appointment: {(st.OpReferralWaitSamples == 0 ? 0 : st.OpReferralWaitDays / st.OpReferralWaitSamples):0.0} days (targets: very urgent 2, urgent 7, routine 18).\n");
        int over = _sim.Outpatients.WaitingList.Count(r => _sim.Outpatients.WaitDays(r) > _sim.Outpatients.TargetDays(r.Urgency));
        sb.Append(over == 0 ? $"[color={Ui.Hex(Ui.Good)}]Nobody on the waiting list is past their target.[/color]\n"
                            : $"[color={Ui.Hex(Ui.Bad)}]{over} referrals are past their target: reputation is falling. Build another clinic room or hire another doctor.[/color]\n");
        sb.Append($"Did not attend: {st.OpDidNotAttend}. Cancelled or moved by the hospital: {st.OpCancelledByHospital}.\n");
    }
}
