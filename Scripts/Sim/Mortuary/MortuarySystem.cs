using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Mortuary;

/// <summary>A patient who died, resting in a mortuary storage unit until the funeral director collects them.</summary>
public sealed class BodyRecord
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public long DiedAt { get; set; }
    public long StoredAt { get; set; }
    public int FridgeId { get; set; }
    public bool PaperworkDone { get; set; }
    /// <summary>Earliest time the funeral director may collect (after the paperwork is done).</summary>
    public long ReleaseAfter { get; set; }
    public int TaskId { get; set; }
}

public sealed class MortuaryState
{
    public List<BodyRecord> Bodies { get; set; } = new();
    public long LastFullAlertAt { get; set; } = -1;
}

/// <summary>
/// The Mortuary. Porters bring patients who have died on a covered stretcher to a storage unit (three places per
/// unit). A mortuary technician completes the paperwork (death certificate and release forms), and the funeral
/// director collects during the day once the family is ready, which frees the place. With no free place the porter
/// takes the stretcher off site to another hospital's mortuary, which the public and the coroner notice.
/// </summary>
public sealed class MortuarySystem
{
    public const string Dept = "mortuary";
    public const int PlacesPerUnit = 3;
    private readonly Simulation _sim;

    public MortuarySystem(Simulation sim) => _sim = sim;

    private MortuaryState St => _sim.State.Mortuary;
    private long Now => _sim.State.TimeSeconds;

    public static bool IsMortuaryTask(TaskType t) => t is TaskType.MortuaryPaperwork or TaskType.MortuaryRelease;

    /// <summary>The Mortuary takes patients once a storage room is built and equipped (even overnight, when its technician is off).</summary>
    public bool Open => _sim.State.UnlockedDepartments.Contains(Dept) && StorageRooms().Any();

    private IEnumerable<Room> StorageRooms() => _sim.State.Rooms.Where(r =>
        _sim.Db.Rooms[r.DefId].Function == "mortuary" && r.Status is RoomStatus.Operational or RoomStatus.AwaitingStaff or RoomStatus.TemporarilyClosed);

    private IEnumerable<FurnitureInstance> Units() => StorageRooms()
        .SelectMany(r => _sim.FurnitureIn(r.Id)).Where(f => _sim.Db.Furniture[f.DefId].Tags.Contains("body_store"));

    public int Capacity => Units().Count() * PlacesPerUnit;

    /// <summary>Places taken: bodies stored plus stretchers already on their way.</summary>
    private int Used(int fridgeId) => St.Bodies.Count(b => b.FridgeId == fridgeId)
                                      + _sim.State.Patients.Count(p => p.MortuaryFridgeId == fridgeId);

    public int Occupied => St.Bodies.Count;

    /// <summary>
    /// Picks a storage unit for a patient who has just been collected, and returns where the porter takes them:
    /// the unit, or the site exit when there is no mortuary or it is full.
    /// </summary>
    public TilePos Destination(Patient p)
    {
        p.MortuaryFridgeId = 0;
        if (!Open) return _sim.SiteEntrance;
        var unit = Units().Where(f => Used(f.Id) < PlacesPerUnit && FurnitureGeometry.AccessTile(_sim.Db.Furniture[f.DefId], f, "staff").HasValue)
            .OrderBy(f => Math.Abs(f.X - p.Tile.X) + Math.Abs(f.Y - p.Tile.Y)).FirstOrDefault();
        if (unit == null)
        {
            _sim.State.Stats.MortuaryFullDiversions++;
            _sim.State.Reputation = Math.Max(0, _sim.State.Reputation - 1);
            if (St.LastFullAlertAt < 0 || Now - St.LastFullAlertAt > 6 * 3600)
            {
                St.LastFullAlertAt = Now;
                _sim.Events.Publish(new AlertEvent("The Mortuary is full: a patient who died had to be taken to another hospital. Add storage units or a mortuary technician.", AlertLevel.Problem));
            }
            _sim.AEFlow.Log(p, "Mortuary full: taken to another hospital's mortuary");
            return _sim.SiteEntrance;
        }
        p.MortuaryFridgeId = unit.Id;
        return FurnitureGeometry.AccessTile(_sim.Db.Furniture[unit.DefId], unit, "staff")!.Value;
    }

    /// <summary>The porter has reached the storage unit: the patient is placed in it.</summary>
    public bool Store(Patient p, StaffMember porter)
    {
        var unit = _sim.FurnitureById(p.MortuaryFridgeId);
        p.MortuaryFridgeId = 0;
        if (unit == null) return false;
        St.Bodies.Add(new BodyRecord
        {
            Id = _sim.State.AllocateId(), Name = p.Name, Age = p.Age, DiedAt = p.DiedAt, StoredAt = Now, FridgeId = unit.Id
        });
        _sim.State.Stats.MortuaryAdmissions++;
        _sim.AEFlow.Log(p, $"Placed in the Mortuary by {porter.Name}");
        return true;
    }

    public void UpdateMinute()
    {
        if (St.Bodies.Count == 0) return;
        int hour = _sim.Clock.Hour;
        foreach (var b in St.Bodies.ToList())
        {
            // A storage unit that was removed: the body goes to another hospital's mortuary.
            if (_sim.FurnitureById(b.FridgeId) == null)
            {
                var other = Units().FirstOrDefault(f => Used(f.Id) < PlacesPerUnit);
                if (other != null) { b.FridgeId = other.Id; }
                else
                {
                    St.Bodies.Remove(b);
                    _sim.State.Stats.MortuaryFullDiversions++;
                    continue;
                }
            }
            if (_sim.Tasks.ById(b.TaskId) != null) continue;
            b.TaskId = 0;
            var room = _sim.RoomById(_sim.FurnitureById(b.FridgeId)!.RoomId);
            if (room == null) continue;
            if (!b.PaperworkDone)
                b.TaskId = NewTask(TaskType.MortuaryPaperwork, room, b, _sim.Db.Mortuary.PaperworkMinutes);
            else if (Now >= b.ReleaseAfter && hour >= _sim.Db.Mortuary.CollectFromHour && hour < _sim.Db.Mortuary.CollectToHour)
                b.TaskId = NewTask(TaskType.MortuaryRelease, room, b, _sim.Db.Mortuary.ReleaseMinutes);
        }
    }

    private int NewTask(TaskType type, Room room, BodyRecord b, int minutes)
    {
        var desk = _sim.FurnitureIn(room.Id).FirstOrDefault(f => _sim.Db.Furniture[f.DefId].Tags.Contains(type == TaskType.MortuaryRelease ? "body_store" : "office_desk"));
        var unit = _sim.FurnitureById(b.FridgeId);
        var at = type == TaskType.MortuaryRelease && unit != null ? unit : desk;
        var tile = at == null ? new TilePos(room.X + 1, room.Y + 1)
            : FurnitureGeometry.AccessTile(_sim.Db.Furniture[at.DefId], at, "staff") ?? new TilePos(room.X + 1, room.Y + 1);
        var task = _sim.Tasks.Create(type, 0, minutes, 4, tile, stationRoomId: room.Id, roleId: "mortuary_technician", param: b.Id.ToString());
        return task.Id;
    }

    public void OnTaskStarted(WorkTask task, StaffMember staff) { }

    public void OnTaskCompleted(WorkTask task, StaffMember staff)
    {
        var b = St.Bodies.FirstOrDefault(x => x.Id.ToString() == task.Param);
        if (b == null) return;
        b.TaskId = 0;
        if (task.Type == TaskType.MortuaryPaperwork)
        {
            b.PaperworkDone = true;
            // The family and funeral director need a while; collection happens in the day.
            b.ReleaseAfter = b.StoredAt + (long)(_sim.Db.Mortuary.ReleaseAfterHours * 3600);
            return;
        }
        St.Bodies.Remove(b);
        _sim.State.Stats.MortuaryReleases++;
        _sim.Finance.Earn(Finance.FinanceCategory.MortuaryFees, _sim.Db.Mortuary.ReleaseFee, Dept);
        _sim.Events.Publish(new AlertEvent($"The funeral director collected {b.Name} from the Mortuary", AlertLevel.Info));
    }

    // ---------------------------------------------------------------- reporting

    public List<string> Summary()
    {
        var st = _sim.State.Stats;
        int cap = Capacity;
        var lines = new List<string>
        {
            Open ? $"Storage: {Occupied} of {cap} places in use ({Units().Count()} unit{(Units().Count() == 1 ? "" : "s")}, {PlacesPerUnit} places each)"
                 : "No Mortuary yet: patients who die are taken to another hospital's mortuary.",
            $"Awaiting paperwork: {St.Bodies.Count(b => !b.PaperworkDone)}    Ready for the funeral director: {St.Bodies.Count(b => b.PaperworkDone)}",
            $"Received: {st.MortuaryAdmissions}    Collected by funeral directors: {st.MortuaryReleases}    Sent elsewhere when full: {st.MortuaryFullDiversions}"
        };
        if (!_sim.State.Staff.Any(s => s.RoleId == "mortuary_technician") && Open)
            lines.Add("No mortuary technician: paperwork cannot be done, so nobody can be released.");
        return lines;
    }

    public IEnumerable<BodyRecord> Bodies => St.Bodies;
}
