using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Medical;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Patients;

/// <summary>Generates walk-in and ambulance patients from the illness data, at rates driven by time of day and reputation.</summary>
public sealed class PatientArrivalSystem
{
    private readonly Simulation _sim;

    public PatientArrivalSystem(Simulation sim) => _sim = sim;

    public double DemandMultiplier => 0.5 + _sim.State.Reputation / 100.0;

    public void UpdateMinute()
    {
        var s = _sim.Db.Settings;
        double curve = s.HourCurve[_sim.Clock.Hour];
        bool receptionOpen = _sim.RoomsWithFunction("reception", operationalOnly: true).Any();
        bool handoverOpen = _sim.RoomsWithFunction("handover", operationalOnly: true).Any();

        if (receptionOpen && _sim.Rng.Chance(s.BaseWalkInPerHour * curve * DemandMultiplier / 60.0)) SpawnWalkIn();
        if (handoverOpen && _sim.Rng.Chance(s.BaseAmbulancePerHour * curve * DemandMultiplier / 60.0)) SpawnAmbulance();

        // Bounce-backs: patients discharged on a wrong diagnosis return once the hospital can receive them.
        if (!receptionOpen && !handoverOpen) return;
        foreach (var r in _sim.State.ScheduledReturns.Where(r => r.DueAt <= _sim.State.TimeSeconds).ToList())
        {
            _sim.State.ScheduledReturns.Remove(r);
            SpawnReturn(r, receptionOpen);
        }
    }

    public Patient SpawnWalkIn(string? illnessId = null, string? severity = null)
    {
        var p = Generate(ArrivalSource.WalkIn, illnessId, severity);
        PlaceAtEntrance(p);
        Admit(p, "Arrived on foot");
        return p;
    }

    public Patient? SpawnAmbulance(string? illnessId = null, string? severity = null)
    {
        var bay = FreeBay();
        if (bay == null) return null; // every bay is busy: the ambulance is diverted
        var p = Generate(ArrivalSource.Ambulance, illnessId, severity);
        PlaceInBay(p, bay);
        Admit(p, "Arrived by ambulance");
        return p;
    }

    private void SpawnReturn(ScheduledReturn r, bool receptionOpen)
    {
        var bay = FreeBay();
        bool byAmbulance = bay != null && _sim.RoomsWithFunction("handover", operationalOnly: true).Any();
        if (!byAmbulance && !receptionOpen) { _sim.State.ScheduledReturns.Add(r); return; }

        var illness = _sim.Db.Illnesses[r.IllnessId];
        var p = new Patient
        {
            Id = _sim.State.AllocateId(), Name = r.Name, Age = r.Age, Gender = r.Gender, IllnessId = r.IllnessId,
            Severity = r.Severity, Condition = r.Condition, IsBounceBack = true,
            ArrivalSource = byAmbulance ? ArrivalSource.Ambulance : ArrivalSource.WalkIn
        };
        RollSymptoms(p, illness);
        if (byAmbulance) PlaceInBay(p, bay!); else PlaceAtEntrance(p);
        Admit(p, $"Returned after being sent home with a diagnosis of {_sim.Db.Illnesses[r.WrongDiagnosis].Name}");

        _sim.State.Stats.BounceBacks++;
        _sim.State.Reputation = Math.Max(0, _sim.State.Reputation - 1);
        string message = $"{p.Name} has come back sicker after an earlier wrong diagnosis";
        if (_sim.Rng.Chance(0.4))
        {
            _sim.State.Stats.Complaints++;
            message += " and has made a formal complaint";
        }
        _sim.Events.Publish(new AlertEvent(message, AlertLevel.Problem));
    }

    private FurnitureInstance? FreeBay()
    {
        foreach (var room in _sim.RoomsWithFunction("ambulance_bay", operationalOnly: true))
        {
            var bay = _sim.FurnitureIn(room.Id).FirstOrDefault(f => f.OccupantId == 0 && _sim.Db.Furniture[f.DefId].Tags.Contains("ambulance_space"));
            if (bay != null) return bay;
        }
        return null;
    }

    internal void PlaceAtEntrance(Patient p)
    {
        var e = _sim.SiteEntrance;
        _sim.Movement.Place(p, new TilePos(e.X + _sim.Rng.Range(-2, 3), e.Y));
        p.State = PatientState.ToReception;
    }

    private void PlaceInBay(Patient p, FurnitureInstance bay)
    {
        var (w, h) = FurnitureGeometry.Size(_sim.Db.Furniture[bay.DefId], bay.Rotation);
        _sim.Movement.Place(p, new TilePos(bay.X + w / 2, bay.Y + h / 2));
        bay.OccupantId = p.Id;
        p.FurnitureId = bay.Id;
        p.RoomId = bay.RoomId;
        p.State = PatientState.AtAmbulanceBay;
    }

    internal void Admit(Patient p, string note)
    {
        p.ArrivedAt = _sim.State.TimeSeconds;
        p.StateSince = p.ArrivedAt;
        p.History.Add(new HistoryEntry { Time = p.ArrivedAt, Text = note });
        _sim.State.Patients.Add(p);
        _sim.State.Stats.Arrivals++;
        _sim.State.Stats.ArrivalsToday++;
        _sim.Events.Publish(new PatientArrivedEvent(p.Id));
    }

    internal Patient Generate(ArrivalSource source, string? illnessId, string? severity)
    {
        var rng = _sim.Rng;
        bool female = rng.Chance(0.5);
        var names = _sim.Db.Names;
        var firstNames = female ? names.FemaleFirstNames : names.MaleFirstNames;
        if (firstNames.Count == 0) firstNames = names.FirstNames;
        var p = new Patient
        {
            Id = _sim.State.AllocateId(),
            Name = $"{rng.Pick(firstNames)} {rng.Pick(names.LastNames)}",
            Age = rng.Range(18, 92),
            Gender = female ? "Female" : "Male",
            ArrivalSource = source
        };

        // Once the Children's Ward and Paediatrics are open, some of A&E's patients are children.
        if (source is ArrivalSource.WalkIn or ArrivalSource.Ambulance && illnessId == null
            && _sim.Departments.IsOperational("paediatrics") && rng.Chance(_sim.Db.Maternity.ChildShare))
        {
            p.Age = rng.Range(1, 18);
            _sim.State.Stats.ChildAttendances++;
        }

        IllnessDefinition illness;
        if (illnessId != null) illness = _sim.Db.Illnesses[illnessId];
        else
        {
            var pool = _sim.Clinical.UnlockedIllnesses().OrderBy(i => i.Id).ToList();
            illness = rng.PickWeighted(pool, i => DifferentialEngine.Prior(i, p));
        }
        p.IllnessId = illness.Id;
        if (illness.AgeWeight.Count > 0 && illness.AgeWeight.GetValueOrDefault(DifferentialEngine.AgeBand(p.Age)) <= 0)
        {
            // An illness chosen for them that their age rules out (an ectopic pregnancy at 85): pick a fitting adult age.
            var bands = new[] { ("0-17", 1, 17), ("18-39", 18, 39), ("40-64", 40, 64), ("65+", 65, 92) }
                .Where(b => illness.AgeWeight.GetValueOrDefault(b.Item1) > 0).ToList();
            if (bands.Count > 0)
            {
                var band = rng.PickWeighted(bands, b => illness.AgeWeight[b.Item1]);
                p.Age = rng.Range(band.Item2, band.Item3);
            }
        }
        if (illness.Gender != "" && illness.Gender != p.Gender)
        {
            // An illness only one sex gets (chosen by a test or a scenario): the patient is of that sex.
            bool f = illness.Gender == "Female";
            var fn = f ? names.FemaleFirstNames : names.MaleFirstNames;
            if (fn.Count == 0) fn = names.FirstNames;
            p.Gender = illness.Gender;
            p.Name = $"{rng.Pick(fn)} {p.Name.Split(' ').Last()}";
        }

        var severities = new List<string> { "mild", "moderate", "severe" };
        p.Severity = severity ?? rng.PickWeighted(severities, s => illness.SeverityMix.GetValueOrDefault(s));
        double start = p.Severity switch { "mild" => 85, "moderate" => 65, _ => 40 };
        p.Condition = start + rng.Range(-5.0, 5.0);
        RollSymptoms(p, illness);
        return p;
    }

    /// <summary>No two patients present quite the same way: each symptom is rolled against its chance.</summary>
    internal void RollSymptoms(Patient p, IllnessDefinition illness)
    {
        foreach (var (symptom, chance) in illness.Symptoms.OrderBy(kv => kv.Key))
            if (_sim.Rng.Chance(chance)) p.TrueSymptoms.Add(symptom);

        // Triage must always have something to go on.
        if (!p.TrueSymptoms.Any(s => _sim.Db.Symptoms[s].Kind != "finding"))
        {
            var main = illness.Symptoms.Where(kv => _sim.Db.Symptoms[kv.Key].Kind == "reported")
                .OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).Select(kv => kv.Key).FirstOrDefault()
                ?? illness.Symptoms.Where(kv => _sim.Db.Symptoms[kv.Key].Kind == "obs").OrderByDescending(kv => kv.Value).First().Key;
            p.TrueSymptoms.Add(main);
        }
    }
}
