using System;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Patients;

namespace BlueprintHospital.Sim.Medical;

/// <summary>One set of observations and its NEWS2 score.</summary>
public sealed record VitalSigns(
    int HeartRate, int Systolic, int Diastolic, int RespiratoryRate, int SpO2, double Temperature, int Pain, bool NewConfusion,
    long TakenAt, int[] Scores)
{
    /// <summary>NEWS2 part scores in the order HR, BP (systolic), RR, SpO2, temperature, consciousness.</summary>
    public int News2 => Scores.Sum();

    /// <summary>True when any single parameter scores 3 (an urgent ward-based review even when the total is low).</summary>
    public bool RedScore => Scores.Any(s => s >= 3);

    /// <summary>"low", "low-medium", "medium" or "high", as the Royal College of Physicians bands.</summary>
    public string Risk => News2 >= 7 ? "high" : News2 >= 5 ? "medium" : RedScore ? "low-medium" : "low";
}

/// <summary>
/// The patient's vital signs, read from what is going on with them: the obs findings already recorded (fever, fast
/// heart rate, low blood pressure, low oxygen), breathing symptoms, pain, and how unwell they are (Condition).
/// The sim itself does not model each vital sign; these figures are for the patient record and the boards, and are
/// steady within each half-hour so they don't jitter. Nothing is shown until the first set of obs has been done.
/// </summary>
public static class Vitals
{
    private const int SlotSeconds = 1800;

    private static readonly string[] BreathingSymptoms = { "breathlessness", "wheeze", "wheeze_on_listening", "crackles", "low_spo2", "noisy_breathing", "barking_cough" };
    private static readonly string[] PainSymptoms = { "chest_pain", "tummy_pain", "limb_pain", "loin_pain", "headache", "pelvic_pain", "bony_tenderness", "deformity", "shortened_rotated_leg", "rlq_tenderness" };

    /// <summary>Latest obs, or null when none have been taken yet.</summary>
    public static VitalSigns? For(Patient p, long now)
    {
        if (!p.ObsDone || p.State is PatientState.Deceased or PatientState.BeingRemoved) return null;
        long slot = now / SlotSeconds;
        var noise = new Random(unchecked(p.Id * 7919 + (int)slot * 104729));
        double J(double range) => (noise.NextDouble() * 2 - 1) * range;
        bool Has(string id) => p.KnownSymptoms.Contains(id);

        // 0 when well, 1 when gravely ill.
        double s = Math.Clamp((80 - p.Condition) / 60.0, 0, 1);
        bool breathing = BreathingSymptoms.Any(Has);

        double hr = Has("fast_heart_rate") ? 108 + 26 * s : 74 + 16 * s;
        if (Has("irregular_pulse")) hr += 8;
        double sys = Has("low_bp") ? 96 - 14 * s : 128 - 12 * s;
        double dia = Has("low_bp") ? 58 - 6 * s : 79 - 6 * s;
        double rr = breathing ? 22 + 6 * s : 15 + 5 * s;
        double spo2 = Has("low_spo2") ? 92.5 - 4 * s : breathing ? 95.5 - 2 * s : 97.5 - 1.5 * s;
        double temp = Has("fever") ? 38.4 + 0.8 * s : 36.7 + 0.3 * s;
        int pain = PainSymptoms.Any(Has) ? (int)Math.Round(4 + 4 * s + J(1)) : (int)Math.Round(Math.Max(0, J(1.2)));
        bool confused = Has("confusion") || p.Condition < 20;

        var v = new VitalSigns(
            (int)Math.Round(hr + J(4)), (int)Math.Round(sys + J(6)), (int)Math.Round(dia + J(4)), (int)Math.Round(rr + J(1.4)),
            (int)Math.Clamp(Math.Round(spo2 + J(0.8)), 70, 100), Math.Round(temp + J(0.15), 1), Math.Clamp(pain, 0, 10), confused,
            Math.Max(p.LastObsAt, slot * SlotSeconds), Array.Empty<int>());
        return v with { Scores = Score(v) };
    }

    /// <summary>NEWS2 part scores (air, SpO2 scale 1): HR, systolic BP, RR, SpO2, temperature, consciousness.</summary>
    public static int[] Score(VitalSigns v) => new[]
    {
        v.HeartRate <= 40 ? 3 : v.HeartRate <= 50 ? 1 : v.HeartRate <= 90 ? 0 : v.HeartRate <= 110 ? 1 : v.HeartRate <= 130 ? 2 : 3,
        v.Systolic <= 90 ? 3 : v.Systolic <= 100 ? 2 : v.Systolic <= 110 ? 1 : v.Systolic <= 219 ? 0 : 3,
        v.RespiratoryRate <= 8 ? 3 : v.RespiratoryRate <= 11 ? 1 : v.RespiratoryRate <= 20 ? 0 : v.RespiratoryRate <= 24 ? 2 : 3,
        v.SpO2 <= 91 ? 3 : v.SpO2 <= 93 ? 2 : v.SpO2 <= 95 ? 1 : 0,
        v.Temperature <= 35.0 ? 3 : v.Temperature <= 36.0 ? 1 : v.Temperature <= 38.0 ? 0 : v.Temperature <= 39.0 ? 1 : 2,
        v.NewConfusion ? 3 : 0
    };

    /// <summary>Red, amber or green band for a NEWS2 total, as on the Inpatients board: 7+ red, 5-6 amber, 0-4 green.</summary>
    public static int Band(int news2) => news2 >= 7 ? 2 : news2 >= 5 ? 1 : 0;
}
