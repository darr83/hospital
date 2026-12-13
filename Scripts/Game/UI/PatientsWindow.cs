using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Game.World;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Medical;
using BlueprintHospital.Sim.Patients;
using Godot;

namespace BlueprintHospital.Game.UI;

/// <summary>
/// Patients on site with what staff know so far: symptoms, test results and the list of suspected
/// illnesses with confidence. The true illness is never shown here; it appears on the record once the
/// patient has left. The player can override the doctor by ordering a test or accepting the diagnosis.
/// </summary>
public partial class PatientsWindow : GameWindow
{
    private readonly Simulation _sim;
    private readonly Button _currentTab, _recordsTab;
    private readonly VBoxContainer _page = Ui.VBox(8);
    private ItemList? _list;
    private RichTextLabel? _detail, _records;
    private OptionButton? _tests;
    private Button? _accept, _order;
    private readonly List<int> _listIds = new();
    private readonly List<string> _testIds = new();
    private string _listSignature = "", _testSignature = "";
    private int _selectedId;
    private bool _showRecords;

    public PatientsWindow(Simulation sim) : base("Patients", new Vector2(1040, 640))
    {
        _sim = sim;
        var tabs = Ui.HBox(6);
        _currentTab = Ui.Button("On site", ShowCurrent);
        _recordsTab = Ui.Button("Records", ShowRecords);
        _currentTab.ToggleMode = true;
        _recordsTab.ToggleMode = true;
        tabs.AddChild(_currentTab);
        tabs.AddChild(_recordsTab);
        Body.AddChild(tabs);
        _page.SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.AddChild(_page);
        ShowCurrent();
    }

    public void Select(int patientId)
    {
        _selectedId = patientId;
        ShowCurrent();
    }

    private void Reset(bool records)
    {
        _showRecords = records;
        _currentTab.SetPressedNoSignal(!records);
        _recordsTab.SetPressedNoSignal(records);
        Ui.Clear(_page);
        _list = null;
        _detail = null;
        _records = null;
        _tests = null;
        _listSignature = "";
        _testSignature = "";
    }

    private void ShowCurrent()
    {
        Reset(false);
        var split = Ui.HBox(10);
        split.SizeFlagsVertical = SizeFlags.ExpandFill;
        _page.AddChild(split);
        _list = new ItemList { SizeFlagsVertical = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(400, 0) };
        _list.ItemSelected += index =>
        {
            _selectedId = _listIds[(int)index];
            if (GameRoot.I.Agents is { } agents) agents.SelectedPatientId = _selectedId;
            _testSignature = "";
            _listSignature = "";
            Refresh();
        };
        split.AddChild(_list);

        var right = Ui.VBox(8);
        right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _detail = Ui.Rich(420);
        right.AddChild(_detail);
        var row = Ui.HBox(6);
        _accept = Ui.Button("Accept diagnosis now", () =>
        {
            bool ok = _sim.AEFlow.RequestDiagnoseNow(_selectedId);
            GameRoot.I.Hud!.Alert(ok ? "The doctor will commit to the leading diagnosis." : "The patient has not been examined yet, or is already diagnosed.", ok ? AlertLevel.Info : AlertLevel.Warning);
        }, "Tell the doctor to stop testing and treat the most likely illness");
        row.AddChild(_accept);
        _tests = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(_tests);
        _order = Ui.Button("Order test", () =>
        {
            if (_tests.Selected < 0 || _tests.Selected >= _testIds.Count) return;
            string id = _testIds[_tests.Selected];
            bool ok = _sim.AEFlow.RequestTest(_selectedId, id);
            GameRoot.I.Hud!.Alert(ok ? $"{_sim.Db.Tests[id].Name} will be done next." : "That test cannot be done for this patient right now.", ok ? AlertLevel.Info : AlertLevel.Warning);
        }, "Have this test done next, whatever the doctor would have chosen");
        row.AddChild(_order);
        row.AddChild(Ui.Button("Find on map", () =>
        {
            if (_sim.PatientById(_selectedId) is { } p) GameRoot.I.Camera.CentreOn(p.X, p.Y);
        }));
        right.AddChild(row);
        split.AddChild(right);
        Refresh();
    }

    /// <summary>Opens the records tab (used by the screenshot run).</summary>
    public void ShowRecordsForCapture() => ShowRecords();

    private void ShowRecords()
    {
        Reset(true);
        _records = Ui.Rich(480);
        _page.AddChild(_records);
        Refresh();
    }

    public override void Refresh()
    {
        if (_showRecords) RefreshRecords();
        else RefreshCurrent();
    }

    private static string Wait(long seconds) => seconds < 3600 ? $"{seconds / 60} min" : $"{seconds / 3600} h {seconds % 3600 / 60:00} min";

    private void RefreshCurrent()
    {
        if (_list == null || _detail == null || _tests == null) return;
        long now = _sim.State.TimeSeconds;
        var patients = _sim.State.Patients
            .OrderBy(p => p.TriageCategory == 0 ? 9 : p.TriageCategory).ThenBy(p => p.ArrivedAt).ToList();
        var rows = patients.Select(p => $"{(p.TriageCategory == 0 ? "–" : p.TriageCategory.ToString())}   {p.Name}, {p.Age}   |   {AEFlowSystem.StateText(p.State)}").ToList();
        string signature = string.Join("\n", rows) + "#" + string.Join(",", patients.Select(p => p.Id));
        if (signature != _listSignature)
        {
            _listSignature = signature;
            _list.Clear();
            _listIds.Clear();
            for (int i = 0; i < patients.Count; i++)
            {
                _list.AddItem(rows[i]);
                _listIds.Add(patients[i].Id);
                if (patients[i].Id == _selectedId) _list.Select(i);
                else _list.SetItemCustomFgColor(i, AgentLayer.TriageColors[Math.Clamp(patients[i].TriageCategory, 0, 5)].Darkened(0.35f));
            }
        }
        Title = $"Patients ({patients.Count} on site)";

        var p = _sim.PatientById(_selectedId);
        if (p == null)
        {
            string empty = patients.Count == 0 ? "No patients are on site." : "Select a patient.";
            if (_detail.Text != empty) _detail.Text = empty;
            _accept!.Disabled = true;
            _order!.Disabled = true;
            return;
        }

        var sb = new System.Text.StringBuilder();
        sb.Append($"[font_size=18][b]{p.Name}[/b][/font_size]   {(p.IsBaby ? "newborn" : p.Age.ToString())}, {p.Gender}{(p.IsBounceBack ? $"   [color={Ui.Hex(Ui.Warn)}]RETURN VISIT[/color]" : "")}\n");
        if (p.AppointmentId != 0)
            sb.Append($"Outpatient appointment, arrived {Wait(now - p.ArrivedAt)} ago.\n");
        else if (p.IsBaby)
            sb.Append($"Born here {Wait(now - p.BornAt)} ago.\n");
        else if (p.Elective)
            sb.Append($"Planned admission from the waiting list (GP referral), arrived {Wait(now - p.ArrivedAt)} ago.\n");
        else
        {
            sb.Append($"Arrived by {(p.ArrivalSource == ArrivalSource.Ambulance ? "ambulance" : "walking in")} {Wait(now - p.ArrivedAt)} ago.   ");
            sb.Append($"Triage: [b]{PatientTriageSystem.CategoryNames[Math.Clamp(p.TriageCategory, 0, 5)]}[/b]\n");
        }
        sb.Append($"Now: [b]{AEFlowSystem.StateText(p.State)}[/b] ({_sim.LocationName(p)})\n");
        var conditionColor = p.Condition < 30 ? Ui.Bad : p.Condition < 60 ? Ui.Warn : Ui.Good;
        sb.Append($"Condition: {Ui.Bar(p.Condition / 100.0, conditionColor)} {p.Condition:F0}/100\n\n");
        var clinic = _sim.Outpatients.PatientLines(p);
        if (clinic.Count > 0)
        {
            sb.Append("[b]Clinic appointment[/b]\n");
            foreach (var line in clinic) sb.Append(line + "\n");
            sb.Append("\n");
        }
        var op = _sim.Surgery.PatientLines(p);
        if (op.Count > 0)
        {
            sb.Append("[b]Operation[/b]\n");
            foreach (var line in op) sb.Append(line + "\n");
            sb.Append("\n");
        }
        var mat = _sim.Maternity.PatientLines(p);
        if (mat.Count > 0)
        {
            sb.Append(p.IsBaby ? "[b]Newborn[/b]\n" : "[b]Maternity[/b]\n");
            foreach (var line in mat) sb.Append(line + "\n");
            sb.Append("\n");
        }
        var stay = _sim.Inpatient.PatientLines(p);
        if (stay.Count > 0)
        {
            sb.Append("[b]Inpatient stay[/b]\n");
            if (p.AdmittedAt > 0)
                sb.Append($"{Ui.Bar(p.RecoveryProgress / 100.0, Ui.Good)} ");
            foreach (var line in stay) sb.Append(line + "\n");
            sb.Append("\n");
        }

        sb.Append("[b]Symptoms and findings[/b]\n");
        sb.Append(p.KnownSymptoms.Count == 0
            ? $"[color={Ui.Hex(Ui.Muted)}]Nothing recorded yet.[/color]\n"
            : string.Join(", ", p.KnownSymptoms.Select(s => _sim.Db.Symptoms[s].Name)) + "\n");
        if (p.TestResults.Count > 0)
        {
            sb.Append("\n[b]Test results[/b]\n");
            foreach (var r in p.TestResults)
                sb.Append($"{_sim.Db.Tests[r.TestId].Name}: {(r.Positive ? $"[color={Ui.Hex(Ui.Warn)}]abnormal[/color]" : $"[color={Ui.Hex(Ui.Good)}]normal[/color]")}\n");
        }
        if (p.PendingTestId != "") sb.Append($"Waiting for: {_sim.Db.Tests[p.PendingTestId].Name}\n");
        foreach (string id in p.UnavailableTests)
            sb.Append($"[color={Ui.Hex(Ui.Muted)}]Cannot be done here: {_sim.Db.Tests[id].Name}[/color]\n");

        sb.Append("\n[b]What the doctor suspects[/b]\n");
        if (p.DiagnosisIllnessId != "")
        {
            sb.Append($"Diagnosis: [b]{_sim.Db.Illnesses[p.DiagnosisIllnessId].Name}[/b] (at {p.DiagnosisConfidence * 100:F0}% confidence)\n");
        }
        else if (p.Differential.Count == 0)
        {
            sb.Append($"[color={Ui.Hex(Ui.Muted)}]Not assessed yet.[/color]\n");
        }
        else
        {
            foreach (var entry in p.Differential.Take(5))
            {
                if (entry.Confidence < 0.01) continue;
                sb.Append($"{Ui.Bar(entry.Confidence, Ui.Accent, 24)} {entry.Confidence * 100,3:F0}%  {_sim.Db.Illnesses[entry.IllnessId].Name}\n");
            }
            double threshold = _sim.Clinical.EffectiveThreshold(p);
            sb.Append($"[color={Ui.Hex(Ui.Muted)}]The doctor commits at {threshold * 100:F0}% certainty{(p.Condition < 40 ? " (lowered because the patient is very unwell)" : "")}.[/color]\n");
        }
        if (p.FailedDiagnoses.Count > 0)
            sb.Append($"[color={Ui.Hex(Ui.Warn)}]Ruled out after treatment failed: {string.Join(", ", p.FailedDiagnoses.Select(d => _sim.Db.Illnesses[d].Name))}[/color]\n");

        if (p.CompletedTreatments.Count + p.PendingTreatments.Count + p.FailedTreatments.Count > 0)
        {
            sb.Append("\n[b]Treatment[/b]\n");
            foreach (string t in p.CompletedTreatments) sb.Append($"{Ui.Tick(true)} {_sim.Db.Treatments[t].Name}\n");
            foreach (string t in p.FailedTreatments) sb.Append($"{Ui.Tick(false)} {_sim.Db.Treatments[t].Name} (did not work)\n");
            foreach (string t in p.PendingTreatments) sb.Append($"… {_sim.Db.Treatments[t].Name}\n");
        }

        sb.Append("\n[b]Notes[/b]\n");
        foreach (var entry in p.History.TakeLast(10))
            sb.Append($"[color={Ui.Hex(Ui.Muted)}]{SimulationClock.FormatTime(entry.Time)}[/color]  {entry.Text}\n");
        string text = sb.ToString();
        if (_detail.Text != text) _detail.Text = text;

        bool canOverride = p.Examined && p.DiagnosisIllnessId == "" && p.State is not (PatientState.Deceased or PatientState.BeingRemoved or PatientState.Leaving);
        _accept!.Disabled = !canOverride;
        var orderable = _sim.Db.Tests.Values
            .Where(t => _sim.Clinical.IsOrderable(t) && _sim.Clinical.Availability(t, p).Ok && p.TestResults.All(r => r.TestId != t.Id)).ToList();
        string testSignature = p.Id + ":" + string.Join(",", orderable.Select(t => t.Id));
        if (testSignature != _testSignature)
        {
            _testSignature = testSignature;
            _tests.Clear();
            _testIds.Clear();
            foreach (var t in orderable)
            {
                _tests.AddItem($"{t.Name} ({Ui.Money(t.Cost)})");
                _testIds.Add(t.Id);
            }
        }
        _order!.Disabled = !canOverride || orderable.Count == 0;
    }

    private void RefreshRecords()
    {
        if (_records == null) return;
        string text = RecordsText(_sim);
        if (_records.Text != text) _records.Text = text;
    }

    /// <summary>The records of patients who have left, with the true illness, for the Journal.</summary>
    public static string RecordsText(Simulation _sim)
    {
        var st = _sim.State.Stats;
        var sb = new System.Text.StringBuilder();
        double accuracy = st.DiagnosesMade == 0 ? 0 : 100.0 * st.DiagnosesCorrect / st.DiagnosesMade;
        sb.Append($"Arrivals {st.Arrivals}   Completed care {st.Treated}   Left without being seen {st.LeftWithoutBeingSeen}   Transferred out {st.TransferredOut}   Deaths {st.Deaths}\n");
        sb.Append($"Diagnoses correct {st.DiagnosesCorrect} of {st.DiagnosesMade} ({accuracy:F0}%)   Return visits {st.BounceBacks}   Complaints {st.Complaints}   Average wait {st.AverageWaitMinutes:F0} min\n\n");
        sb.Append("[table=6][cell][b]Patient[/b][/cell][cell][b]  Actual illness[/b][/cell][cell][b]  Diagnosed as[/b][/cell][cell][b]  Outcome[/b][/cell][cell][b]  Wait[/b][/cell][cell][b]  Satisfaction[/b][/cell]");
        foreach (var r in Enumerable.Reverse(_sim.State.PatientRecords).Take(40))
        {
            string outcome = r.Outcome switch
            {
                PatientOutcome.Recovered => "Treated and discharged",
                PatientOutcome.Improved => "Improved, discharged",
                PatientOutcome.FollowUpArranged => "Discharged with follow-up",
                PatientOutcome.TransferredOut => "Transferred to another hospital",
                PatientOutcome.LeftWithoutBeingSeen => "Left without being seen",
                PatientOutcome.Died => "Died",
                _ => "Left"
            };
            var outcomeColor = r.Outcome is PatientOutcome.Died or PatientOutcome.LeftWithoutBeingSeen ? Ui.Bad : Ui.Text;
            string diagnosis = r.Diagnosis == "None" ? "–" : $"{Ui.Tick(r.DiagnosisCorrect)} {r.Diagnosis}";
            sb.Append($"[cell]{r.Name}, {r.Age}[/cell][cell]  {r.Illness} ({r.Severity})[/cell][cell]  {diagnosis}[/cell]" +
                      $"[cell]  [color={Ui.Hex(outcomeColor)}]{outcome}[/color][/cell][cell]  {r.WaitMinutes} min[/cell][cell]  {r.Satisfaction:F0}[/cell]");
        }
        sb.Append("[/table]");
        if (_sim.State.PatientRecords.Count == 0) sb.Append("\nNo patients have left yet.");
        return sb.ToString();
    }
}
