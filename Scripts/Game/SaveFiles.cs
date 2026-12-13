using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Sim.Core;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.Save;
using Godot;

namespace BlueprintHospital.Game;

public sealed record SaveSlot(string Name, string Path, ulong ModifiedTime, SaveSummary? Summary, string ThumbPath, bool HasBackup, bool Legacy)
{
    public bool IsAutosave => Name.StartsWith(SaveFiles.AutosavePrefix);
    public bool IsQuicksave => Name == SaveFiles.QuicksaveName;

    public string Details
    {
        get
        {
            if (Summary == null) return "Unreadable save";
            var s = Summary;
            string when = DateTime.TryParse(s.SavedAtUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var t)
                ? t.ToLocalTime().ToString("d MMM yyyy, HH:mm") : "";
            string line1 = $"{s.HospitalName}, {SimulationClock.FormatTime(s.TimeSeconds)}";
            string line2 = $"£{s.Balance:N0}" + (s.Staff > 0 ? $", {s.Staff} staff, {s.Departments} departments open" : "") +
                           (s.Reputation > 0 ? $", reputation {s.Reputation:F0}" : "") + (s.Rating != "" ? $", rated {s.Rating}" : "");
            return $"{line1}\n{line2}" + (when != "" ? $"\nSaved {when}" : "") + (Legacy ? "  (older save format)" : "");
        }
    }
}

/// <summary>
/// Save files live in the user data folder (user://saves). Each save is a compressed, versioned file
/// (name.sav) with a small summary (name.meta.json) and a thumbnail (name.png) beside it. Saving writes a
/// temporary file, checks it loads, then swaps it in, keeping the previous save as name.sav.bak.
/// Plain .json saves from earlier builds still load.
/// </summary>
public static class SaveFiles
{
    public const string Folder = "user://saves";
    public const string AutosavePrefix = "Autosave";
    public const string QuicksaveName = "Quicksave";
    public const int AutosaveSlots = 3;

    public static string Sanitise(string name)
    {
        var chars = name.Trim().Select(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' ? c : '_').ToArray();
        string clean = new string(chars).Trim();
        if (clean.Length > 40) clean = clean[..40].Trim();
        return clean.Length == 0 ? "Save" : clean;
    }

    private static string Base(string name) => $"{Folder}/{Sanitise(name)}";
    public static string PathFor(string name) => Base(name) + ".sav";
    private static string Abs(string path) => ProjectSettings.GlobalizePath(path);

    public static bool Exists(string name) => FileAccess.FileExists(PathFor(name)) || FileAccess.FileExists(Base(name) + ".json");

    public static (bool Ok, string Message) Write(string name, Simulation sim, Image? thumbnail = null)
    {
        DirAccess.MakeDirRecursiveAbsolute(Folder);
        string clean = Sanitise(name), path = PathFor(clean), tmp = path + ".tmp";
        byte[] data;
        try
        {
            data = SaveManager.ToBytes(sim.State);
            // Never replace a good save with one that does not load.
            SaveManager.FromBytes(data);
        }
        catch (Exception e) { return (false, "The game could not be saved: " + e.Message); }

        using (var file = FileAccess.Open(tmp, FileAccess.ModeFlags.Write))
        {
            if (file == null) return (false, $"Could not write the save file ({FileAccess.GetOpenError()})");
            file.StoreBuffer(data);
        }
        if (FileAccess.FileExists(path))
        {
            if (FileAccess.FileExists(path + ".bak")) DirAccess.RemoveAbsolute(Abs(path + ".bak"));
            DirAccess.RenameAbsolute(Abs(path), Abs(path + ".bak"));
        }
        var err = DirAccess.RenameAbsolute(Abs(tmp), Abs(path));
        if (err != Error.Ok) return (false, $"Could not finish writing the save ({err})");

        using (var meta = FileAccess.Open(Base(clean) + ".meta.json", FileAccess.ModeFlags.Write))
            meta?.StoreString(SaveSummary.From(sim, DateTime.UtcNow).ToJson());
        if (thumbnail != null) thumbnail.SavePng(Base(clean) + ".png");
        // A save from an older build with this name is replaced by the new format.
        if (FileAccess.FileExists(Base(clean) + ".json")) DirAccess.RemoveAbsolute(Abs(Base(clean) + ".json"));
        return (true, $"Game saved as \"{clean}\"");
    }

    /// <summary>Rotates the autosaves (Autosave 1 is the newest) and writes a new one.</summary>
    public static (bool Ok, string Message) Autosave(Simulation sim, Image? thumbnail = null)
    {
        for (int i = AutosaveSlots; i >= 1; i--)
        {
            string from = Base($"{AutosavePrefix} {i}");
            if (i == AutosaveSlots) { Delete($"{AutosavePrefix} {i}"); continue; }
            string to = Base($"{AutosavePrefix} {i + 1}");
            foreach (var ext in new[] { ".sav", ".meta.json", ".png" })
                if (FileAccess.FileExists(from + ext)) DirAccess.RenameAbsolute(Abs(from + ext), Abs(to + ext));
        }
        // The single autosave of older builds goes with the rotation.
        if (FileAccess.FileExists(Base(AutosavePrefix) + ".json")) DirAccess.RemoveAbsolute(Abs(Base(AutosavePrefix) + ".json"));
        return Write($"{AutosavePrefix} 1", sim, thumbnail);
    }

    public static (HospitalState? State, string Message) Read(string path, GameDatabase db)
    {
        if (!FileAccess.FileExists(path)) return (null, "The save file could not be found");
        try
        {
            return (SaveManager.Load(FileAccess.GetFileAsBytes(path), db), "Loaded");
        }
        catch (SaveException e)
        {
            bool backup = !path.EndsWith(".bak") && FileAccess.FileExists(path + ".bak");
            return (null, e.Message + (backup ? ". A backup of the previous save is available." : ""));
        }
    }

    public static void Delete(string name)
    {
        string b = Base(name);
        foreach (var ext in new[] { ".sav", ".sav.bak", ".meta.json", ".png", ".json", ".sav.tmp" })
            if (FileAccess.FileExists(b + ext)) DirAccess.RemoveAbsolute(Abs(b + ext));
    }

    /// <summary>Newest first.</summary>
    public static List<SaveSlot> List()
    {
        var list = new List<SaveSlot>();
        using var dir = DirAccess.Open(Folder);
        if (dir == null) return list;
        foreach (string file in dir.GetFiles())
        {
            bool legacy = file.EndsWith(".json") && !file.EndsWith(".meta.json");
            if (!file.EndsWith(".sav") && !legacy) continue;
            string name = legacy ? file[..^5] : file[..^4];
            if (legacy && FileAccess.FileExists($"{Folder}/{name}.sav")) continue;
            string path = $"{Folder}/{file}", b = $"{Folder}/{name}";
            SaveSummary? summary = null;
            if (FileAccess.FileExists(b + ".meta.json"))
                summary = SaveSummary.FromJson(FileAccess.GetFileAsString(b + ".meta.json"));
            if (summary == null)
            {
                try { summary = SaveSummary.FromSave(SaveManager.Text(FileAccess.GetFileAsBytes(path))); }
                catch (SaveException) { }
            }
            list.Add(new SaveSlot(name, path, FileAccess.GetModifiedTime(path), summary,
                FileAccess.FileExists(b + ".png") ? b + ".png" : "", FileAccess.FileExists(path + ".bak"), legacy));
        }
        list.Sort((a, b) => b.ModifiedTime.CompareTo(a.ModifiedTime));
        return list;
    }
}
