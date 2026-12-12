namespace BlueprintHospital.Sim.Core;

/// <summary>
/// The single source of simulation time. Everything (journeys, treatments, salaries, construction) reads this
/// clock, never real time. One simulation step is a fixed slice of game time.
/// </summary>
public sealed class SimulationClock
{
    public const int StepSeconds = 6;
    public const int StepsPerMinute = 60 / StepSeconds;
    public const int SecondsPerDay = 86400;

    private readonly HospitalState _state;

    public SimulationClock(HospitalState state) => _state = state;

    public long Seconds => _state.TimeSeconds;
    public long TotalMinutes => _state.TimeSeconds / 60;
    public int Day => (int)(_state.TimeSeconds / SecondsPerDay) + 1;
    public int Hour => (int)(_state.TimeSeconds % SecondsPerDay / 3600);
    public int Minute => (int)(_state.TimeSeconds % 3600 / 60);
    public bool IsMinuteBoundary => _state.TimeSeconds % 60 == 0;
    public bool IsHourBoundary => _state.TimeSeconds % 3600 == 0;
    public bool IsDayBoundary => _state.TimeSeconds % SecondsPerDay == 0;

    private static readonly string[] DayNames = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
    public string DayName => DayNames[(Day - 1) % 7];

    public void AdvanceStep() => _state.TimeSeconds += StepSeconds;

    public string Format() => $"Day {Day} ({DayName})  {Hour:00}:{Minute:00}";

    public static string TimeOfDay(long seconds)
    {
        int hour = (int)(seconds % SecondsPerDay / 3600);
        int minute = (int)(seconds % 3600 / 60);
        return $"{hour:00}:{minute:00}";
    }

    public static string FormatTime(long seconds)
    {
        int day = (int)(seconds / SecondsPerDay) + 1;
        int hour = (int)(seconds % SecondsPerDay / 3600);
        int minute = (int)(seconds % 3600 / 60);
        return $"D{day} {hour:00}:{minute:00}";
    }
}
