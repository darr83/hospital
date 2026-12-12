using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Staff;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// HR: the workforce at a glance, retention (stay interviews, retention bonuses, counter-offers, wellbeing),
/// recruitment campaigns and vacancies, and agency cover with its monthly cap.
/// </summary>
public partial class HrWindow : GameWindow
{
    private readonly Simulation _sim;
    private readonly RichTextLabel _text = Ui.Rich(520);
    private readonly Dictionary<string, Button> _tabs = new();
    private string _tab = "workforce";
    private string _note = "";

    private static readonly (string Id, string Name, string Tip)[] Tabs =
    {
        ("workforce", "Workforce", "Headcount, vacancies, sickness, turnover and agency spend"),
        ("retention", "Retention", "Staff at risk of leaving, people working their notice, and who has left"),
        ("recruitment", "Recruitment", "Recruitment campaigns and unfilled posts"),
        ("agency", "Agency cover", "Agency and locum staff to fill gaps on each shift"),
    };

    public HrWindow(Simulation sim) : base("HR", new Vector2(980, 640))
    {
        _sim = sim;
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
        Body.AddChild(_text);
        _text.MetaClicked += meta => OnLink(meta.AsString());
        ShowTab("workforce");
    }

    public void ShowTab(string id)
    {
        _tab = id;
        _note = "";
        foreach (var (key, b) in _tabs) b.SetPressedNoSignal(key == id);
        Refresh();
    }

    private void OnLink(string link)
    {
        var parts = link.Split(':');
        (bool Ok, string Message) r = (true, "");
        switch (parts[0])
        {
            case "policy": _sim.Hr.SetPolicy(parts[1]); r = (true, "Agency policy changed"); break;
            case "cap":
                _sim.Hr.SetCap(_sim.Hr.AgencyCap + (parts[1] == "up" ? 1 : -1) * _sim.Db.Hr.AgencyCapStep);
                r = (true, $"Agency cap set to {Ui.Money(_sim.Hr.AgencyCap)} a month");
                break;
            case "campaign": r = _sim.Hr.StartCampaign(parts[1]); break;
            case "stay": r = _sim.Hr.StayInterview(int.Parse(parts[1])); break;
            case "bonus": r = _sim.Hr.RetentionBonus(int.Parse(parts[1])); break;
            case "counter": r = _sim.Hr.CounterOffer(int.Parse(parts[1])); break;
            case "wellbeing": _sim.Hr.SetWellbeing(parts[1] == "on"); r = (true, parts[1] == "on" ? "Wellbeing programme started" : "Wellbeing programme stopped"); break;
        }
        _note = r.Message == "" ? "" : $"[color={Ui.Hex(r.Ok ? Ui.Good : Ui.Bad)}]{r.Message}[/color]\n\n";
        Refresh();
    }

    private static string Link(string id, string text) => $"[url={id}][color={Ui.Hex(Ui.Accent)}]{text}[/color][/url]";
    private static string Muted(string text) => $"[color={Ui.Hex(Ui.Muted)}]{text}[/color]";

    public override void Refresh()
    {
        var sb = new System.Text.StringBuilder(_note);
        switch (_tab)
        {
            case "workforce": Workforce(sb); break;
            case "retention": Retention(sb); break;
            case "recruitment": Recruitment(sb); break;
            case "agency": Agency(sb); break;
        }
        string text = sb.ToString();
        if (_text.Text != text) _text.Text = text;
    }

    private string HrOfficeLine() => _sim.Offices.HrActive
        ? $"[color={Ui.Hex(Ui.Good)}]HR office open[/color]: stay interviews, campaigns and the wellbeing programme are available, and counter-offers succeed more often."
        : $"[color={Ui.Hex(Ui.Warn)}]No HR office yet[/color]. Agency cover, retention bonuses and counter-offers still work; build an HR office (Shared Facilities and Management) for the rest.";

    private void Workforce(System.Text.StringBuilder sb)
    {
        var hr = _sim.Hr;
        var st = _sim.State.Hr;
        var team = _sim.State.Staff.Where(s => !s.Agency).ToList();
        sb.Append("[font_size=18][b]Workforce[/b][/font_size]\n\n");
        sb.Append(HrOfficeLine() + "\n\n");
        sb.Append("[table=4]");
        void Row(string a, string b, string c = "", string d = "") => sb.Append($"[cell]{a}[/cell][cell]   {b}[/cell][cell]      {c}[/cell][cell]   {d}[/cell]");
        Row("Staff employed", team.Count.ToString(), "Agency on shift now", hr.AgencyOnShift().Count.ToString());
        Row("Doctors", team.Count(s => hr.Kind(s.RoleId) == "doctor").ToString(), "Nurses", team.Count(s => hr.Kind(s.RoleId) == "nurse").ToString());
        Row("Other staff", team.Count(s => hr.Kind(s.RoleId) == "other").ToString(), "Off sick", team.Count(s => s.Duty == StaffDuty.Sick).ToString());
        Row("Average morale", team.Count == 0 ? "-" : $"{team.Average(s => s.Morale):F0}", "Average fatigue", team.Count == 0 ? "-" : $"{team.Average(s => s.Fatigue):F0}");
        Row("Working their notice", team.Count(s => s.Leaving).ToString(), "At risk of leaving", _sim.Morale.AtRisk().Count.ToString());
        Row("Left in the last 4 weeks", hr.LeaversInWindow.ToString(), "Turnover", $"{hr.TurnoverRate:P1}");
        Row("Unfilled posts on the rota", hr.Vacancies().Count.ToString(), "Pay bill", $"{Ui.Money(team.Sum(s => s.Salary))} a year");
        Row("Agency spend this month", Ui.Money(st.AgencySpendThisMonth), "Agency shifts this month", st.AgencyShiftsThisMonth.ToString());
        sb.Append("[/table]\n\n");
        string turnover = hr.TurnoverRate > 0.05 ? $"[color={Ui.Hex(Ui.Bad)}]High turnover[/color]: every leaver means a vacancy, agency cost and a hit to the Well-led rating."
            : hr.TurnoverRate > 0.03 ? $"[color={Ui.Hex(Ui.Warn)}]Turnover is creeping up.[/color] Check the Retention tab."
            : $"[color={Ui.Hex(Ui.Good)}]Turnover is healthy.[/color]";
        sb.Append(turnover + "\n\n");
        sb.Append($"[b]Wellbeing programme[/b]: {(st.Wellbeing ? "running" : "off")}. Counselling, flexible working and a staff recognition scheme: +{_sim.Db.Hr.WellbeingMorale:0} morale for everyone, ");
        sb.Append($"{Ui.Money(_sim.Db.Hr.WellbeingCostPerStaffPerDay)} per member of staff a day ({Ui.Money(_sim.Db.Hr.WellbeingCostPerStaffPerDay * team.Count)} a day now).  ");
        if (st.Wellbeing) sb.Append(Link("wellbeing:off", "Stop it"));
        else if (_sim.Offices.HrActive) sb.Append(Link("wellbeing:on", "Start it"));
        else sb.Append(Muted("Needs an HR office."));
        sb.Append("\n\n" + Muted($"Retention so far: {st.StayInterviews} stay interviews, {st.RetentionBonuses} retention bonuses, counter-offers {st.CounterOffersWon} accepted and {st.CounterOffersLost} turned down."));
    }

    private void Retention(System.Text.StringBuilder sb)
    {
        var hr = _sim.Hr;
        sb.Append("[font_size=18][b]Retention[/b][/font_size]\n\n");
        sb.Append(HrOfficeLine() + "\n\n");

        var leaving = _sim.State.Staff.Where(s => !s.Agency && s.Leaving).ToList();
        sb.Append($"[b]Working their notice ({leaving.Count})[/b]\n");
        if (leaving.Count == 0) sb.Append(Muted("Nobody has resigned.") + "\n");
        foreach (var s in leaving)
        {
            sb.Append($"{s.Name}, {StaffMatcher.Title(_sim.Db, s)}: {s.LeavingReason.ToLowerInvariant()}.  ");
            sb.Append(hr.CanCounterOffer(s) ? Link($"counter:{s.Id}", $"Counter-offer £{hr.CounterOfferRaise(s):N0} a year more") : Muted("offer already made"));
            sb.Append('\n');
        }

        var atRisk = _sim.Morale.AtRisk();
        sb.Append($"\n[b]At risk of leaving ({atRisk.Count})[/b]  " + Muted($"morale under {_sim.Db.SharedFacilities.HrAtRiskMorale:0}") + "\n");
        if (atRisk.Count == 0) sb.Append(Muted("Nobody is unhappy enough to be at risk.") + "\n");
        else sb.Append("[table=4]");
        foreach (var s in atRisk.Take(14))
        {
            string stay = !_sim.Offices.HrActive ? Muted("stay interview needs HR") : hr.CanStayInterview(s) ? Link($"stay:{s.Id}", "Stay interview") : Muted("interviewed recently");
            string bonus = hr.CanRetentionBonus(s) ? Link($"bonus:{s.Id}", $"Retention bonus £{hr.RetentionBonusCost(s):N0}") : Muted("bonus paid");
            sb.Append($"[cell]{s.Name}, {StaffMatcher.Title(_sim.Db, s)}[/cell][cell]   morale {s.Morale:F0}: {hr.MainComplaint(s).ToLowerInvariant()}[/cell][cell]   {stay}[/cell][cell]   {bonus}[/cell]");
        }
        if (atRisk.Count > 0) sb.Append("[/table]\n");
        if (atRisk.Count > 14) sb.Append(Muted($"and {atRisk.Count - 14} more") + "\n");

        var leavers = _sim.State.Hr.Leavers.AsEnumerable().Reverse().Take(12).ToList();
        sb.Append($"\n[b]Leavers[/b]  " + Muted($"{hr.LeaversInWindow} in the last 4 weeks, turnover {hr.TurnoverRate:P1}") + "\n");
        if (leavers.Count == 0) sb.Append(Muted("Nobody has left yet."));
        else
        {
            sb.Append("[table=4]");
            foreach (var l in leavers)
                sb.Append($"[cell]Day {l.Day}[/cell][cell]   {l.Name}[/cell][cell]   {l.Title}, {l.DaysServed} days' service[/cell][cell]   {l.Reason}[/cell]");
            sb.Append("[/table]");
            var reasons = _sim.State.Hr.Leavers.GroupBy(l => l.Reason).OrderByDescending(g => g.Count()).Take(3).Select(g => $"{g.Key.ToLowerInvariant()} ({g.Count()})");
            sb.Append("\n" + Muted("Most common reasons: " + string.Join(", ", reasons)));
        }
    }

    private void Recruitment(System.Text.StringBuilder sb)
    {
        var hr = _sim.Hr;
        var cfg = _sim.Db.Hr;
        sb.Append("[font_size=18][b]Recruitment[/b][/font_size]\n\n");
        int extra = hr.ExtraCandidates("other") - (hr.CampaignRunning("other") ? cfg.CampaignExtraCandidates : 0);
        string rep = extra > 0 ? $"[color={Ui.Hex(Ui.Good)}]Your reputation ({_sim.State.Reputation:F0}) attracts an extra applicant to every search.[/color]"
            : extra < 0 ? $"[color={Ui.Hex(Ui.Bad)}]Your reputation ({_sim.State.Reputation:F0}) puts applicants off: one fewer for every search.[/color]"
            : $"Reputation {_sim.State.Reputation:F0}: applicants as normal. Above {cfg.ReputationAttractsAt:0} brings an extra one to every search.";
        sb.Append(rep + "\n\n");
        sb.Append($"[b]Recruitment campaigns[/b]  " + Muted($"{cfg.CampaignDays} days of advertising, open days and NHS Jobs listings: +{cfg.CampaignExtraCandidates} applicants per search and stronger ones") + "\n");
        foreach (var (kind, name) in new[] { ("doctor", "Doctors"), ("nurse", "Nurses"), ("other", "Other staff") })
        {
            sb.Append($"{name}: ");
            if (hr.CampaignRunning(kind)) sb.Append($"[color={Ui.Hex(Ui.Good)}]running until day {_sim.State.Hr.Campaigns[kind]}[/color]");
            else if (_sim.Offices.HrActive) sb.Append(Link($"campaign:{kind}", $"Launch ({Ui.Money(cfg.CampaignCost.GetValueOrDefault(kind))})"));
            else sb.Append(Muted("needs an HR office"));
            sb.Append('\n');
        }
        var vac = hr.Vacancies();
        sb.Append($"\n[b]Unfilled posts on the rota ({vac.Count})[/b]  " + Muted("Hire on the Staff screen. Until then, agency cover can fill them shift by shift.") + "\n");
        if (vac.Count == 0) sb.Append(Muted("Every post is covered."));
        foreach (var v in vac.Take(18)) sb.Append(v + "\n");
        if (vac.Count > 18) sb.Append(Muted($"and {vac.Count - 18} more"));
    }

    private void Agency(System.Text.StringBuilder sb)
    {
        var hr = _sim.Hr;
        var st = _sim.State.Hr;
        var cfg = _sim.Db.Hr;
        sb.Append("[font_size=18][b]Agency and locum cover[/b][/font_size]\n\n");
        sb.Append(Muted("When a post on the current shift is empty (a vacancy, someone off sick or gone), an agency worker can be booked for that shift. " +
                        $"They cost far more than your own staff (doctors {cfg.AgencyPayMultiplier.GetValueOrDefault("doctor"):0.#}x, nurses {cfg.AgencyPayMultiplier.GetValueOrDefault("nurse"):0.#}x, " +
                        $"others {cfg.AgencyPayMultiplier.GetValueOrDefault("other"):0.#}x a day's pay) and are a little slower, as they don't know the hospital.") + "\n\n");
        sb.Append("[b]Book agency staff for[/b]: ");
        sb.Append(string.Join("   ", HrSystem.Policies.Select(p => p.Id == st.AgencyPolicy ? $"[b]{p.Name}[/b]" : Link($"policy:{p.Id}", p.Name))));
        sb.Append($"\n[b]Monthly cap[/b]: {Ui.Money(hr.AgencyCap)}  {Link("cap:down", "-")}  {Link("cap:up", "+")}\n");
        double used = hr.AgencyCap <= 0 ? 1 : Math.Min(1, st.AgencySpendThisMonth / hr.AgencyCap);
        sb.Append($"Spent this month: {Ui.Bar(used, used >= 1 ? Ui.Bad : used > 0.8 ? Ui.Warn : Ui.Good, 20)} {Ui.Money(st.AgencySpendThisMonth)} on {st.AgencyShiftsThisMonth} shifts" +
                  (st.AgencySpendLastMonth > 0 ? Muted($"   (last month {Ui.Money(st.AgencySpendLastMonth)})") : "") + "\n\n");

        var gaps = hr.CurrentGaps();
        sb.Append($"[b]Gaps on this {_sim.Shifts.CurrentShift.Name.ToLowerInvariant()} shift ({gaps.Sum(g => g.Missing)})[/b]\n");
        if (gaps.Count == 0) sb.Append(Muted("Every post is filled.") + "\n");
        foreach (var g in gaps.Take(10)) sb.Append($"{g.Post}: {g.Missing} × {g.Requirement.Label}\n");
        if (gaps.Count > 10) sb.Append(Muted($"and {gaps.Count - 10} more") + "\n");

        var on = hr.AgencyOnShift();
        sb.Append($"\n[b]Agency staff on this shift ({on.Count})[/b]\n");
        if (on.Count == 0) sb.Append(Muted("None.") + "\n");
        foreach (var s in on.Take(10)) sb.Append($"{s.Name}, {StaffMatcher.Title(_sim.Db, s)}: {_sim.Assignment.AssignmentText(s)}\n");
        if (on.Count > 10) sb.Append(Muted($"and {on.Count - 10} more") + "\n");

        var log = st.AgencyLog.AsEnumerable().Reverse().Take(8).ToList();
        if (log.Count > 0)
        {
            sb.Append("\n[b]Recent bookings[/b]\n[table=4]");
            foreach (var b in log)
                sb.Append($"[cell]Day {b.Day}, {_sim.Shifts.ShiftName(b.Shift).ToLowerInvariant()}[/cell][cell]   {b.Title}[/cell][cell]   {b.Post}[/cell][cell]   {Ui.Money(b.Cost)}[/cell]");
            sb.Append("[/table]");
        }
    }
}
