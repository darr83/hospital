using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Save;
using Godot;

namespace BlueprintHospital.Game;

public readonly record struct SaveSlot(string Name, string Path, ulong ModifiedTime, string Summary);

/// <summary>Save files live in the user data folder (user://saves) as versioned JSON.</summary>
public static class SaveFiles
{
    public const string Folder = "user://saves";
    public const string AutosaveName = "Autosave";

    public static string PathFor(string name) => $"{Folder}/{Sanitise(name)}.json";

    public static string Sanitise(string name)
    {
        var chars = name.Trim().Select(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' ? c : '_').ToArray();
        string clean = new string(chars).Trim();
        return clean.Length == 0 ? "Save" : clean;
    }

    public static (bool Ok, string Message) Write(string name, HospitalState state)
    {
        DirAccess.MakeDirRecursiveAbsolute(Folder);
        string path = PathFor(name);
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (file == null) return (false, $"Could not write the save file ({FileAccess.GetOpenError()})");
        file.StoreString(SaveManager.Serialize(state));
        return (true, $"Game saved as \"{Sanitise(name)}\"");
    }

    public static (HospitalState? State, string Message) Read(string path)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file == null) return (null, "The save file could not be opened");
        try
        {
            return (SaveManager.Deserialize(file.GetAsText()), "Loaded");
        }
        catch (SaveException e)
        {
            return (null, e.Message);
        }
    }

    /// <summary>Newest first.</summary>
    public static List<SaveSlot> List()
    {
        var list = new List<SaveSlot>();
        using var dir = DirAccess.Open(Folder);
        if (dir == null) return list;
        foreach (string name in dir.GetFiles())
        {
            if (!name.EndsWith(".json")) continue;
            string path = $"{Folder}/{name}";
            string summary = "Unreadable save";
            using (var file = FileAccess.Open(path, FileAccess.ModeFlags.Read))
            {
                var header = file == null ? null : SaveManager.ReadHeader(file.GetAsText());
                if (header is { } h)
                    summary = $"{h.HospitalName}, {SimulationClock.FormatTime(h.TimeSeconds)}, £{h.Balance:N0}";
            }
            list.Add(new SaveSlot(name[..^5], path, FileAccess.GetModifiedTime(path), summary));
        }
        list.Sort((a, b) => b.ModifiedTime.CompareTo(a.ModifiedTime));
        return list;
    }
}
