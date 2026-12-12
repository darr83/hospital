using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using BlueprintHospital.Sim.Core;

namespace BlueprintHospital.Sim.Save;

public sealed class SaveException : Exception
{
    public SaveException(string message) : base(message) { }
}

/// <summary>
/// Versioned JSON saves. The whole HospitalState is written; grids and indexes are rebuilt on load. When the
/// format changes, bump CurrentVersion and add a step to Migrate so old saves keep loading.
/// </summary>
public static class SaveManager
{
    public const int CurrentVersion = 4;
    /// <summary>Shown in the load menu so a player can tell which build made a save.</summary>
    public const string GameVersion = "0.12";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Serialize(HospitalState state)
    {
        state.SaveVersion = CurrentVersion;
        return JsonSerializer.Serialize(state, Options);
    }

    public static HospitalState Deserialize(string json)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(json); }
        catch (JsonException e) { throw new SaveException("The save file is damaged: " + e.Message); }
        if (root is not JsonObject obj) throw new SaveException("The save file is not a Blueprint Hospital save");

        int version = obj["SaveVersion"]?.GetValue<int>() ?? 0;
        if (version > CurrentVersion)
            throw new SaveException($"This save is from a newer version of the game (format {version}, this build reads up to {CurrentVersion})");
        Migrate(obj, version);

        try
        {
            return obj.Deserialize<HospitalState>(Options) ?? throw new SaveException("The save file is empty");
        }
        catch (JsonException e) { throw new SaveException("The save file could not be read: " + e.Message); }
    }

    /// <summary>Upgrades older save formats one version at a time.</summary>
    private static void Migrate(JsonObject save, int fromVersion)
    {
        if (fromVersion < 1) throw new SaveException("This save has no format version and cannot be loaded");
        if (fromVersion < 2)
        {
            // Version 2 added foundations. Every indoor room and corridor in an older save gets the slab it stands on.
            var slabs = new JsonArray();
            int nextId = save["NextId"]?.GetValue<int>() ?? 1;
            if (save["Rooms"] is JsonArray rooms)
                foreach (var room in rooms)
                {
                    string defId = room?["DefId"]?.GetValue<string>() ?? "";
                    if (defId == "ae_ambulance_bay") continue;
                    slabs.Add(new JsonObject
                    {
                        ["Id"] = nextId++, ["X"] = room!["X"]!.GetValue<int>(), ["Y"] = room["Y"]!.GetValue<int>(),
                        ["W"] = room["W"]!.GetValue<int>(), ["H"] = room["H"]!.GetValue<int>()
                    });
                }
            save["Foundations"] = slabs;
            save["NextId"] = nextId;
        }
        if (fromVersion < 3)
        {
            // Version 3 added shifts. Everyone in an older save worked "All day": they become the day team, on duty.
            if (save["Staff"] is JsonArray staff)
                foreach (var s in staff)
                    if (s is JsonObject o)
                    {
                        o["Shift"] = "day";
                        o["Duty"] = "OnDuty";
                        o["ShiftStartedAt"] = save["TimeSeconds"]?.GetValue<long>() ?? 0;
                    }
        }
        if (fromVersion < 4)
        {
            // Version 4 (phase 11 and 12) added the NHS contract, HR and staff start dates. An older game starts
            // its first contract month today, and everyone on the books counts as starting today.
            long time = save["TimeSeconds"]?.GetValue<long>() ?? 0;
            int day = (int)(time / 86400) + 1;
            if (save["Contract"] is not JsonObject)
                save["Contract"] = new JsonObject { ["Month"] = 1, ["MonthFirstDay"] = day };
            if (save["Staff"] is JsonArray staff)
                foreach (var st in staff)
                    if (st is JsonObject o && o["HiredDay"] == null) o["HiredDay"] = day;
        }
        save["SaveVersion"] = CurrentVersion;
    }

    /// <summary>The save as written to disk: gzip-compressed JSON (about a tenth of the size).</summary>
    public static byte[] ToBytes(HospitalState state)
    {
        byte[] json = Encoding.UTF8.GetBytes(Serialize(state));
        using var output = new MemoryStream();
        using (var gz = new GZipStream(output, CompressionLevel.Fastest)) gz.Write(json, 0, json.Length);
        return output.ToArray();
    }

    /// <summary>Reads a save file's bytes: compressed (format 4 on) or plain JSON (older saves).</summary>
    public static HospitalState FromBytes(byte[] data) => Deserialize(Text(data));

    /// <summary>The JSON text inside a save file, whether it is compressed or not.</summary>
    public static string Text(byte[] data)
    {
        if (data.Length >= 2 && data[0] == 0x1f && data[1] == 0x8b)
        {
            try
            {
                using var gz = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
                using var reader = new StreamReader(gz, Encoding.UTF8);
                return reader.ReadToEnd();
            }
            catch (InvalidDataException) { throw new SaveException("The save file is damaged (it could not be decompressed)"); }
        }
        return Encoding.UTF8.GetString(data);
    }

    /// <summary>
    /// Checks a loaded save against this build's game data: every room, item, job, illness and department it
    /// mentions must still exist. Returns what is missing (empty when the save is fine).
    /// </summary>
    public static List<string> Check(HospitalState state, Data.GameDatabase db)
    {
        var missing = new List<string>();
        void Need<T>(string what, IEnumerable<string> ids, Dictionary<string, T> table)
        {
            var gone = ids.Where(id => !string.IsNullOrEmpty(id) && !table.ContainsKey(id)).Distinct().ToList();
            if (gone.Count > 0) missing.Add($"{what}: {string.Join(", ", gone.Take(5))}{(gone.Count > 5 ? $" and {gone.Count - 5} more" : "")}");
        }
        Need("rooms", state.Rooms.Select(r => r.DefId), db.Rooms);
        Need("furniture", state.Furniture.Select(f => f.DefId), db.Furniture);
        Need("staff roles", state.Staff.Select(s => s.RoleId).Concat(state.Candidates.Select(c => c.RoleId)), db.Roles);
        Need("specialities", state.Staff.Select(s => s.SpecialityId), db.Specialities);
        Need("illnesses", state.Patients.Select(p => p.IllnessId), db.Illnesses);
        Need("departments", state.UnlockedDepartments, db.Departments);
        return missing;
    }

    /// <summary>Loads and checks a save in one go, with a clear message if it cannot be played with this build.</summary>
    public static HospitalState Load(byte[] data, Data.GameDatabase db)
    {
        var state = FromBytes(data);
        var missing = Check(state, db);
        if (missing.Count > 0)
            throw new SaveException("This save uses things this version of the game does not have (" + string.Join("; ", missing) + ")");
        return state;
    }

    /// <summary>Small header read without loading the whole save, for the load menu.</summary>
    public static (string HospitalName, long TimeSeconds, double Balance)? ReadHeader(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return (root.GetProperty("HospitalName").GetString() ?? "Hospital",
                root.GetProperty("TimeSeconds").GetInt64(),
                root.GetProperty("Finance").GetProperty("Balance").GetDouble());
        }
        catch (Exception) { return null; }
    }
}

/// <summary>What the load menu shows about a save, kept in a small file beside it so the list opens quickly.</summary>
public sealed class SaveSummary
{
    public string HospitalName { get; set; } = "";
    public long TimeSeconds { get; set; }
    public double Balance { get; set; }
    public double Reputation { get; set; }
    public string Rating { get; set; } = "";
    public int Staff { get; set; }
    public int Patients { get; set; }
    public int Departments { get; set; }
    public int Treated { get; set; }
    public int SaveVersion { get; set; }
    public string GameVersion { get; set; } = "";
    /// <summary>Real-world time of saving, as UTC ISO text.</summary>
    public string SavedAtUtc { get; set; } = "";

    public static SaveSummary From(Simulation sim, DateTime savedAtUtc) => new()
    {
        HospitalName = sim.State.HospitalName,
        TimeSeconds = sim.State.TimeSeconds,
        Balance = sim.Finance.Balance,
        Reputation = Math.Round(sim.State.Reputation, 1),
        Rating = sim.State.Contract.Rating,
        Staff = sim.State.Staff.Count(s => !s.Agency),
        Patients = sim.State.Patients.Count,
        Departments = sim.Db.Departments.Keys.Count(sim.Departments.IsOperational),
        Treated = sim.State.Stats.Treated,
        SaveVersion = SaveManager.CurrentVersion,
        GameVersion = SaveManager.GameVersion,
        SavedAtUtc = savedAtUtc.ToString("o")
    };

    public string ToJson() => JsonSerializer.Serialize(this);

    public static SaveSummary? FromJson(string json)
    {
        try { return JsonSerializer.Deserialize<SaveSummary>(json); }
        catch (JsonException) { return null; }
    }

    /// <summary>For saves without a summary file: read the basics from the save itself.</summary>
    public static SaveSummary? FromSave(string json)
    {
        var h = SaveManager.ReadHeader(json);
        return h is { } x ? new SaveSummary { HospitalName = x.HospitalName, TimeSeconds = x.TimeSeconds, Balance = x.Balance } : null;
    }
}
