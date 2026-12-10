using System;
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
    public const int CurrentVersion = 3;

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
        save["SaveVersion"] = CurrentVersion;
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
