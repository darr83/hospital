using System.Collections.Generic;
using BlueprintHospital.Sim.Data;
using Godot;

namespace BlueprintHospital.Game;

/// <summary>Reads the JSON data files from res://Data so they work both in the editor and in an exported game.</summary>
public sealed class GodotDataSource : IDataSource
{
    public IEnumerable<(string Name, string Text)> ReadJsonFiles(string folder)
    {
        string path = $"res://Data/{folder}";
        using var dir = DirAccess.Open(path);
        if (dir == null) yield break;
        var names = new List<string>(dir.GetFiles());
        names.Sort(System.StringComparer.Ordinal);
        foreach (string name in names)
        {
            if (!name.EndsWith(".json")) continue;
            using var file = FileAccess.Open($"{path}/{name}", FileAccess.ModeFlags.Read);
            if (file == null) continue;
            yield return (name, file.GetAsText());
        }
    }
}
