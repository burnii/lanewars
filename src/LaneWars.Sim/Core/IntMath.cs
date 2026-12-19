using System.Numerics;

namespace LaneWars.Sim;

/// <summary>Integer helpers. The simulation never uses floating point.</summary>
internal static class IntMath
{
    /// <summary>Floor of the square root of a non-negative value (Newton's method on integers).</summary>
    public static int Sqrt(long value)
    {
        if (value <= 0) return 0;
        if (value < 4) return 1;
        int bits = 64 - BitOperations.LeadingZeroCount((ulong)value);
        long x = 1L << ((bits + 1) >> 1); // first guess, never below the root
        while (true)
        {
            long y = (x + value / x) >> 1;
            if (y >= x) return (int)x;
            x = y;
        }
    }

    public static int Length(int dx, int dy) => Sqrt((long)dx * dx + (long)dy * dy);

    public static long DistSq(int ax, int ay, int bx, int by)
    {
        long dx = ax - bx;
        long dy = ay - by;
        return dx * dx + dy * dy;
    }

    public static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;

    public static int Abs(int v) => v < 0 ? -v : v;

    /// <summary>value × pct / 100 with a 64-bit intermediate.</summary>
    public static int Pct(int value, int pct) => (int)((long)value * pct / 100);

    /// <summary>Distance from a point to an axis-aligned rectangle given by centre and half extents (0 inside).</summary>
    public static int DistToRect(int px, int py, int cx, int cy, int halfW, int halfH)
    {
        int dx = Abs(px - cx) - halfW;
        int dy = Abs(py - cy) - halfH;
        if (dx < 0) dx = 0;
        if (dy < 0) dy = 0;
        if (dx == 0) return dy;
        if (dy == 0) return dx;
        return Length(dx, dy);
    }
}
