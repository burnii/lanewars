namespace LaneWars.Sim;

/// <summary>
/// Deterministic integer random number generator (SplitMix64). The match owns one for the rules and
/// every AI controller owns its own, so AI decisions never shift the simulation's random sequence.
/// </summary>
public sealed class SimRng
{
    private ulong _state;

    public SimRng(ulong seed) => _state = seed;

    /// <summary>Current internal state. Part of the match checksum.</summary>
    public ulong State => _state;

    public ulong NextULong()
    {
        ulong z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Uniform integer in [0, maxExclusive). Returns 0 when maxExclusive is 1 or less.</summary>
    public int Next(int maxExclusive)
    {
        if (maxExclusive <= 1) return 0;
        return (int)(NextULong() % (ulong)maxExclusive);
    }

    /// <summary>Uniform integer in [minInclusive, maxInclusive].</summary>
    public int Range(int minInclusive, int maxInclusive)
    {
        if (maxInclusive <= minInclusive) return minInclusive;
        return minInclusive + Next(maxInclusive - minInclusive + 1);
    }

    /// <summary>True with the given probability in percent (0–100).</summary>
    public bool Chance(int percent) => Next(100) < percent;

    /// <summary>Derives an independent seed, e.g. for an AI controller.</summary>
    public static ulong Derive(ulong seed, ulong salt)
    {
        var r = new SimRng(seed ^ (salt * 0xD6E8FEB86659FD93UL + 0x2545F4914F6CDD1DUL));
        r.NextULong();
        return r.NextULong();
    }
}
