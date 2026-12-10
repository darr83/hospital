using System;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Dev;
using BlueprintHospital.Sim.Medical;
using BlueprintHospital.Sim.Patients;
using BlueprintHospital.Sim.Save;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Tests;

public static class SimulationTests
{
    private static Simulation New(ulong seed = 42) => Simulation.NewGame(TestRunner.LoadDb(), seed);

    [Test]
    public static void Data_LoadsAndValidates()
    {
        var db = TestRunner.LoadDb();
        Check.Equal(10, db.Illnesses.Count, "starter illnesses");
        Check.True(db.Rooms.Count >= 14, "all 13 A&E rooms plus corridor");
        Check.True(db.Roles.ContainsKey("doctor") && db.Roles.ContainsKey("porter"), "roles");
    }

    [Test]
    public static void Clock_AdvancesInFixedSteps()
    {
        var sim = New();
        long start = sim.State.TimeSeconds;
        sim.RunMinutes(90);
        Check.Equal(start + 90 * 60, sim.State.TimeSeconds, "90 minutes");
        sim.SpeedIndex = 0;
        sim.Advance(10);
        Check.Equal(start + 90 * 60, sim.State.TimeSeconds, "paused clock does not move");
        sim.SpeedIndex = 4;
        sim.Advance(1.0);
        Check.Equal(start + 98 * 60, sim.State.TimeSeconds, "8x speed: one real second is eight game minutes");
    }

    [Test]
    public static void Construction_ValidatesWithClearReasons()
    {
        var sim = New();
        var tooSmall = sim.Validation.ValidateNew("ae_majors", new TileRect(10, 10, 2, 2), "standard");
        Check.True(!tooSmall.Ok && tooSmall.Summary.Contains("Too small"), "too small is refused: " + tooSmall.Summary);
        var offPlot = sim.Validation.ValidateNew("ae_waiting", new TileRect(145, 145, 6, 6), "standard");
        Check.True(!offPlot.Ok && offPlot.Summary.Contains("plot"), "off plot is refused");
        Check.True(sim.Construction.BuildRoom("ae_waiting", new TileRect(20, 20, 6, 6), "standard", false).Ok, "valid room builds");
        var overlap = sim.Validation.ValidateNew("ae_triage", new TileRect(22, 22, 4, 4), "standard");
        Check.True(!overlap.Ok && overlap.Summary.Contains("Overlaps"), "overlap is refused");
        sim.State.Finance.Balance = 100;
        var poor = sim.Validation.ValidateNew("ae_triage", new TileRect(40, 40, 4, 4), "standard");
        Check.True(!poor.Ok && poor.Summary.Contains("money"), "unaffordable is refused");
    }

    [Test]
    public static void Construction_RoomGetsWallsDoorAndFurniture()
    {
        var sim = New();
        double before = sim.Finance.Balance;
        sim.Construction.BuildRoom("corridor", new TileRect(20, 30, 12, 2), "standard", false);
        var result = sim.Construction.BuildRoom("ae_triage", new TileRect(22, 26, 4, 4), "standard", true);
        Check.True(result.Ok, result.Message);
        var room = result.Room!;
        Check.True(sim.Finance.Balance < before, "money was spent");
        Check.True(sim.Grid.HasWall(new EdgePos(22, 26, EdgeDir.Horizontal)), "wall against grass");
        Check.True(sim.Construction.RoomHasDoor(room), "door fitted automatically");
        Check.True(sim.Construction.DoorsOf(room).Any(e => e.Dir == EdgeDir.Horizontal && e.Y == 30), "door faces the corridor");
        Check.True(sim.FurnitureIn(room.Id).Count >= 3, "auto furnished");
        Check.Equal(RoomStatus.UnderConstruction, room.Status, "starts under construction");
        sim.RunMinutes(60);
        Check.Equal(RoomStatus.AwaitingStaff, room.Status, "equipped but unstaffed");
    }

    [Test]
    public static void Furniture_CannotBlockDoorsOrOverlap()
    {
        var sim = New();
        var room = sim.Construction.BuildRoom("ae_waiting", new TileRect(20, 20, 5, 5), "standard", false).Room!;
        var inside = sim.Construction.DoorInsideTiles(room).First();
        Check.True(!sim.FurniturePlacement.Validate("filing_cabinet", inside.X, inside.Y, 0).Ok, "cannot block the doorway");
        Check.True(!sim.FurniturePlacement.Validate("filing_cabinet", 5, 5, 0).Ok, "cannot place outside a room");
        var (item, _) = sim.FurniturePlacement.Place("filing_cabinet", 22, 22, 0, "standard");
        Check.True(item != null, "valid placement works");
        Check.True(!sim.FurniturePlacement.Validate("plant", 22, 22, 0).Ok, "cannot overlap");
        Check.True(sim.FurniturePlacement.Move(item!.Id, 23, 23, 1).Ok, "can move and rotate");
        Check.True(sim.FurniturePlacement.Remove(item.Id).Ok, "can remove");
    }

    [Test]
    public static void Resize_WarnsBeforeRemovingFurniture()
    {
        var sim = New();
        var room = sim.Construction.BuildRoom("ae_waiting", new TileRect(20, 20, 8, 8), "standard", true).Room!;
        int count = sim.FurnitureIn(room.Id).Count;
        var shrink = sim.Construction.ResizeRoom(room.Id, new TileRect(20, 20, 4, 4), confirmRemoveFurniture: false);
        Check.True(!shrink.Ok && shrink.NeedsConfirmation && shrink.DisplacedFurniture.Count > 0, "asks before removing furniture");
        Check.Equal(count, sim.FurnitureIn(room.Id).Count, "nothing removed without confirmation");
        Check.True(sim.Construction.ResizeRoom(room.Id, new TileRect(20, 20, 4, 4), true).Ok, "confirmed shrink works");
        Check.True(sim.FurnitureIn(room.Id).Count < count, "furniture that no longer fits is gone");
        Check.True(sim.Construction.RoomHasDoor(room), "still has a door");
        Check.True(sim.Construction.ResizeRoom(room.Id, new TileRect(20, 20, 9, 6), false).Ok, "can grow");
    }

    [Test]
    public static void Pathfinding_RespectsWallsAndDoors()
    {
        var sim = New();
        var room = sim.Construction.BuildRoom("ae_waiting", new TileRect(20, 20, 5, 5), "standard", false).Room!;
        var path = sim.Paths.FindPath(new TilePos(10, 10), new TilePos(22, 22));
        Check.True(path != null, "can walk in through the door");
        var door = sim.Construction.DoorsOf(room).First();
        sim.Construction.ToggleDoor(door);
        Check.True(sim.Paths.FindPath(new TilePos(10, 10), new TilePos(22, 22)) == null, "no door means no way in");
    }

    [Test]
    public static void Differential_SeparatesHeartAttackFromAnginaWithTroponin()
    {
        var sim = New();
        var p = new Patient { Age = 60, ArrivalSource = ArrivalSource.Ambulance };
        p.KnownSymptoms.Add("chest_pain");
        var before = DifferentialEngine.Build(sim.Db, sim.Clinical.UnlockedIllnesses(), p);
        Check.True(before.Count >= 2 && before[0].Confidence < 0.8, "chest pain alone is not enough to be sure");
        Check.True(Math.Abs(before.Sum(e => e.Confidence) - 1) < 1e-9, "confidences sum to 100%");
        p.TestResults.Add(new TestResult { TestId = "troponin", Positive = true });
        var after = DifferentialEngine.Build(sim.Db, sim.Clinical.UnlockedIllnesses(), p);
        Check.Equal("heart_attack", after[0].IllnessId, "raised troponin points to heart attack");
        Check.True(after[0].Confidence > 0.8, "and with high confidence");
    }

    [Test]
    public static void SaveLoad_RoundTripsAndContinuesIdentically()
    {
        var a = New(7);
        DemoHospital.Build(a);
        DemoHospital.Staff(a);
        a.RunMinutes(600);
        string json = SaveManager.Serialize(a.State);
        var b = Simulation.FromState(TestRunner.LoadDb(), SaveManager.Deserialize(json));
        Check.Equal(a.State.Rooms.Count, b.State.Rooms.Count, "rooms");
        Check.Equal(a.State.Patients.Count, b.State.Patients.Count, "patients");
        a.RunMinutes(300);
        b.RunMinutes(300);
        Check.Equal(SaveManager.Serialize(a.State), SaveManager.Serialize(b.State), "a loaded game plays out exactly like the original");
    }

    [Test]
    public static void Foundations_AreLaidOnceAndChargedOnce()
    {
        var sim = New();
        var bare = sim.Validation.ValidateNew("ae_triage", new TileRect(20, 20, 4, 4), "standard");
        Check.Equal(16 * sim.Db.Settings.FoundationCostPerTile, bare.FoundationCost, "a room on bare ground pays for its slab");
        var slab = sim.Construction.BuildFoundation(new TileRect(18, 18, 10, 10));
        Check.True(slab.Ok, slab.Message);
        var onSlab = sim.Validation.ValidateNew("ae_triage", new TileRect(20, 20, 4, 4), "standard");
        Check.Equal(0.0, onSlab.FoundationCost, "no second charge on a laid slab");
        Check.Equal(bare.Cost - bare.FoundationCost, onSlab.Cost, "only the room itself is paid for");
        Check.True(!sim.Construction.BuildFoundation(new TileRect(19, 19, 3, 3)).Ok, "cannot lay a slab twice");
        var room = sim.Construction.BuildRoom("ae_triage", new TileRect(20, 20, 4, 4), "standard", false).Room!;
        var id = sim.State.Foundations[0].Id;
        Check.True(!sim.Construction.DemolishFoundation(id).Ok, "slab with a room on it stays");
        sim.Construction.DemolishRoom(room.Id);
        Check.True(sim.Construction.DemolishFoundation(id).Ok, "empty slab can be broken up");
        var bay = sim.Validation.ValidateNew("ae_ambulance_bay", new TileRect(40, 40, 5, 8), "standard");
        Check.Equal(0.0, bay.FoundationCost, "outdoor areas need no slab");
    }

    [Test]
    public static void SaveLoad_OldSavesGainFoundations()
    {
        var sim = New();
        sim.Construction.BuildRoom("ae_triage", new TileRect(20, 20, 4, 4), "standard", false);
        var json = SaveManager.Serialize(sim.State)
            .Replace("\"SaveVersion\":2", "\"SaveVersion\":1");
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        node.Remove("Foundations");
        var loaded = SaveManager.Deserialize(node.ToJsonString());
        Check.Equal(1, loaded.Foundations.Count, "migrated save has a slab under the room");
    }

    [Test]
    public static void SaveLoad_RejectsNewerOrBrokenSaves()
    {
        bool threw = false;
        try { SaveManager.Deserialize("{\"SaveVersion\": 999}"); } catch (SaveException) { threw = true; }
        Check.True(threw, "newer save refused");
        threw = false;
        try { SaveManager.Deserialize("not json"); } catch (SaveException) { threw = true; }
        Check.True(threw, "broken save refused");
    }

    [Test]
    public static void AE_RunsForThreeDays()
    {
        var sim = New(2026);
        foreach (var line in DemoHospital.Build(sim)) Check.True(!line.Contains("FAILED"), line);
        DemoHospital.Staff(sim);
        Check.Equal(0, sim.State.Staff.Count(s => sim.Assignment.IsUnassigned(s)), "everyone has a post");
        sim.RunMinutes(240);
        foreach (var room in sim.State.Rooms)
            Check.Equal(RoomStatus.Operational, room.Status, sim.Db.Rooms[room.DefId].Name + ": " +
                string.Join("; ", sim.Operational.Evaluate(room).Items.Where(i => !i.Ok).Select(i => i.Text)));
        Check.True(sim.Departments.IsOperational("ae"), "A&E operational");

        sim.RunMinutes(3 * 1440);
        var st = sim.State.Stats;
        Console.WriteLine($"        arrivals {st.Arrivals}, treated {st.Treated}, LWBS {st.LeftWithoutBeingSeen}, transferred {st.TransferredOut}, deaths {st.Deaths}, " +
                          $"bounce-backs {st.BounceBacks}, reassessments {st.Reassessments}, diagnoses {st.DiagnosesCorrect}/{st.DiagnosesMade} correct, " +
                          $"avg wait {st.AverageWaitMinutes:F0} min, balance £{sim.Finance.Balance:N0}, reputation {sim.State.Reputation:F1}, on site {sim.State.Patients.Count}");
        foreach (var g in sim.State.Patients.GroupBy(p => p.State))
            Console.WriteLine($"        on site: {g.Key} x{g.Count()} (longest {g.Max(p => (sim.State.TimeSeconds - p.StateSince) / 60)} min)");
        Check.True(st.Arrivals > 60, "patients arrive");
        Check.True(st.Treated > st.Arrivals * 0.7, "most patients complete their care");
        Check.True(st.DiagnosesMade > 0 && st.DiagnosesCorrect >= st.DiagnosesMade * 0.7, "most diagnoses are right");
        Check.True(sim.State.PatientRecords.Any(r => r.Outcome == PatientOutcome.Recovered), "some patients recover");
        Check.True(sim.State.Finance.History.Count == 3, "three days of accounts");
        long stuckLimit = 12 * 3600;
        foreach (var p in sim.State.Patients)
            Check.True(sim.State.TimeSeconds - p.StateSince < stuckLimit, $"{p.Name} stuck in {p.State}");
    }
}
