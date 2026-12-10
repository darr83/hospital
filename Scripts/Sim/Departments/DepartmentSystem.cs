using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Construction;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Departments;

public sealed class DepartmentReport
{
    public bool Unlocked { get; set; }
    public bool Operational { get; set; }
    public List<ChecklistItem> Items { get; } = new();
}

/// <summary>Department status from its data definition: which required rooms are running and whether the floor team is staffed.</summary>
public sealed class DepartmentSystem
{
    private readonly Simulation _sim;
    private readonly Dictionary<string, bool> _operational = new();

    public DepartmentSystem(Simulation sim) => _sim = sim;

    public bool IsUnlocked(string departmentId) => _sim.State.UnlockedDepartments.Contains(departmentId);
    public bool IsOperational(string departmentId) => _operational.GetValueOrDefault(departmentId);

    public void UpdateAll()
    {
        foreach (var id in _sim.Db.Departments.Keys)
        {
            bool now = Evaluate(id).Operational;
            bool before = _operational.GetValueOrDefault(id);
            _operational[id] = now;
            if (now && !before)
                _sim.Events.Publish(new AlertEvent($"{_sim.Db.Departments[id].Name} is now operational", AlertLevel.Info));
            else if (!now && before)
                _sim.Events.Publish(new AlertEvent($"{_sim.Db.Departments[id].Name} is no longer operational", AlertLevel.Problem));
        }
    }

    public DepartmentReport Evaluate(string departmentId)
    {
        var def = _sim.Db.Departments[departmentId];
        var report = new DepartmentReport { Unlocked = IsUnlocked(departmentId) };
        bool ok = report.Unlocked;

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
}
