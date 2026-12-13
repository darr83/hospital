using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BlueprintHospital.Sim.Data;

namespace BlueprintHospital.Tests;

[AttributeUsage(AttributeTargets.Method)]
public sealed class TestAttribute : Attribute { }

public sealed class DiskDataSource : IDataSource
{
    private readonly string _root;
    public DiskDataSource(string root) => _root = root;
    public IEnumerable<(string Name, string Text)> ReadJsonFiles(string folder)
    {
        string dir = Path.Combine(_root, folder);
        if (!Directory.Exists(dir)) yield break;
        foreach (var file in Directory.GetFiles(dir, "*.json").OrderBy(f => f))
            yield return (Path.GetFileName(file), File.ReadAllText(file));
    }
}

public static class Check
{
    public static void True(bool condition, string what)
    {
        if (!condition) throw new Exception("Expected: " + what);
    }
    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{what}: expected {expected}, got {actual}");
    }
}

/// <summary>A tiny dependency-free test runner: every public static method marked [Test] is a test.</summary>
public static class TestRunner
{
    public static string DataRoot = "";

    public static GameDatabase LoadDb() => GameDatabase.Load(new DiskDataSource(DataRoot));

    public static int RunAll(string[] args)
    {
        string dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "Data", "Medical")))
        {
            dir = Path.GetDirectoryName(dir) ?? throw new Exception("Could not find the Data folder");
        }
        DataRoot = Path.Combine(dir, "Data");
        string filter = args.Length > 0 ? args[0] : "";

        int passed = 0, failed = 0;
        var tests = typeof(TestRunner).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.GetCustomAttribute<TestAttribute>() != null && (m.DeclaringType!.Name + "." + m.Name).Contains(filter))
            .OrderBy(m => m.DeclaringType!.Name).ThenBy(m => m.Name);
        foreach (var test in tests)
        {
            try
            {
                test.Invoke(null, null);
                passed++;
                Console.WriteLine($"  ok    {test.DeclaringType!.Name}.{test.Name}");
            }
            catch (TargetInvocationException e)
            {
                failed++;
                Console.WriteLine($"  FAIL  {test.DeclaringType!.Name}.{test.Name}\n        {e.InnerException?.Message}\n{e.InnerException?.StackTrace}");
            }
        }
        Console.WriteLine($"\n{passed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }
}
