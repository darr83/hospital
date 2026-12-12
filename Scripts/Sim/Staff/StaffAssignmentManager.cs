using System;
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

    /// <summary>The stationed-staff requirement this person could fill in the room on any shift, if one still has a vacancy.</summary>
    public StaffRequirement? OpenRequirementFor(StaffMember staff, Room room) =>
        _sim.Shifts.Shifts.Select(sh => OpenRequirementFor(staff, room, sh.Id)).FirstOrDefault(r => r != null);

    /// <summary>Room requirements count per shift: a one-receptionist desk needs one on days and one on nights.</summary>
    public StaffRequirement? OpenRequirementFor(StaffMember staff, Room room, string shiftId)
    {
        var def = _sim.Db.Rooms[room.DefId];
        if (!RoomNeedsShift(def, shiftId)) return null;
        foreach (var req in def.StationedStaff)
        {
            if (!StaffMatcher.MatchesAny(_sim.Db, staff, req.AnyOf)) continue;
            int have = _sim.State.Staff.Count(s => s.Id != staff.Id && !s.Agency && s.RoomId == room.Id && s.Shift == shiftId && StaffMatcher.MatchesAny(_sim.Db, s, req.AnyOf));
            if (have < req.Count) return req;
        }
        return null;
    }

    /// <summary>Rooms such as offices and the café only open on some shifts; empty means around the clock.</summary>
    public static bool RoomNeedsShift(RoomDefinition def, string shiftId) => def.Shifts.Count == 0 || def.Shifts.Contains(shiftId);

    public bool HasVacancyOnShift(StaffMember staff, Room room, string shiftId) => OpenRequirementFor(staff, room, shiftId) != null;

    public bool CanJoinFloorTeam(StaffMember staff, string departmentId)
    {
        var role = _sim.Db.Roles[staff.RoleId];
        if (role.Kind == "other") return false;
        return _sim.Db.Specialities.TryGetValue(staff.SpecialityId, out var spec) && spec.Departments.Contains(departmentId);
    }

    public (bool Ok, string Message) AssignToRoom(int staffId, int roomId, bool allowShiftChange = true)
    {
        var staff = _sim.StaffById(staffId);
        var room = _sim.RoomById(roomId);
        if (staff == null || room == null) return (false, "Staff member or room no longer exists");
        var def = _sim.Db.Rooms[room.DefId];
        // Their own shift first; otherwise they move to the shift that has the gap.
        string? shift = OpenRequirementFor(staff, room, staff.Shift) != null ? staff.Shift
            : !allowShiftChange ? null
            : _sim.Shifts.Shifts.Select(sh => sh.Id).FirstOrDefault(id => OpenRequirementFor(staff, room, id) != null);
        if (shift == null)
            return (false, $"{staff.Name} is not qualified for a vacancy in the {def.Name}");
        Release(staff);
        bool moved = shift != staff.Shift;
        if (moved) _sim.Shifts.SetShift(staff.Id, shift);
        staff.RoomId = roomId;
        staff.DepartmentId = def.DepartmentId;
        _sim.Events.Publish(new StaffChangedEvent());
        return (true, $"{staff.Name} assigned to the {def.Name}" + (moved ? $" on {_sim.Shifts.ShiftName(shift).ToLowerInvariant()}s" : ""));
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
        return role.HospitalWide || (role.Kind == "other" && role.Departments.Contains("*"));
    }

    public bool IsUnassigned(StaffMember s) => s.RoomId == 0 && s.DepartmentId == "" && !IsHospitalWide(s);

    /// <summary>Automatic assignment: fills room vacancies first, then puts remaining doctors and nurses on a matching floor team.</summary>
    public int AutoAssignAll()
    {
        int assigned = 0;
        // Dedicated roles (phlebotomist, receptionist...) take their rooms first, so a nurse is only stationed
        // somewhere like the Blood Room when nobody more suitable is free.
        // Everyone tries their own shift first. Only dedicated roles then switch shift to fill a gap; spare
        // doctors and nurses join the floor team on their own shift instead.
        foreach (var (dedicatedPass, ownShift) in new[] { (true, true), (false, true), (true, false) })
        {
            foreach (var room in _sim.State.Rooms)
            {
                foreach (var staff in _sim.State.Staff.Where(IsUnassigned).ToList())
                {
                    if ((_sim.Db.Roles[staff.RoleId].Kind == "other") != dedicatedPass) continue;
                    var req = ownShift ? OpenRequirementFor(staff, room, staff.Shift) : OpenRequirementFor(staff, room);
                    if (req != null && NeedsStationedBeforePool(staff, room) && AssignToRoom(staff.Id, room.Id, allowShiftChange: !ownShift).Ok)
                        assigned++;
                }
            }
        }
        foreach (var staff in _sim.State.Staff.Where(IsUnassigned).ToList())
        {
            // A floor team that is short of this kind of person first (a cardiologist to the Heart Ward, not Outpatients).
            var home = _sim.Db.Specialities.TryGetValue(staff.SpecialityId, out var sp) ? sp.Departments : new List<string>();
            // Then their speciality's own department first (an ENT surgeon to ENT rather than Outpatients).
            foreach (var dept in _sim.State.UnlockedDepartments.OrderBy(d => FloorGap(staff, d) ? 0 : 1)
                         .ThenBy(d => home.IndexOf(d) is var i && i >= 0 ? i : 99).ToList())
                if (CanJoinFloorTeam(staff, dept) && AssignToDepartment(staff.Id, dept).Ok)
                {
                    assigned++;
                    break;
                }
        }
        return assigned;
    }

    /// <summary>True when a room or the department's floor team on this person's shift still needs somebody like them.</summary>
    private bool FloorGap(StaffMember staff, string dept)
    {
        var reqs = _sim.State.Rooms.Where(r => _sim.Db.Rooms[r.DefId].DepartmentId == dept).SelectMany(r => _sim.Db.Rooms[r.DefId].PoolStaff)
            .Concat(_sim.Db.Departments.TryGetValue(dept, out var d) ? d.RequiredStaff : Enumerable.Empty<StaffRequirement>());
        foreach (var req in reqs)
        {
            if (!StaffMatcher.MatchesAny(_sim.Db, staff, req.AnyOf)) continue;
            int have = _sim.State.Staff.Count(s => s.RoomId == 0 && s.DepartmentId == dept && s.Shift == staff.Shift && StaffMatcher.MatchesAny(_sim.Db, s, req.AnyOf));
            if (have < req.Count) return true;
        }
        return false;
    }

    /// <summary>Keeps at least one nurse for the floor team instead of stationing every nurse in rooms.</summary>
    private bool NeedsStationedBeforePool(StaffMember staff, Room room)
    {
        var role = _sim.Db.Roles[staff.RoleId];
        if (role.Kind == "other") return true;
        string dept = _sim.Db.Rooms[room.DefId].DepartmentId;
        // Departments without a floor team (Radiology's radiologists) station everyone.
        if (dept != "" && _sim.Db.Departments.TryGetValue(dept, out var d) && d.RequiredStaff.Count == 0) return true;
        bool poolHasOne = _sim.State.Staff.Any(s => s.Id != staff.Id && s.RoomId == 0 && s.DepartmentId == dept && s.RoleId == staff.RoleId && s.Shift == staff.Shift);
        int unassignedSameRole = _sim.State.Staff.Count(s => IsUnassigned(s) && s.RoleId == staff.RoleId && s.Shift == staff.Shift && CanJoinFloorTeam(s, dept));
        return poolHasOne || unassignedSameRole > 1;
    }

    /// <summary>Every post and how well each shift covers it: room stations and department floor teams.</summary>
    public List<CoverLine> Cover()
    {
        var lines = new List<CoverLine>();
        var shifts = _sim.Shifts.Shifts;
        foreach (var room in _sim.State.Rooms)
        {
            var def = _sim.Db.Rooms[room.DefId];
            foreach (var req in def.StationedStaff)
            {
                var members = _sim.State.Staff.Where(s => !s.Agency && s.RoomId == room.Id && StaffMatcher.MatchesAny(_sim.Db, s, req.AnyOf)).ToList();
                lines.Add(new CoverLine(def.Name, req.Label, def.DepartmentId, req.Count,
                    shifts.Select(sh => members.Count(m => m.Shift == sh.Id)).ToArray(),
                    shifts.Select(sh => members.Count(m => m.Shift == sh.Id && m.Duty is StaffDuty.Sick)).ToArray(), room.Id)
                {
                    Needed = shifts.Select(sh => RoomNeedsShift(def, sh.Id)).ToArray()
                });
            }
        }
        foreach (var dept in _sim.Db.Departments.Values.Where(d => _sim.State.UnlockedDepartments.Contains(d.Id)))
        {
            if (!_sim.State.Rooms.Any(r => _sim.Db.Rooms[r.DefId].DepartmentId == dept.Id)) continue;
            foreach (var req in dept.RequiredStaff)
            {
                var members = _sim.State.Staff.Where(s => !s.Agency && s.DepartmentId == dept.Id && s.RoomId == 0 && StaffMatcher.MatchesAny(_sim.Db, s, req.AnyOf)).ToList();
                lines.Add(new CoverLine($"{dept.Name} floor team", req.Label, dept.Id, req.Count,
                    shifts.Select(sh => members.Count(m => m.Shift == sh.Id)).ToArray(),
                    shifts.Select(sh => members.Count(m => m.Shift == sh.Id && m.Duty is StaffDuty.Sick)).ToArray(), 0));
            }
        }
        return lines;
    }

    public List<string> Shortages()
    {
        var list = new List<string>();
        var shifts = _sim.Shifts.Shifts;
        foreach (var line in Cover())
            for (int i = 0; i < shifts.Count; i++)
                if (line.NeededOn(i) && line.Have[i] < line.Need)
                    list.Add($"{line.Post} ({shifts[i].Name.ToLowerInvariant()}s): needs {line.Need - line.Have[i]} × {line.Label}");
        return list;
    }

    public int ShortageCount(string departmentId)
    {
        if (departmentId == "") return 0;
        return Cover().Where(l => l.DepartmentId == departmentId).Sum(l => l.Have.Select((h, i) => l.NeededOn(i) ? Math.Max(0, l.Need - h) : 0).Sum());
    }

    public string AssignmentText(StaffMember s)
    {
        if (s.RoomId != 0 && _sim.RoomById(s.RoomId) is { } room) return _sim.Db.Rooms[room.DefId].Name;
        if (s.DepartmentId != "") return $"{_sim.Db.Departments[s.DepartmentId].Name} floor team";
        if (IsHospitalWide(s)) return "Hospital-wide";
        return "Unassigned";
    }
}

/// <summary>One post on the cover table: how many it needs on each shift, and how many it has (and how many of those are off sick).</summary>
public sealed record CoverLine(string Post, string Label, string DepartmentId, int Need, int[] Have, int[] Sick, int RoomId)
{
    /// <summary>Which shifts this post runs on. Null means every shift.</summary>
    public bool[]? Needed { get; init; }
    public bool NeededOn(int shiftIndex) => Needed == null || Needed[shiftIndex];
}
