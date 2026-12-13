using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Construction;

public readonly record struct ChecklistItem(string Text, bool Ok);

public sealed class RoomReport
{
    public RoomStatus Status { get; set; }
    public List<ChecklistItem> Items { get; } = new();
}

/// <summary>Works out each room's operational checklist and status. A room only works once every item is ticked.</summary>
public sealed class RoomOperationalSystem
{
    private readonly Simulation _sim;

    public RoomOperationalSystem(Simulation sim) => _sim = sim;

    public void UpdateAll()
    {
        foreach (var room in _sim.State.Rooms)
        {
            var status = Evaluate(room).Status;
            if (status == room.Status) continue;
            bool wasBuilding = room.Status == RoomStatus.UnderConstruction;
            room.Status = status;
            _sim.Events.Publish(new RoomStatusChangedEvent(room.Id));
            if (wasBuilding) _sim.Events.Publish(new AlertEvent($"{_sim.Db.Rooms[room.DefId].Name} construction finished", AlertLevel.Info));
        }
    }

    public RoomReport Evaluate(Room room)
    {
        var def = _sim.Db.Rooms[room.DefId];
        var report = new RoomReport();
        bool built = _sim.State.TimeSeconds >= room.ConstructionEndsAt;
        report.Items.Add(new ChecklistItem(built ? "Construction complete" : $"Under construction ({(room.ConstructionEndsAt - _sim.State.TimeSeconds) / 60} min left)", built));

        bool equipmentOk = true;
        var furniture = _sim.FurnitureIn(room.Id);
        foreach (var req in def.RequiredFurniture)
        {
            int have = furniture.Count(f => _sim.Db.Furniture[f.DefId].Tags.Contains(req.Tag));
            bool ok = have >= req.Count;
            equipmentOk &= ok;
            string label = req.Label != "" ? req.Label : req.Tag;
            report.Items.Add(new ChecklistItem($"{label}: {have}/{req.Count}", ok));
        }

        // A post must be filled on at least one shift for the room to open; a gap on another shift is flagged
        // in red but does not close the room (it simply has nobody there during those hours).
        bool staffOk = true;
        var shifts = _sim.Shifts.Shifts;
        var open = shifts.Where(sh => StaffAssignmentManager.RoomNeedsShift(def, sh.Id)).ToList();
        void AddStaffLine(string label, int need, System.Func<StaffMember, bool> member)
        {
            var have = open.Select(sh => _sim.State.Staff.Count(s => s.Shift == sh.Id && member(s))).ToArray();
            staffOk &= have.Any(h => h >= need);
            string per = string.Join(", ", open.Select((sh, i) => $"{sh.Name.ToLowerInvariant()}s {have[i]}/{need}"));
            report.Items.Add(new ChecklistItem($"{label}: {per}", have.All(h => h >= need)));
        }
        foreach (var req in def.StationedStaff)
            AddStaffLine($"{req.Label} assigned here", req.Count, s => s.RoomId == room.Id && StaffMatcher.MatchesAny(_sim.Db, s, req.AnyOf));
        foreach (var req in def.PoolStaff)
            AddStaffLine($"{req.Label} on the floor team", req.Count, s => s.RoomId == 0 && s.DepartmentId == def.DepartmentId && StaffMatcher.MatchesAny(_sim.Db, s, req.AnyOf));

        // Site utilities are connected to every room for now; the piped/wired utility network arrives with Phase 14.
        foreach (var u in def.Utilities)
            report.Items.Add(new ChecklistItem($"{u} (site supply)", true));

        bool access = HasAccess(room);
        report.Items.Add(new ChecklistItem(access ? "Patients and staff can reach it" : "No route from the site entrance (check doors and corridors)", access));

        if (!built) report.Status = RoomStatus.UnderConstruction;
        else if (room.ClosedByPlayer) report.Status = RoomStatus.TemporarilyClosed;
        else if (!equipmentOk) report.Status = RoomStatus.AwaitingEquipment;
        else if (!staffOk) report.Status = RoomStatus.AwaitingStaff;
        else if (!access) report.Status = RoomStatus.TemporarilyClosed;
        else report.Status = RoomStatus.Operational;
        return report;
    }

    public bool HasAccess(Room room)
    {
        var reachable = _sim.ReachableFromEntrance;
        var grid = _sim.Grid;
        var def = _sim.Db.Rooms[room.DefId];
        if (def.Kind == "room")
        {
            foreach (var t in _sim.Construction.DoorInsideTiles(room))
                if (reachable[grid.Index(t.X, t.Y)]) return true;
            return false;
        }
        foreach (var t in room.Rect.Tiles())
            if (reachable[grid.Index(t.X, t.Y)]) return true;
        return false;
    }

    public static string StatusText(RoomStatus status) => status switch
    {
        RoomStatus.NotBuilt => "Not built",
        RoomStatus.UnderConstruction => "Under construction",
        RoomStatus.AwaitingEquipment => "Awaiting equipment",
        RoomStatus.AwaitingStaff => "Awaiting staff",
        RoomStatus.AwaitingUtilities => "Awaiting utilities",
        RoomStatus.Operational => "Operational",
        _ => "Temporarily closed"
    };
}
