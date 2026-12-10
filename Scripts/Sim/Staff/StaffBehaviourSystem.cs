using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Staff;

/// <summary>What staff do when they have no task: walk to their post, or back to the doctors' office or nurses' room.</summary>
public sealed class StaffBehaviourSystem
{
    private readonly Simulation _sim;

    public StaffBehaviourSystem(Simulation sim) => _sim = sim;

    public void UpdateMinute()
    {
        foreach (var staff in _sim.State.Staff)
        {
            if (staff.TaskId != 0 || staff.HasTarget) continue;
            if (staff.Duty == StaffDuty.OnBreak) { GoToBreakRoom(staff); continue; }
            if (staff.Duty != StaffDuty.OnDuty) continue;
            if (staff.RoomId != 0) GoToStation(staff);
            else if (staff.DepartmentId != "") GoToBase(staff);
            else if (_sim.Db.Roles[staff.RoleId].Departments.Contains("*") && _sim.Db.Roles[staff.RoleId].Kind == "other") WaitInCorridor(staff);
        }
    }

    private void GoToStation(StaffMember staff)
    {
        var tile = StationTile(staff);
        if (tile.HasValue)
        {
            if (staff.Tile != tile.Value) _sim.Movement.MoveTo(staff, tile.Value);
            return;
        }
        var room = _sim.RoomById(staff.RoomId);
        if (room == null) { staff.RoomId = 0; return; }
        if (_sim.Grid.RoomIdAt(staff.Tile.X, staff.Tile.Y) != room.Id)
        {
            var spot = _sim.FindStandingTile(room);
            if (spot.HasValue) _sim.Movement.MoveTo(staff, spot.Value);
        }
    }

    private void GoToBreakRoom(StaffMember staff)
    {
        var room = _sim.Fatigue.BreakRoom(staff);
        if (room == null || _sim.Grid.RoomIdAt(staff.Tile.X, staff.Tile.Y) == room.Id) return;
        var spot = _sim.FindStandingTile(room);
        if (spot.HasValue) _sim.Movement.MoveTo(staff, spot.Value);
    }

    /// <summary>Hospital-wide staff such as porters wait in a corridor until they are needed.</summary>
    private void WaitInCorridor(StaffMember staff)
    {
        if (_sim.Grid.KindAt[_sim.Grid.Index(staff.Tile.X, staff.Tile.Y)] == HospitalGrid.KindCorridor) return;
        var corridor = _sim.State.Rooms.FirstOrDefault(r => _sim.Db.Rooms[r.DefId].IsCorridor && r.Status != RoomStatus.UnderConstruction);
        if (corridor == null) return;
        var spot = _sim.FindStandingTile(corridor);
        if (spot.HasValue) _sim.Movement.MoveTo(staff, spot.Value);
    }

    private void GoToBase(StaffMember staff)
    {
        string function = _sim.Db.Roles[staff.RoleId].Kind == "doctor" ? "doctor_base" : "nurse_base";
        var baseRoom = _sim.State.Rooms.FirstOrDefault(r =>
            r.Status != RoomStatus.UnderConstruction && _sim.Db.Rooms[r.DefId].Function == function
            && _sim.Db.Rooms[r.DefId].DepartmentId == staff.DepartmentId);
        // No base room yet: wait in the department's first treatment or waiting area so they are close to patients.
        baseRoom ??= _sim.State.Rooms.FirstOrDefault(r =>
            r.Status != RoomStatus.UnderConstruction && _sim.Db.Rooms[r.DefId].DepartmentId == staff.DepartmentId
            && _sim.Db.Rooms[r.DefId].Function == "waiting");
        if (baseRoom == null) return;
        if (_sim.Grid.RoomIdAt(staff.Tile.X, staff.Tile.Y) == baseRoom.Id) return;
        var spot = _sim.FindStandingTile(baseRoom);
        if (spot.HasValue) _sim.Movement.MoveTo(staff, spot.Value);
    }

    /// <summary>The tile a stationed person works from: the staff side of their desk, chair or bench.</summary>
    public TilePos? StationTile(StaffMember staff)
    {
        if (staff.RoomId == 0) return null;
        var room = _sim.RoomById(staff.RoomId);
        if (room == null) return null;
        var def = _sim.Db.Rooms[room.DefId];

        var station = staff.StationFurnitureId != 0 ? _sim.FurnitureById(staff.StationFurnitureId) : null;
        if (station == null || station.RoomId != room.Id)
        {
            staff.StationFurnitureId = 0;
            var req = def.StationedStaff.FirstOrDefault(r => StaffMatcher.MatchesAny(_sim.Db, staff, r.AnyOf));
            if (req == null || req.StationTag == "") return null;
            station = _sim.FurnitureIn(room.Id).FirstOrDefault(f =>
                _sim.Db.Furniture[f.DefId].Tags.Contains(req.StationTag)
                && !_sim.State.Staff.Any(s => s.Id != staff.Id && s.OnSite && s.StationFurnitureId == f.Id));
            if (station == null) return null;
            staff.StationFurnitureId = station.Id;
        }
        return FurnitureGeometry.AccessTile(_sim.Db.Furniture[station.DefId], station, "staff");
    }

    public bool IsAtPost(StaffMember staff)
    {
        if (staff.HasTarget || !staff.Available) return false;
        var tile = StationTile(staff);
        return tile.HasValue && staff.Tile == tile.Value;
    }
}
