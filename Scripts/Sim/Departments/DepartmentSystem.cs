using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Construction;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Departments;

public sealed class DepartmentReport
{
    public bool Unlocked { get; set; }
    /// <summary>False for departments whose rooms arrive in a later phase of development.</summary>
    public bool Available { get; set; }
    public bool Operational { get; set; }
    public List<ChecklistItem> Items { get; } = new();
    public List<MilestoneProgress> Milestones { get; } = new();
    public List<ChecklistItem> Dependencies { get; } = new();
}

/// <summary>How far the hospital is towards one unlock milestone.</summary>
public readonly record struct MilestoneProgress(string Label, double Current, double Target, bool Met)
{
    public double Fraction => Target <= 0 ? (Met ? 1 : 0) : Math.Clamp(Current / Target, 0, 1);
}

/// <summary>
/// Department unlocks, dependencies and operational status, all from data. A department unlocks when every
/// milestone is met (unlocking never builds anything: it only makes the rooms and staff available). It is
/// operational when its required rooms run, its floor team is staffed and the departments it depends on are
/// operational too.
/// </summary>
public sealed class DepartmentSystem
{
    private readonly Simulation _sim;
    private readonly Dictionary<string, bool> _operational = new();

    public DepartmentSystem(Simulation sim) => _sim = sim;

    public bool IsUnlocked(string departmentId) => _sim.State.UnlockedDepartments.Contains(departmentId);
    public bool IsOperational(string departmentId) => _operational.GetValueOrDefault(departmentId);

    /// <summary>Whether this build of the game has any rooms for the department yet.</summary>
    public bool IsAvailable(string departmentId) => _sim.Db.Rooms.Values.Any(r => r.DepartmentId == departmentId);

    public void UpdateAll()
    {
        // Dependencies first, so a chain settles in one pass.
        foreach (var id in _sim.Db.Departments.Values.OrderBy(d => d.Stage).Select(d => d.Id))
        {
            bool now = Evaluate(id).Operational;
            bool before = _operational.GetValueOrDefault(id);
            _operational[id] = now;
            if (now && !before)
                _sim.Events.Publish(new AlertEvent($"{_sim.Db.Departments[id].Name} is now operational", AlertLevel.Info));
            else if (!now && before)
                _sim.Events.Publish(new AlertEvent($"{_sim.Db.Departments[id].Name} is no longer operational", AlertLevel.Problem));
        }
        if (_sim.State.TimeSeconds % 600 == 0) CheckUnlocks(); // every ten game minutes
    }

    /// <summary>Unlocks every department whose milestones are all met. Returns the ones unlocked.</summary>
    public List<string> CheckUnlocks()
    {
        var unlocked = new List<string>();
        foreach (var def in _sim.Db.Departments.Values.OrderBy(d => d.Stage))
        {
            if (IsUnlocked(def.Id) || !IsAvailable(def.Id)) continue;
            if (def.UnlockMilestones.Count == 0 && !def.UnlockedAtStart) continue;
            if (!Milestones(def).All(m => m.Met)) continue;
            Unlock(def.Id);
            unlocked.Add(def.Id);
        }
        return unlocked;
    }

    public void Unlock(string departmentId)
    {
        if (IsUnlocked(departmentId)) return;
        _sim.State.UnlockedDepartments.Add(departmentId);
        var def = _sim.Db.Departments[departmentId];
        _sim.Events.Publish(new AlertEvent($"New department unlocked: {def.Name}. Its rooms are now in the build bar.", AlertLevel.Info));
        _sim.Events.Publish(new DepartmentUnlockedEvent(departmentId));
    }

    public List<MilestoneProgress> Milestones(DepartmentDefinition def) => def.UnlockMilestones.Select(Progress).ToList();

    public MilestoneProgress Progress(UnlockMilestone m)
    {
        var st = _sim.State;
        string DeptName() => _sim.Db.Departments.TryGetValue(m.Target, out var d) ? d.Name : m.Target;
        switch (m.Type)
        {
            case "departmentOperational":
            {
                bool met = IsOperational(m.Target);
                return new($"{DeptName()} operational", met ? 1 : 0, 1, met);
            }
            case "departmentUnlocked":
            {
                bool met = IsUnlocked(m.Target);
                return new($"{DeptName()} unlocked", met ? 1 : 0, 1, met);
            }
            case "patientsTreated":
                return new($"Treat {m.Value:N0} patients", st.Stats.Treated, m.Value, st.Stats.Treated >= m.Value);
            case "arrivals":
                return new($"{m.Value:N0} patient arrivals", st.Stats.Arrivals, m.Value, st.Stats.Arrivals >= m.Value);
            case "reputation":
                return new($"Reputation {m.Value:F0}", Math.Round(st.Reputation), m.Value, st.Reputation >= m.Value);
            case "balance":
                return new($"Bank balance £{m.Value:N0}", Math.Round(st.Finance.Balance), m.Value, st.Finance.Balance >= m.Value);
            case "staff":
                return new($"{m.Value:N0} staff employed", st.Staff.Count, m.Value, st.Staff.Count >= m.Value);
            case "rooms":
            {
                int rooms = st.Rooms.Count(r => !_sim.Db.Rooms[r.DefId].IsCorridor && r.Status == RoomStatus.Operational);
                return new($"{m.Value:N0} operational rooms", rooms, m.Value, rooms >= m.Value);
            }
            case "days":
                return new($"Run the hospital for {m.Value:N0} days", _sim.Clock.Day - 1, m.Value, _sim.Clock.Day - 1 >= m.Value);
            default:
                return new($"Unknown milestone '{m.Type}'", 0, 1, false);
        }
    }

    public DepartmentReport Evaluate(string departmentId)
    {
        var def = _sim.Db.Departments[departmentId];
        var report = new DepartmentReport { Unlocked = IsUnlocked(departmentId), Available = IsAvailable(departmentId) };
        report.Milestones.AddRange(Milestones(def));
        bool ok = report.Unlocked && report.Available;

        foreach (var dep in def.Dependencies)
        {
            bool have = IsOperational(dep);
            ok &= have;
            string name = _sim.Db.Departments.TryGetValue(dep, out var d) ? d.Name : dep;
            report.Dependencies.Add(new ChecklistItem($"{name} operational", have));
            report.Items.Add(new ChecklistItem($"Needs {name} operational", have));
        }
        foreach (var group in def.RequiredRooms)
        {
            bool have = _sim.State.Rooms.Any(r => group.Contains(r.DefId) && r.Status == RoomStatus.Operational);
            ok &= have;
            string names = string.Join(" or ", group.Select(g => _sim.Db.Rooms[g].Name));
            report.Items.Add(new ChecklistItem($"Operational {names}", have));
        }
        foreach (var req in def.RequiredStaff)
        {
            int count = _sim.State.Staff.Count(s => s.DepartmentId == departmentId && StaffMatcher.MatchesAny(_sim.Db, s, req.AnyOf));
            bool have = count >= req.Count;
            ok &= have;
            report.Items.Add(new ChecklistItem($"{req.Label}: {count}/{req.Count}", have));
        }
        report.Operational = ok;
        return report;
    }

    /// <summary>Plain words for the department's state, for lists and cards.</summary>
    public string StatusText(string departmentId)
    {
        if (!IsAvailable(departmentId)) return "Coming in a later update";
        if (!IsUnlocked(departmentId)) return "Locked";
        if (IsOperational(departmentId)) return "Operational";
        bool anyRooms = _sim.State.Rooms.Any(r => _sim.Db.Rooms[r.DefId].DepartmentId == departmentId);
        return anyRooms ? "Not yet operational" : "Unlocked: not built";
    }
}
