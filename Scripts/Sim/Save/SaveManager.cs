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
    public const int CurrentVersion = 1;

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
        // Example for the future:
        // if (fromVersion < 2) { save["NewField"] = defaultValue; }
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
