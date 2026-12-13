using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Finance;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Staff;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Sim.Shared;

/// <summary>
/// Shared facilities in use: waiting patients pop out to the toilet, the café or a vending machine (keeping
/// their seat), rooms get dirty with use, and cleaners put them right. Clean, well-provided hospitals keep
/// patients happier; dirty ones cost satisfaction and, slowly, reputation.
/// </summary>
public sealed class AmenitySystem
{
    private readonly Simulation _sim;
    private int _lastNoToiletAlertDay = -1;
    private int _lastDirtyAlertDay = -1;

    public AmenitySystem(Simulation sim) => _sim = sim;

    private SharedFacilitySettings Cfg => _sim.Db.SharedFacilities;
    private long Now => _sim.State.TimeSeconds;

    public bool Tracks(Room r) => _sim.Db.Rooms[r.DefId].TracksCleanliness;

    public static string CleanlinessLabel(double c) => c >= 85 ? "Spotless" : c >= 70 ? "Clean" : c >= 50 ? "Needs a clean" : c >= 15 ? "Dirty" : "Filthy";

    public void UpdateMinute()
    {
        UpdateCleanliness();
        foreach (var p in _sim.State.Patients.ToList()) UpdatePatient(p);
    }

    // ---------------------------------------------------------------- cleanliness and cleaners

    public void RecordUse(Room room, double dirt)
    {
        room.UsesToday++;
        room.Cleanliness = Math.Clamp(room.Cleanliness - dirt, 0, 100);
    }

    private void UpdateCleanliness()
    {
        var occupants = new Dictionary<int, int>();
        foreach (var p in _sim.State.Patients)
        {
            int rid = _sim.Grid.RoomIdAt(p.Tile.X, p.Tile.Y);
            if (rid != 0) occupants[rid] = occupants.GetValueOrDefault(rid) + 1;
        }
        bool hasCleaner = _sim.State.Staff.Any(s => s.RoleId == "cleaner");
        foreach (var room in _sim.State.Rooms)
        {
            if (!Tracks(room) || room.Status == RoomStatus.UnderConstruction) continue;
            room.Cleanliness = Math.Max(0, room.Cleanliness - Cfg.CleanlinessDecayPerMinute - occupants.GetValueOrDefault(room.Id) * Cfg.CleanlinessPerOccupantPerMinute);
            if (room.Cleanliness < Cfg.CleanBelow && hasCleaner) EnsureCleaningTask(room);
            if (!hasCleaner && room.Cleanliness < Cfg.DirtyBelow && _lastDirtyAlertDay != _sim.Clock.Day)
            {
                _lastDirtyAlertDay = _sim.Clock.Day;
                _sim.Events.Publish(new AlertEvent($"The {_sim.Db.Rooms[room.DefId].Name} is getting dirty. Hire a cleaner on the Staff screen.", AlertLevel.Warning));
            }
        }
    }

    private void EnsureCleaningTask(Room room)
    {
        string key = room.Id.ToString();
        if (_sim.State.Tasks.Any(t => t.Type == TaskType.Clean && t.Param == key)) return;
        var spot = _sim.FindStandingTile(room);
        if (!spot.HasValue) return;
        // Filthy rooms jump the queue.
        int priority = room.Cleanliness < Cfg.DirtyBelow ? 3 : 4;
        _sim.Tasks.Create(TaskType.Clean, 0, Cfg.CleanMinutes, priority, spot.Value, param: key, roleId: "cleaner");
    }

    public void OnCleaned(WorkTask task)
    {
        if (int.TryParse(task.Param, out int id) && _sim.RoomById(id) is { } room) room.Cleanliness = 100;
    }

    public void EndOfDay()
    {
        var tracked = _sim.State.Rooms.Where(r => Tracks(r) && r.Status != RoomStatus.UnderConstruction).ToList();
        foreach (var r in _sim.State.Rooms)
        {
            r.UsesYesterday = r.UsesToday;
            r.UsesToday = 0;
        }
        if (tracked.Count == 0) return;
        double avg = tracked.Average(r => r.Cleanliness);
        _sim.State.Reputation = Math.Clamp(_sim.State.Reputation + (avg - 70) * Cfg.CleanlinessReputationPerDay, 0, 100);
    }

    // ---------------------------------------------------------------- patient errands

    private static bool IsWaiting(Patient p) => p.State is PatientState.WaitingTriage or PatientState.WaitingTreatment;

    private void UpdatePatient(Patient p)
    {
        if (p.OnErrand)
        {
            ContinueErrand(p);
            return;
        }
        if (!IsWaiting(p) || p.HasTarget || p.CarriedById != 0) return;
        // Only the walking wounded wander off; the sickest stay where the nurses can see them.
        if (p.TriageCategory is 1 or 2) return;
        var room = _sim.RoomById(p.RoomId);
        if (room == null || _sim.Db.Rooms[room.DefId].Function != "waiting") return;

        if (Tracks(room) && room.Cleanliness < Cfg.DirtyBelow)
            p.SatisfactionAdjust -= Cfg.DirtyPenaltyPerMinute * (Cfg.DirtyBelow - room.Cleanliness) / Cfg.DirtyBelow * 2;

        if (p.NextErrandAt == 0)
        {
            p.NextErrandAt = Now + _sim.Rng.Range(Cfg.FirstErrandMinutesMin, Cfg.FirstErrandMinutesMax + 1) * 60L;
            return;
        }
        if (Now < p.NextErrandAt) return;
        StartErrand(p, _sim.Rng.Chance(Cfg.ToiletShare) ? "toilet" : "refreshment");
    }

    /// <summary>Sends a waiting patient off on an errand. Returns false when there was nowhere to go.</summary>
    public bool StartErrand(Patient p, string need)
    {
        if (need == "toilet")
        {
            var toilets = UsableFurniture("toilet", "toilet").ToList();
            if (toilets.Count == 0)
            {
                bool anyToiletRooms = _sim.RoomsWithFunction("toilet", operationalOnly: true).Any();
                if (!anyToiletRooms)
                {
                    p.SatisfactionAdjust -= Cfg.NoToiletPenalty;
                    p.NextErrandAt = Now + Cfg.NextErrandMinutesMax * 60L;
                    if (_lastNoToiletAlertDay != _sim.Clock.Day && _sim.Departments.IsUnlocked("shared"))
                    {
                        _lastNoToiletAlertDay = _sim.Clock.Day;
                        _sim.Events.Publish(new AlertEvent("Patients are asking where the toilets are. Build toilets (Shared Facilities).", AlertLevel.Warning));
                    }
                }
                else p.NextErrandAt = Now + 5 * 60L; // all busy: try again shortly
                return false;
            }
            return Go(p, "toilet", Nearest(p, toilets));
        }

        var counters = CafeOpen() ? UsableFurniture("cafe", "cafe_counter").ToList() : new List<FurnitureInstance>();
        if (counters.Count > 0) return Go(p, "cafe", Nearest(p, counters));
        var vending = _sim.State.Furniture.Where(f => _sim.Db.Furniture[f.DefId].Tags.Contains("vending") && f.OccupantId == 0 && Reachable(f)).ToList();
        if (vending.Count > 0) return Go(p, "vending", Nearest(p, vending));
        p.SatisfactionAdjust -= Cfg.NoRefreshmentPenalty;
        p.NextErrandAt = Now + Cfg.NextErrandMinutesMin * 60L;
        return false;
    }

    /// <summary>The café serves only while a catering assistant is behind the counter.</summary>
    public bool CafeOpen() => _sim.RoomsWithFunction("cafe", operationalOnly: true)
        .Any(r => _sim.State.Staff.Any(s => s.RoomId == r.Id && s.Available));

    private IEnumerable<FurnitureInstance> UsableFurniture(string roomFunction, string tag)
    {
        foreach (var room in _sim.RoomsWithFunction(roomFunction, operationalOnly: true))
        {
            // A filthy toilet or café is out of use until a cleaner has been.
            if (Tracks(room) && room.Cleanliness < Cfg.UnusableBelow) continue;
            foreach (var f in _sim.FurnitureIn(room.Id))
                if (f.OccupantId == 0 && _sim.Db.Furniture[f.DefId].Tags.Contains(tag))
                    yield return f;
        }
    }

    private bool Reachable(FurnitureInstance f)
    {
        var tile = FurnitureGeometry.AccessTile(_sim.Db.Furniture[f.DefId], f, "user");
        return tile.HasValue && _sim.ReachableFromEntrance[_sim.Grid.Index(tile.Value.X, tile.Value.Y)];
    }

    private static FurnitureInstance Nearest(Patient p, List<FurnitureInstance> items) =>
        items.OrderBy(f => Math.Abs(f.X - p.Tile.X) + Math.Abs(f.Y - p.Tile.Y)).First();

    private bool Go(Patient p, string errand, FurnitureInstance f)
    {
        var tile = FurnitureGeometry.AccessTile(_sim.Db.Furniture[f.DefId], f, "user") ?? new TilePos(f.X, f.Y);
        if (!_sim.Movement.MoveTo(p, tile)) return false;
        // Toilets are one at a time; the café counter and vending machines serve a queue.
        if (errand == "toilet") f.OccupantId = p.Id;
        p.Errand = errand;
        p.ErrandFurnitureId = f.Id;
        p.ErrandUntil = 0;
        return true;
    }

    private void ContinueErrand(Patient p)
    {
        var f = _sim.FurnitureById(p.ErrandFurnitureId);
        if (!IsWaiting(p) || f == null || p.Stuck)
        {
            EndErrand(p, interrupted: true);
            return;
        }
        if (p.ErrandUntil == 0)
        {
            if (p.HasTarget) return;
            var room = _sim.RoomById(f.RoomId);
            switch (p.Errand)
            {
                case "toilet":
                    p.ErrandUntil = Now + Cfg.ToiletMinutes * 60L;
                    p.SatisfactionAdjust += Cfg.ToiletSatisfaction;
                    if (room != null) RecordUse(room, Cfg.ToiletUseDirt);
                    break;
                case "cafe":
                    p.ErrandUntil = Now + Cfg.CafeMinutes * 60L;
                    p.SatisfactionAdjust += Cfg.CafeSatisfaction;
                    _sim.Finance.Earn(FinanceCategory.Retail, Cfg.CafeSpend, "shared");
                    if (room != null) RecordUse(room, Cfg.CafeUseDirt);
                    break;
                default:
                    p.ErrandUntil = Now + Cfg.VendingMinutes * 60L;
                    p.SatisfactionAdjust += Cfg.VendingSatisfaction;
                    _sim.Finance.Earn(FinanceCategory.Retail, Cfg.VendingSpend, "shared");
                    if (room != null && Tracks(room)) room.UsesToday++;
                    break;
            }
            return;
        }
        if (Now >= p.ErrandUntil) EndErrand(p, interrupted: false);
    }

    public void EndErrand(Patient p, bool interrupted)
    {
        var f = _sim.FurnitureById(p.ErrandFurnitureId);
        if (f != null && f.OccupantId == p.Id) f.OccupantId = 0;
        p.Errand = "";
        p.ErrandFurnitureId = 0;
        p.ErrandUntil = 0;
        p.NextErrandAt = Now + _sim.Rng.Range(Cfg.NextErrandMinutesMin, Cfg.NextErrandMinutesMax + 1) * 60L;
        // Back to their seat: the waiting-room logic walks them there next minute.
        if (!interrupted && IsWaiting(p)) _sim.Movement.Stop(p);
    }

    /// <summary>A short summary of shared facilities for the Departments screen.</summary>
    public List<string> Summary()
    {
        var lines = new List<string>();
        foreach (var r in _sim.State.Rooms.Where(Tracks))
        {
            var def = _sim.Db.Rooms[r.DefId];
            lines.Add($"{def.Name}: {CleanlinessLabel(r.Cleanliness)} ({r.Cleanliness:F0}%), used {r.UsesYesterday} times yesterday");
        }
        int toilets = _sim.State.Furniture.Count(f => _sim.Db.Furniture[f.DefId].Tags.Contains("toilet"));
        int vending = _sim.State.Furniture.Count(f => _sim.Db.Furniture[f.DefId].Tags.Contains("vending"));
        lines.Add($"Toilets: {toilets}    Vending machines: {vending}    Café: {(CafeOpen() ? "open" : _sim.RoomsWithFunction("cafe", true).Any() ? "closed now" : "none")}");
        int cleaners = _sim.State.Staff.Count(s => s.RoleId == "cleaner");
        lines.Add($"Cleaners employed: {cleaners}" + (cleaners == 0 ? " (rooms will get dirty)" : ""));
        return lines;
    }
}

/// <summary>Whether the HR and Finance offices are open for business, and what that changes.</summary>
public sealed class ManagementOffices
{
    private readonly Simulation _sim;
    public ManagementOffices(Simulation sim) => _sim = sim;

    /// <summary>An operational HR office: its staff need not be at their desks for the policies to apply.</summary>
    public bool HrActive => _sim.RoomsWithFunction("hr", operationalOnly: true).Any();
    public bool FinanceActive => _sim.RoomsWithFunction("finance", operationalOnly: true).Any();
}
