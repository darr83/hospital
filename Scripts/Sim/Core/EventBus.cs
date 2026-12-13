using System;
using System.Collections.Generic;

namespace BlueprintHospital.Sim.Core;

/// <summary>Minimal typed publish/subscribe bus. The presentation layer listens; the simulation never depends on listeners.</summary>
public sealed class EventBus
{
    private readonly Dictionary<Type, List<Delegate>> _handlers = new();

    public void Subscribe<T>(Action<T> handler)
    {
        if (!_handlers.TryGetValue(typeof(T), out var list))
        {
            list = new List<Delegate>();
            _handlers[typeof(T)] = list;
        }
        list.Add(handler);
    }

    public void Publish<T>(T evt)
    {
        if (!_handlers.TryGetValue(typeof(T), out var list)) return;
        for (int i = 0; i < list.Count; i++) ((Action<T>)list[i])(evt);
    }
}

public enum AlertLevel { Info, Warning, Problem }

/// <summary>Layout changed: rooms, doors or furniture. Renderers redraw, agents re-path.</summary>
public readonly record struct GridChangedEvent;
public readonly record struct RoomStatusChangedEvent(int RoomId);
public readonly record struct MoneyChangedEvent(double Balance);
public readonly record struct AlertEvent(string Message, AlertLevel Level);
public readonly record struct DayRolledEvent(int Day);
public readonly record struct StaffChangedEvent;
public readonly record struct DepartmentUnlockedEvent(string DepartmentId);
public readonly record struct PatientArrivedEvent(int PatientId);
public readonly record struct PatientLeftEvent(int PatientId);

public enum MedicalEventKind
{
    TriageCompleted, FindingRevealed, TestOrdered, SampleTaken, TestResulted, DiagnosisMade, TreatmentStarted,
    TreatmentCompleted, ConditionBandChanged, ReassessmentStarted, PatientTransferredOut, PatientAdmitted,
    PatientDischarged, BounceBackScheduled, PatientDied
}

/// <summary>Clinical milestones for the presentation layer (icons, animations, sounds).</summary>
public readonly record struct PatientMedicalEvent(int PatientId, MedicalEventKind Kind, string Detail);

/// <summary>The stretcher has reached the mortuary or site exit; the farewell animation plays at this tile.</summary>
public readonly record struct BodyRemovedEvent(float X, float Y);
