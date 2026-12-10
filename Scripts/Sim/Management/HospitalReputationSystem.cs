using System;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Patients;

namespace BlueprintHospital.Sim.Management;

/// <summary>
/// Reputation, 0 to 100. For now it is driven by each departing patient's satisfaction (which already folds in
/// waiting time and outcome). Cleanliness, staff morale and waiting-list factors join in later phases.
/// </summary>
public sealed class HospitalReputationSystem
{
    private readonly Simulation _sim;
    public HospitalReputationSystem(Simulation sim) => _sim = sim;

    public void OnPatientFinished(Patient p)
    {
        double delta = (p.Satisfaction - 50) * 0.01;
        _sim.State.Reputation = Math.Clamp(_sim.State.Reputation + delta, 0, 100);
    }
}
