using System;
using System.Collections.Generic;

namespace BlueprintHospital.Sim.Core;

/// <summary>Deterministic xorshift64* generator whose state lives in the save file, so a loaded game continues the same sequence.</summary>
public sealed class SimRandom
{
    private readonly HospitalState _state;

    public SimRandom(HospitalState state)
    {
        _state = state;
        if (_state.RngState == 0) _state.RngState = 0x9E3779B97F4A7C15UL;
    }

    public ulong NextULong()
    {
        ulong x = _state.RngState;
        x ^= x >> 12;
        x ^= x << 25;
        x ^= x >> 27;
        _state.RngState = x;
        return x * 0x2545F4914F6CDD1DUL;
    }

    /// <summary>Uniform double in [0, 1).</summary>
    public double NextDouble() => (NextULong() >> 11) * (1.0 / (1UL << 53));

    /// <summary>Uniform integer in [min, maxExclusive).</summary>
    public int Range(int min, int maxExclusive)
    {
        if (maxExclusive <= min) return min;
        return min + (int)(NextULong() % (ulong)(maxExclusive - min));
    }

    public double Range(double min, double max) => min + (max - min) * NextDouble();

    public bool Chance(double probability) => NextDouble() < probability;

    public T Pick<T>(IReadOnlyList<T> items) => items[Range(0, items.Count)];

    public T PickWeighted<T>(IReadOnlyList<T> items, Func<T, double> weight)
    {
        double total = 0;
        for (int i = 0; i < items.Count; i++) total += Math.Max(0, weight(items[i]));
        if (total <= 0) return items[Range(0, items.Count)];
        double roll = NextDouble() * total;
        for (int i = 0; i < items.Count; i++)
        {
            roll -= Math.Max(0, weight(items[i]));
            if (roll < 0) return items[i];
        }
        return items[items.Count - 1];
    }
}
