using System;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.World;

namespace BlueprintHospital.Tests;

/// <summary>Auto furnish lays out realistic rooms: curtained bed spaces with the bed head to the wall, seats in rows.</summary>
public static class LayoutTests
{
    private static (Simulation Sim, Room Room) Build(string defId, int w, int h)
    {
        var sim = Simulation.NewGame(TestRunner.LoadDb(), 5);
        foreach (var d in sim.Db.Departments.Keys) sim.Departments.Unlock(d);
        sim.State.Finance.Balance = 5_000_000;
        Check.True(sim.Construction.BuildRoom("corridor", new TileRect(20, 40, 30, 2), "standard", autoFurnish: false).Ok, "corridor built");
        var r = sim.Construction.BuildRoom(defId, new TileRect(30, 40 - h, w, h), "standard", autoFurnish: true);
        Check.True(r.Ok, defId + " built: " + r.Message);
        return (sim, r.Room!);
    }

    [Test]
    public static void Ward_ClassicSixBedBay()
    {
        var (sim, room) = Build("ward_general", 9, 12);
        var items = sim.FurnitureIn(room.Id).ToList();
        var beds = items.Where(f => f.DefId == "ward_bed").ToList();
        Console.WriteLine("        " + string.Join(", ", items.GroupBy(f => f.DefId).Select(g => $"{g.Key} x{g.Count()}")));
        Check.Equal(6, beds.Count, "beds in a 9 x 12 ward");
        Check.Equal(6, items.Count(f => f.DefId == "bedside_locker"), "a locker per bed");
        Check.Equal(6, items.Count(f => f.DefId == "visitor_chair"), "a chair per bed");
        Check.True(items.Any(f => f.DefId == "nurses_station") && items.Any(f => f.DefId == "medicine_trolley") && items.Any(f => f.DefId == "hand_sink"),
            "nurses' station, drug trolley and sink fitted");
        var def = sim.Db.Furniture["ward_bed"];
        foreach (var b in beds)
        {
            // The head of every bed is against a side wall (not the far end), so the beds face each other across the aisle.
            var head = FurnitureGeometry.Transform(def, b.X, b.Y, b.Rotation, 0, 0);
            Check.True((b.Rotation == 3 && head.X == room.X) || (b.Rotation == 1 && head.X == room.Rect.Right - 1), $"bed head to a long wall at {head}");
            var access = FurnitureGeometry.Transform(def, b.X, b.Y, b.Rotation, 1, 0);
            Check.True(sim.Grid.FurnitureAt[sim.Grid.Index(access.X, access.Y)] == 0, "staff can stand beside the bed head");
        }
        sim.Furnishing.AutoFurnish(room, "standard");
        Check.Equal(0, sim.FurnitureIn(room.Id).Count(f => f.DefId == "ward_bed") - 6, "furnishing again adds no beds");
    }

    [Test]
    public static void Ward_SmallRoomStillGetsMinimumBeds()
    {
        var (sim, room) = Build("ward_general", 6, 5);
        int beds = sim.FurnitureIn(room.Id).Count(f => f.DefId == "ward_bed");
        Check.True(beds >= 2, "the smallest ward still has the 2 beds it needs: " + beds);
    }

    [Test]
    public static void Postnatal_CotBesideEveryBed()
    {
        var (sim, room) = Build("mat_postnatal", 10, 8);
        var items = sim.FurnitureIn(room.Id).ToList();
        var beds = items.Where(f => f.DefId == "ward_bed").ToList();
        var cots = items.Where(f => f.DefId == "baby_cot").ToList();
        Check.True(beds.Count >= 4, "postnatal beds: " + beds.Count);
        Check.Equal(beds.Count, cots.Count, "a cot for every bed");
        foreach (var b in beds)
            Check.True(cots.Any(c => Math.Abs(c.X - b.X) + Math.Abs(c.Y - b.Y) <= 2), "cot right beside the bed");
    }

    [Test]
    public static void Icu_VentilatorAndMonitorAtEveryBed()
    {
        var (sim, room) = Build("icu_bay", 8, 7);
        var items = sim.FurnitureIn(room.Id).ToList();
        int beds = items.Count(f => f.DefId == "icu_bed");
        Check.True(beds >= 2, "ICU beds: " + beds);
        Check.Equal(beds, items.Count(f => f.DefId == "ventilator"), "a ventilator per bed");
        Check.Equal(beds, items.Count(f => f.DefId == "patient_monitor"), "a monitor per bed");
    }

    [Test]
    public static void Waiting_SeatsInRows()
    {
        var (sim, room) = Build("ae_waiting", 10, 8);
        var seats = sim.FurnitureIn(room.Id).Where(f => f.DefId == "waiting_chair").ToList();
        Check.True(seats.Count >= 16, "seats: " + seats.Count);
        // Islands of back-to-back seats away from the walls, not just a ring round the edge.
        Check.True(seats.Count(s => s.X > room.X && s.X < room.Rect.Right - 1 && s.Y > room.Y && s.Y < room.Rect.Bottom - 1) >= 8, "seats in the middle of the room");
    }
}
