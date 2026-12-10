using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Staff;

/// <summary>Puts staff where they work: stationed in a specific room, or on a department's floor team.</summary>
public sealed class StaffAssignmentManager
{
    private readonly Simulation _sim;

    public StaffAssignmentManager(Simulation sim) => _sim = sim;

    /// <summary>The stationed-staff requirement this person could fill in the room, if it still has a vacancy.</summary>
    public StaffRequirement? OpenRequirementFor(StaffMember staff, Room room)
    {
        var def = _sim.Db.Rooms[room.DefId];
        foreach (var req in def.StationedStaff)
        {
            if (!StaffMatcher.MatchesAny(_sim.Db, staff, req.AnyOf)) continue;
            int have = _sim.State.Staff.Count(s => s.Id != staff.Id && s.RoomId == room.Id && StaffMatcher.MatchesAny(_sim.Db, s, req.AnyOf));
            if (have < req.Count) return req;
        }
        return null;
    }

    public bool CanJoinFloorTeam(StaffMember staff, string departmentId)
    {
        var role = _sim.Db.Roles[staff.RoleId];
        if (role.Kind == "other") return false;
        return _sim.Db.Specialities.TryGetValue(staff.SpecialityId, out var spec) && spec.Departments.Contains(departmentId);
    }

    public (bool Ok, string Message) AssignToRoom(int staffId, int roomId)
    {
        var staff = _sim.StaffById(staffId);
        var room = _sim.RoomById(roomId);
        if (staff == null || room == null) return (false, "Staff member or room no longer exists");
        var def = _sim.Db.Rooms[room.DefId];
        if (OpenRequirementFor(staff, room) == null)
            return (false, $"{staff.Name} is not qualified for a vacancy in the {def.Name}");
        Release(staff);
        staff.RoomId = roomId;
        staff.DepartmentId = def.DepartmentId;
        _sim.Events.Publish(new StaffChangedEvent());
        return (true, $"{staff.Name} assigned to the {def.Name}");
    }

    public (bool Ok, string Message) AssignToDepartment(int staffId, string departmentId)
    {
        var staff = _sim.StaffById(staffId);
        if (staff == null) return (false, "Staff member no longer exists");
        if (!CanJoinFloorTeam(staff, departmentId))
            return (false, $"{staff.Name} does not have a speciality for that department");
        Release(staff);
        staff.DepartmentId = departmentId;
        _sim.Events.Publish(new StaffChangedEvent());
        return (true, $"{staff.Name} joined the {_sim.Db.Departments[departmentId].Name} floor team");
    }

    public void Unassign(int staffId)
    {
        var staff = _sim.StaffById(staffId);
        if (staff == null) return;
        Release(staff);
        _sim.Events.Publish(new StaffChangedEvent());
    }

    private void Release(StaffMember staff)
    {
        if (staff.TaskId != 0) _sim.Tasks.ReleaseStaff(staff);
        staff.RoomId = 0;
        staff.StationFurnitureId = 0;
        staff.DepartmentId = "";
    }

    public (bool Ok, string Message) Dismiss(int staffId)
    {
        var staff = _sim.StaffById(staffId);
        if (staff == null) return (false, "Staff member no longer exists");
        Release(staff);
        _sim.State.Staff.Remove(staff);
        _sim.Events.Publish(new StaffChangedEvent());
        return (true, $"{staff.Name} has left the hospital");
    }

    /// <summary>Roles such as porters serve the whole hospital and are never assigned to a room.</summary>
    public bool IsHospitalWide(StaffMember s)
    {
        var role = _sim.Db.Roles[s.RoleId];
        return role.Kind == "other" && role.Departments.Contains("*");
    }

    public bool IsUnassigned(StaffMember s) => s.RoomId == 0 && s.DepartmentId == "" && !IsHospitalWide(s);

    /// <summary>Automatic assignment: fills room vacancies first, then puts remaining doctors and nurses on a matching floor team.</summary>
    public int AutoAssignAll()
    {
        int assigned = 0;
        // Dedicated roles (phlebotomist, receptionist...) take their rooms first, so a nurse is only stationed
        // somewhere like the Blood Room when nobody more suitable is free.
        foreach (bool dedicatedPass in new[] { true, false })
        {
            foreach (var room in _sim.State.Rooms)
            {
                foreach (var staff in _sim.State.Staff.Where(IsUnassigned).ToList())
                {
                    if ((_sim.Db.Roles[staff.RoleId].Kind == "other") != dedicatedPass) continue;
                    if (OpenRequirementFor(staff, room) != null && NeedsStationedBeforePool(staff, room) && AssignToRoom(staff.Id, room.Id).Ok)
                        assigned++;
                }
            }
        }
        foreach (var staff in _sim.State.Staff.Where(IsUnassigned).ToList())
        {
            foreach (var dept in _sim.State.UnlockedDepartments)
                if (CanJoinFloorTeam(staff, dept) && AssignToDepartment(staff.Id, dept).Ok)
                {
                    assigned++;
                    break;
                }
        }
        return assigned;
    }

    /// <summary>Keeps at least one nurse for the floor team instead of stationing every nurse in rooms.</summary>
    private bool NeedsStationedBeforePool(StaffMember staff, Room room)
    {
        var role = _sim.Db.Roles[staff.RoleId];
        if (role.Kind == "other") return true;
        string dept = _sim.Db.Rooms[room.DefId].DepartmentId;
        bool poolHasOne = _sim.State.Staff.Any(s => s.Id != staff.Id && s.RoomId == 0 && s.DepartmentId == dept && s.RoleId == staff.RoleId);
        int unassignedSameRole = _sim.State.Staff.Count(s => IsUnassigned(s) && s.RoleId == staff.RoleId && CanJoinFloorTeam(s, dept));
        return poolHasOne || unassignedSameRole > 1;
    }

    public List<string> Shortages()
    {
        var list = new List<string>();
        foreach (var room in _sim.State.Rooms)
        {
            var def = _sim.Db.Rooms[room.DefId];
            foreach (var req in def.StationedStaff)
            {
                int have = _sim.State.Staff.Count(s => s.RoomId == room.Id && StaffMatcher.MatchesAny(_sim.Db, s, req.AnyOf));
                if (have < req.Count) list.Add($"{def.Name}: needs {req.Count - have} × {req.Label}");
            }
        }
        foreach (var dept in _sim.Db.Departments.Values.Where(d => _sim.State.UnlockedDepartments.Contains(d.Id)))
        {
            if (!_sim.State.Rooms.Any(r => _sim.Db.Rooms[r.DefId].DepartmentId == dept.Id)) continue;
            foreach (var req in dept.RequiredStaff)
            {
                int have = _sim.State.Staff.Count(s => s.DepartmentId == dept.Id && s.RoomId == 0 && StaffMatcher.MatchesAny(_sim.Db, s, req.AnyOf));
                if (have < req.Count) list.Add($"{dept.Name} floor team: needs {req.Count - have} × {req.Label}");
            }
        }
        return list;
    }

    public string AssignmentText(StaffMember s)
    {
        if (s.RoomId != 0 && _sim.RoomById(s.RoomId) is { } room) return _sim.Db.Rooms[room.DefId].Name;
        if (s.DepartmentId != "") return $"{_sim.Db.Departments[s.DepartmentId].Name} floor team";
        if (IsHospitalWide(s)) return "Hospital-wide";
        return "Unassigned";
    }
}
