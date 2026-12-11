using System;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Patients;

namespace BlueprintHospital.Sim.Management;

/// <summary>
/// Reputation, 0 to 100. It drifts hourly towards the weighted score of the brief's factors (satisfaction, waits,
/// outcomes, cleanliness, morale, departments, finances, capacity and outpatient waiting lists), worked out by
/// NhsContractSystem; deaths, complaints and transfers still knock it down at once.
/// </summary>
public sealed class HospitalReputationSystem
{
    private readonly Simulation _sim;
    public HospitalReputationSystem(Simulation sim) => _sim = sim;

    /// <summary>The patient's satisfaction and outcome feed the reputation factors (NhsContractSystem.ReputationFactors).</summary>
    public void OnPatientFinished(Patient p)
    {
        if (p.Outcome != PatientOutcome.Died) _sim.Contract.OnPatientFinished(p);
    }
}
