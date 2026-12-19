namespace LaneWars.Sim;

/// <summary>The fixed simulation rate. Data files use milliseconds and millimetres per second; the loader converts them to ticks.</summary>
public static class SimTime
{
    public const int TicksPerSecond = 20;
    public const int MsPerTick = 1000 / TicksPerSecond;

    public static int TicksToMs(int ticks) => ticks * MsPerTick;
}
