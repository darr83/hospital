using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Medical;

/// <summary>Triage: records what the patient reports and their observations, then sets a priority from the worst of them.</summary>
public sealed class PatientTriageSystem
{
    private readonly Simulation _sim;
    public PatientTriageSystem(Simulation sim) => _sim = sim;

    public static readonly string[] CategoryNames = { "Untriaged", "1 Immediate", "2 Very urgent", "3 Urgent", "4 Standard", "5 Non-urgent" };

    /// <summary>Notes every symptom of a kind as present or absent.</summary>
    public void Record(Patient p, string kind)
    {
        foreach (var s in _sim.Db.Symptoms.Values)
        {
            if (s.Kind != kind) continue;
            var list = p.TrueSymptoms.Contains(s.Id) ? p.KnownSymptoms : p.KnownAbsent;
            if (!list.Contains(s.Id)) list.Add(s.Id);
        }
        if (kind == "obs") p.ObsDone = true;
    }

    public static int BandCategory(double condition) => condition < 30 ? 1 : condition < 45 ? 2 : condition < 60 ? 3 : 5;

    /// <summary>The priority the known symptoms and condition justify.</summary>
    public int CorrectCategory(Patient p)
    {
        int category = BandCategory(p.Condition);
        foreach (var s in p.KnownSymptoms) category = Math.Min(category, _sim.Db.Symptoms[s].Urgency);
        return category;
    }

    public int Assign(Patient p, StaffMember nurse)
    {
        int category = CorrectCategory(p);
        // A less skilled nurse sometimes puts the patient one band too high or too low.
        if (_sim.Rng.Chance(0.3 * (1 - nurse.Skill * StaffPerformance.SkillFactor(nurse))))
            category = Math.Clamp(category + (_sim.Rng.Chance(0.5) ? 1 : -1), 1, 5);
        return category;
    }
}

/// <summary>
/// The differential: a Bayes update over candidate illnesses. Each starts from its prevalence, every piece of
/// evidence multiplies it by how likely that evidence is with that illness, then the list is normalised.
/// Pure functions of the data and what is known about the patient, never of the hidden true illness.
/// </summary>
public static class DifferentialEngine
{
    public const double Floor = 0.02;

    public static string AgeBand(int age) => age < 18 ? "0-17" : age < 40 ? "18-39" : age < 65 ? "40-64" : "65+";
    public static string RouteKey(ArrivalSource source) => source == ArrivalSource.Ambulance ? "ambulance" : "walk_in";

    public static double Prior(IllnessDefinition illness, Patient p)
    {
        if (illness.Gender != "" && p.Gender != "" && illness.Gender != p.Gender) return 0;
        double prevalence = illness.Prevalence.GetValueOrDefault(RouteKey(p.ArrivalSource));
        double age = illness.AgeWeight.Count == 0 ? 1 : illness.AgeWeight.GetValueOrDefault(AgeBand(p.Age));
        return prevalence * age;
    }

    private static double Clamp(double chance) => Math.Clamp(chance, Floor, 1 - Floor);

    public static List<DifferentialEntry> Build(GameDatabase db, IEnumerable<IllnessDefinition> unlocked, Patient p)
    {
        var candidates = unlocked.Where(i => Prior(i, p) > 0).ToList();
        // Only illnesses that explain at least one known symptom are suspects.
        var explaining = candidates.Where(i => p.KnownSymptoms.Any(s => i.Symptoms.GetValueOrDefault(s) > 0)).ToList();
        if (explaining.Count > 0) candidates = explaining;

        var list = new List<DifferentialEntry>();
        double total = 0;
        foreach (var illness in candidates.OrderBy(i => i.Id))
        {
            double weight = Prior(illness, p);
            foreach (var s in p.KnownSymptoms) weight *= Clamp(illness.Symptoms.GetValueOrDefault(s));
            foreach (var s in p.KnownAbsent) weight *= 1 - Clamp(illness.Symptoms.GetValueOrDefault(s));
            foreach (var r in p.TestResults)
            {
                double positive = Clamp(illness.Tests.TryGetValue(r.TestId, out var c) ? c : db.Tests[r.TestId].DefaultPositive);
                weight *= r.Positive ? positive : 1 - positive;
            }
            if (p.FailedDiagnoses.Contains(illness.Id)) weight *= 0.2;
            list.Add(new DifferentialEntry { IllnessId = illness.Id, Confidence = weight });
            total += weight;
        }
        if (total <= 0) return list;
        foreach (var e in list) e.Confidence /= total;
        list.Sort((a, b) => b.Confidence.CompareTo(a.Confidence));
        return list;
    }
}

public enum ClinicalActionKind { Diagnose, Test, Transfer }

public readonly record struct ClinicalAction(ClinicalActionKind Kind, string TestId = "", string Note = "");

/// <summary>
/// The doctor's next move for an assessed patient: commit to a diagnosis, order the most useful test, or
/// transfer out. Staff decide on their own; the player sets the policy and can override per patient.
/// </summary>
public sealed class ClinicalDecisionService
{
    private readonly Simulation _sim;
    public ClinicalDecisionService(Simulation sim) => _sim = sim;

    public MedicalPolicy Policy(string departmentId)
    {
        if (!_sim.State.Policies.TryGetValue(departmentId, out var policy))
        {
            policy = new MedicalPolicy { CertaintyThreshold = _sim.Db.Settings.DefaultCertaintyThreshold };
            _sim.State.Policies[departmentId] = policy;
        }
        return policy;
    }

    /// <summary>Illnesses that can turn up at A&amp;E now. Planned (elective) conditions come only by GP referral.</summary>
    public IEnumerable<IllnessDefinition> UnlockedIllnesses() =>
        _sim.Db.Illnesses.Values.Where(i => !i.Elective && _sim.State.UnlockedDepartments.Contains(i.Unlock));

    public IEnumerable<IllnessDefinition> UnlockedElectives() =>
        _sim.Db.Illnesses.Values.Where(i => i.Elective && _sim.State.UnlockedDepartments.Contains(i.Unlock));

    public void Refresh(Patient p) => p.Differential = DifferentialEngine.Build(_sim.Db, UnlockedIllnesses(), p);

    /// <summary>Very sick patients are treated on a best guess rather than waiting for more tests.</summary>
    public double EffectiveThreshold(Patient p)
    {
        double threshold = Policy(p.DepartmentId).CertaintyThreshold;
        return p.Condition < 40 ? threshold - 0.2 : threshold;
    }

    /// <summary>Tests a doctor chooses between. Obs and the examination happen as part of triage and assessment.</summary>
    public bool IsOrderable(TestDefinition test)
    {
        if (test.Steps.Count == 0) return false;
        var first = test.Steps[0];
        if (first.Room == "triage") return false;
        return !(first.Room == "bedside" && first.Staff.Contains("doctor"));
    }

    public (bool Ok, string Reason) Availability(TestDefinition test, Patient p)
    {
        if (!_sim.State.UnlockedDepartments.Contains(test.Unlock)) return (false, "the hospital has no facility for it yet");
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        var room = bed == null ? null : _sim.RoomById(bed.RoomId);
        var first = test.Steps[0];
        switch (first.Room)
        {
            case "bedside":
                if (room == null) return (false, "the patient has no treatment space");
                foreach (var tag in first.Equipment)
                    if (!_sim.FurnitureIn(room.Id).Any(f => _sim.Db.Furniture[f.DefId].Tags.Contains(tag)))
                        return (false, $"there is no {EquipmentName(tag)} in the {_sim.Db.Rooms[room.DefId].Name}");
                return (true, "");
            case "blood":
                if (!_sim.RoomsWithFunction("lab", operationalOnly: true).Any()) return (false, "there is no operational Pathology Lab");
                return (true, "");
            case "xray" or "ct" or "mri" or "ultrasound":
                // Imaging needs the room open and somebody there to run it now (MRI and ultrasound are daytime).
                var rooms = _sim.RoomsWithFunction(first.Room, operationalOnly: true).ToList();
                if (rooms.Count == 0) return (false, $"the hospital has no {test.Name} room yet");
                if (!rooms.Any(r => _sim.State.Staff.Any(s => s.RoomId == r.Id && s.Available)))
                    return (false, $"nobody is running {test.Name} at this hour");
                return (true, "");
            default:
                return _sim.RoomsWithFunction(first.Room, operationalOnly: true).Any()
                    ? (true, "") : (false, "the hospital has no room for it yet");
        }
    }

    private string EquipmentName(string tag)
    {
        var def = _sim.Db.Furniture.Values.FirstOrDefault(f => f.Tags.Contains(tag));
        return def?.Name ?? tag;
    }

    private double PositiveChance(TestDefinition test, string illnessId) =>
        _sim.Db.Illnesses[illnessId].Tests.TryGetValue(test.Id, out var c) ? c : test.DefaultPositive;

    public ClinicalAction Next(Patient p)
    {
        Refresh(p);
        var diff = p.Differential;
        if (diff.Count == 0) return new ClinicalAction(ClinicalActionKind.Transfer, Note: "no diagnosis fits the symptoms");
        if (p.ForceDiagnose) return new ClinicalAction(ClinicalActionKind.Diagnose, Note: "on the manager's instruction");

        var policy = Policy(p.DepartmentId);
        if (p.ForcedTestId != "")
        {
            string forced = p.ForcedTestId;
            p.ForcedTestId = "";
            if (_sim.Db.Tests.TryGetValue(forced, out var ft) && Availability(ft, p).Ok)
                return new ClinicalAction(ClinicalActionKind.Test, forced, "on the manager's instruction");
        }

        if (diff.Count == 1 || diff[0].Confidence >= EffectiveThreshold(p)) return new ClinicalAction(ClinicalActionKind.Diagnose);

        // Score each remaining test by how well it separates the two leading suspects, per pound.
        TestDefinition? best = null, bestAvailable = null;
        double bestScore = 0.05, bestAvailableScore = 0.05;
        foreach (var test in _sim.Db.Tests.Values.OrderBy(t => t.Id))
        {
            if (!IsOrderable(test) || policy.DisallowedTests.Contains(test.Id)) continue;
            if (p.TestResults.Any(r => r.TestId == test.Id) || p.UnavailableTests.Contains(test.Id)) continue;
            double score = Math.Abs(PositiveChance(test, diff[0].IllnessId) - PositiveChance(test, diff[1].IllnessId)) / (1 + test.Cost / 100.0);
            if (score > bestScore) { bestScore = score; best = test; }
            if (score > bestAvailableScore && Availability(test, p).Ok) { bestAvailableScore = score; bestAvailable = test; }
        }

        if (best == null) return new ClinicalAction(ClinicalActionKind.Diagnose, Note: "no further test would help");
        if (best == bestAvailable) return new ClinicalAction(ClinicalActionKind.Test, best.Id);

        // The missing test rule: the test the doctor wants cannot be done here.
        string why = Availability(best, p).Reason;
        if (!p.UnavailableTests.Contains(best.Id)) p.UnavailableTests.Add(best.Id);
        if (bestAvailable != null && bestAvailableScore >= 0.1)
            return new ClinicalAction(ClinicalActionKind.Test, bestAvailable.Id, $"{best.Name} not possible ({why})");
        if (p.Condition >= 50 && policy.AllowTransfers && diff[0].Confidence < 0.6)
            return new ClinicalAction(ClinicalActionKind.Transfer, best.Id, $"needs {best.Name}: {why}");
        return new ClinicalAction(ClinicalActionKind.Diagnose, Note: $"treating on lower certainty because {best.Name} is not possible ({why})");
    }

    /// <summary>Clinical skill 0 to 1, with the bonus for working inside one's own speciality.</summary>
    public double ClinicalSkill(StaffMember staff, Patient p)
    {
        double skill = staff.Skill * StaffPerformance.SkillFactor(staff);
        if (_sim.Db.Specialities.TryGetValue(staff.SpecialityId, out var spec) && spec.Departments.Contains(p.DepartmentId)) skill += 0.10;
        return Math.Clamp(skill, 0, 1);
    }

    /// <summary>The examination: each finding the patient has is spotted with a chance set by the doctor's skill.</summary>
    public void Examine(Patient p, StaffMember doctor)
    {
        double detect = 0.5 + 0.5 * ClinicalSkill(doctor, p);
        foreach (var s in _sim.Db.Symptoms.Values.OrderBy(x => x.Id))
        {
            if (s.Kind != "finding" || p.KnownSymptoms.Contains(s.Id)) continue;
            if (p.TrueSymptoms.Contains(s.Id))
            {
                if (!_sim.Rng.Chance(detect)) continue; // missed: stays unknown
                p.KnownSymptoms.Add(s.Id);
                _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.FindingRevealed, s.Name));
            }
            else if (!p.KnownAbsent.Contains(s.Id)) p.KnownAbsent.Add(s.Id);
        }
        p.Examined = true;
    }

    /// <summary>Rolls a test's true result, then lets a less skilled doctor occasionally misread it.</summary>
    /// <param name="reader">Who interprets it: a radiologist or sonographer for imaging, otherwise the patient's doctor.</param>
    /// <param name="misreadScale">Above 1 when someone outside the speciality reads it (an A&amp;E doctor reading a scan).</param>
    public TestResult Result(Patient p, TestDefinition test, StaffMember? reader = null, double misreadScale = 1.0)
    {
        bool positive = _sim.Rng.Chance(PositiveChance(test, p.IllnessId));
        var doctor = reader ?? _sim.StaffById(p.AssignedDoctorId);
        double skill = doctor == null ? 0.5 : reader != null ? Math.Clamp(reader.Skill * StaffPerformance.SkillFactor(reader) + 0.15, 0, 1) : ClinicalSkill(doctor, p);
        if (_sim.Rng.Chance(Math.Min(0.5, 0.10 * (1 - skill) * misreadScale))) positive = !positive;
        return new TestResult { TestId = test.Id, Positive = positive, Time = _sim.State.TimeSeconds };
    }
}

/// <summary>Every patient's condition falls while their illness is untreated. Waiting has medical consequences.</summary>
public sealed class ConditionSystem
{
    private readonly Simulation _sim;
    public ConditionSystem(Simulation sim) => _sim = sim;

    public double DeclinePerMinute(Patient p)
    {
        double perHour = _sim.Db.Illnesses[p.IllnessId].DeclinePerHour.GetValueOrDefault(p.Severity);
        return perHour / 60.0 * (p.Stabilised ? 0.5 : 1.0);
    }

    public void UpdateMinute()
    {
        foreach (var p in _sim.State.Patients.ToList())
        {
            if (p.State >= PatientState.Leaving) continue;
            if (Inpatient.InpatientSystem.IsWardState(p.State)) continue; // the ward looks after its own patients
            if (Outpatients.OutpatientSystem.IsOutpatientState(p.State)) continue; // well enough to come to clinic
            if (Maternity.MaternitySystem.IsMaternityState(p.State)) continue; // labour and newborns are looked after by Maternity
            if (Surgery.SurgerySystem.HoldsCondition(p.State) || p.State is PatientState.ElectiveArriving or PatientState.ElectiveWaiting or PatientState.ElectiveCheck) continue; // under anaesthetic/theatre care, or a well elective patient
            if (p.Responding)
            {
                p.Condition = Math.Min(95, p.Condition + 0.15);
                continue;
            }
            p.Condition -= DeclinePerMinute(p);
            if (p.Condition <= 0)
            {
                p.Condition = 0;
                _sim.AEFlow.OnPatientDied(p);
                continue;
            }
            int band = PatientTriageSystem.BandCategory(p.Condition);
            if (p.TriageCategory != 0 && band < p.TriageCategory)
            {
                p.TriageCategory = band;
                _sim.AEFlow.OnConditionBandChanged(p);
            }
        }
    }
}

/// <summary>Runs a completed treatment against the patient's true illness.</summary>
public sealed class TreatmentRunner
{
    private readonly Simulation _sim;
    public TreatmentRunner(Simulation sim) => _sim = sim;

    /// <summary>Returns true when the treatment worked (fully, or at half strength for a shared treatment on a wrong diagnosis).</summary>
    public bool Apply(Patient p, TreatmentDefinition treatment, StaffMember staff, bool gradeWaived)
    {
        var trueIllness = _sim.Db.Illnesses[p.IllnessId];
        var entry = trueIllness.Treatments.Find(t => t.Id == treatment.Id);
        if (entry == null) return false; // wrong treatment for what the patient really has: no effect

        double skill = _sim.Clinical.ClinicalSkill(staff, p);
        double equipment = 1.0;
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        var room = bed == null ? null : _sim.RoomById(bed.RoomId);
        if (room != null)
        {
            equipment += _sim.Db.QualityOrDefault(room.Quality).EfficiencyBonus;
            foreach (var tag in treatment.Equipment)
                if (!_sim.FurnitureIn(room.Id).Any(f => _sim.Db.Furniture[f.DefId].Tags.Contains(tag))) equipment *= 0.8;
        }
        if (gradeWaived) equipment *= 0.8;

        double chance = entry.Base * (0.7 + 0.3 * skill) * (0.6 + 0.4 * p.Condition / 100.0) * equipment;
        if (!_sim.Rng.Chance(chance)) return false;

        double strength = p.DiagnosisIllnessId == p.IllnessId ? 1.0 : 0.5;
        if (treatment.TargetCondition > p.Condition)
            p.Condition += (treatment.TargetCondition - p.Condition) * strength;
        return true;
    }
}

/// <summary>Satisfaction, waiting-time performance and bounce-back scheduling for patients leaving care.</summary>
public sealed class PatientOutcomeSystem
{
    private readonly Simulation _sim;
    public PatientOutcomeSystem(Simulation sim) => _sim = sim;

    /// <summary>How far past the waiting-time target the patient's wait went: 0 on target, 1 at double the target.</summary>
    public double OverTargetRatio(Patient p)
    {
        int category = p.TriageCategory == 0 ? 4 : p.TriageCategory;
        double target = _sim.Db.Settings.WaitTargetMinutes[category - 1];
        long end = p.TreatmentStartedAt != 0 ? p.TreatmentStartedAt : p.DiedAt != 0 ? p.DiedAt : _sim.State.TimeSeconds;
        double waited = (end - p.ArrivedAt) / 60.0;
        return Math.Max(0, (waited - target) / Math.Max(1, target));
    }

    public double FinalSatisfaction(Patient p)
    {
        double s = 75 + Math.Clamp(p.SatisfactionAdjust, -25, 15);
        s -= Math.Min(40, OverTargetRatio(p) * 20);
        if (p.Standing) s -= 5;
        s -= p.ReassessCount * 10;
        if (p.IsBounceBack) s -= 15;
        s += p.Outcome switch
        {
            PatientOutcome.Recovered => 15,
            PatientOutcome.Improved => 8,
            PatientOutcome.FollowUpArranged => 5,
            PatientOutcome.TransferredOut => -5,
            PatientOutcome.LeftWithoutBeingSeen => -35,
            PatientOutcome.Died => -75,
            _ => 0
        };
        var bed = _sim.FurnitureById(p.TreatmentFurnitureId);
        if (bed != null) s += _sim.Db.QualityOrDefault(bed.Quality).ComfortBonus;
        return Math.Clamp(s, 0, 100);
    }

    /// <summary>A patient sent home on a wrong diagnosis comes back 1 to 3 days later, sicker.</summary>
    public void ScheduleBounceBack(Patient p)
    {
        _sim.State.ScheduledReturns.Add(new ScheduledReturn
        {
            DueAt = _sim.State.TimeSeconds + (long)(_sim.Rng.Range(1.0, 3.0) * SimulationClock.SecondsPerDay),
            Name = p.Name, Age = p.Age, Gender = p.Gender, IllnessId = p.IllnessId, Severity = p.Severity,
            Condition = Math.Max(15, p.Condition - 20),
            WrongDiagnosis = p.DiagnosisIllnessId
        });
        _sim.Events.Publish(new PatientMedicalEvent(p.Id, MedicalEventKind.BounceBackScheduled, p.Name));
    }
}
