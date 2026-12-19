using System.Collections.Generic;
using LaneWars.Sim;

namespace LaneWars.Game;

/// <summary>
/// Questions about supply chains (Farm, Mill, Bakery) and spawn-speed auras that the tooltips,
/// the placement preview, the info panel and the markers above buildings all ask. Everything is
/// read from the definitions (link.requires, link.rangeMm, aura.*) and the state; no building
/// id appears here, so another race's chain works the same way.
/// </summary>
public static class Supply
{
    public static long DistSq(int ax, int ay, int bx, int by)
    {
        long dx = ax - bx, dy = ay - by;
        return dx * dx + dy * dy;
    }

    public static bool Within(int ax, int ay, int bx, int by, int rangeMm) => DistSq(ax, ay, bx, by) <= (long)rangeMm * rangeMm;

    public static bool Affects(AuraDef aura, BuildingDef def)
        => aura.Affects == AuraTargets.All || def.Category == BuildingCategory.Military;

    /// <summary>The building type that draws from this one (the Mill for a Farm), if any.</summary>
    public static BuildingDef? Next(GameData data, BuildingDef def)
    {
        foreach (var other in data.Buildings)
            if (other.Link?.Requires == def) return other;
        return null;
    }

    /// <summary>
    /// The building a link at this point would draw from: the nearest one of the required type,
    /// a working one in range first. <paramref name="inRange"/> says whether it is close enough.
    /// </summary>
    public static Building? Supplier(Match match, int player, LinkDef link, int x, int y, out bool inRange, int ignoreId = 0)
    {
        Building? best = null;
        var bestScore = long.MaxValue;
        inRange = false;
        foreach (var b in match.Buildings)
        {
            if (b.Player != player || !b.IsAlive || b.Def != link.Requires || b.Id == ignoreId) continue;
            var d = DistSq(b.X, b.Y, x, y);
            var near = d <= (long)link.RangeMm * link.RangeMm;
            // In range beats out of range, working beats not working, then the nearest.
            var score = d + (near ? 0 : 1L << 50) + (near && !b.IsWorking ? 1L << 48 : 0);
            if (score >= bestScore) continue;
            bestScore = score;
            best = b;
            inRange = near;
        }
        return best;
    }

    /// <summary>How many buildings draw their supply from this one.</summary>
    public static int Consumers(Match match, Building b)
    {
        var n = 0;
        foreach (var other in match.Buildings)
            if (other.IsAlive && other.SupplierId == b.Id) n++;
        return n;
    }

    /// <summary>The owner's buildings an aura at this point would reach (or reaches).</summary>
    public static int Covered(Match match, int player, AuraDef aura, int x, int y, List<Building>? into = null)
    {
        var n = 0;
        foreach (var b in match.Buildings)
        {
            if (b.Player != player || !b.IsAlive || !Affects(aura, b.Def) || !Within(b.X, b.Y, x, y, aura.RadiusMm)) continue;
            n++;
            into?.Add(b);
        }
        return n;
    }

    /// <summary>
    /// The aura building whose range covers this point for a building of the given type: a
    /// working one first, else one that stands there without supply (out: <paramref name="working"/>).
    /// </summary>
    public static Building? Booster(Match match, int player, BuildingDef def, int x, int y, out bool working)
    {
        Building? best = null;
        working = false;
        foreach (var b in match.Buildings)
        {
            if (b.Player != player || !b.IsAlive || b.Def.Aura == null || !Affects(b.Def.Aura, def)) continue;
            if (!Within(b.X, b.Y, x, y, b.Def.Aura.RadiusMm)) continue;
            var better = best == null || (b.IsWorking && !working)
                || (b.IsWorking == working && b.Def.Aura.SpawnSpeedPct > best.Def.Aura!.SpawnSpeedPct);
            if (!better) continue;
            best = b;
            working = b.IsWorking;
        }
        return best;
    }

    /// <summary>Any aura building of the player that could speed up this type, wherever it stands.</summary>
    public static Building? AnyBooster(Match match, int player, BuildingDef def)
    {
        foreach (var b in match.Buildings)
            if (b.Player == player && b.IsAlive && b.Def.Aura != null && Affects(b.Def.Aura, def)) return b;
        return null;
    }
}
