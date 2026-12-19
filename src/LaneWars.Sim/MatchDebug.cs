namespace LaneWars.Sim;

/// <summary>
/// Development helpers: stress tests, debug keys, test setups. They change the match outside the command
/// queue, so two machines only stay in sync if both make exactly the same calls on the same tick.
/// </summary>
public sealed class MatchDebug
{
    private readonly Match _match;

    internal MatchDebug(Match match) => _match = match;

    /// <summary>Spawns a unit at a world position (millimetres). The position is clamped to the battlefield.</summary>
    public Unit SpawnUnit(int player, string unitId, int x, int y)
    {
        CheckPlayer(player);
        return _match.SpawnUnit(player, _match.Data.GetUnit(unitId), x, y, 0);
    }

    public void AddGold(int player, int amount)
    {
        CheckPlayer(player);
        var state = _match.Players[player];
        state.Gold = Math.Max(0, state.Gold + amount);
    }

    /// <summary>Adds special resource (Stone, …), ignoring the storage cap.</summary>
    public void AddSpecial(int player, int amount)
    {
        CheckPlayer(player);
        var state = _match.Players[player];
        state.Special = Math.Max(0, state.Special + amount);
    }

    /// <summary>Finishes every construction site on the next tick.</summary>
    public void FinishConstruction()
    {
        foreach (var b in _match.Buildings)
        {
            if (b.IsComplete || b.BuildProgressTicks >= b.BuildTicks - 1) continue;
            // Health grows with the work, so add what the skipped ticks would have added.
            int start = Math.Max(1, IntMath.Pct(b.MaxHp, _match.Data.Map.ConstructionStartHpPct));
            long grow = b.MaxHp - start;
            int skipped = (int)(grow * (b.BuildTicks - 1) / b.BuildTicks - grow * b.BuildProgressTicks / b.BuildTicks);
            b.Hp = Math.Min(b.MaxHp, b.Hp + skipped);
            b.BuildProgressTicks = b.BuildTicks - 1;
        }
    }

    /// <summary>Finishes every running upgrade on the next tick.</summary>
    public void FinishUpgrades()
    {
        foreach (var b in _match.Buildings)
            if (b.ActiveUpgrade != null) b.UpgradeProgressTicks = Math.Max(b.UpgradeProgressTicks, b.ActiveUpgrade.Ticks - 1);
    }

    /// <summary>Damages a unit or building directly, ignoring the combat matrix. Returns false if the id is unknown.</summary>
    public bool Damage(int entityId, int amount)
    {
        if (amount <= 0) return false;
        if (_match.Units.TryGet(entityId, out var unit) && unit.IsAlive)
        {
            _match.DebugDamageUnit(unit, amount);
            return true;
        }
        if (_match.Buildings.TryGet(entityId, out var building) && building.IsAlive)
        {
            _match.DebugDamageBuilding(building, amount);
            return true;
        }
        return false;
    }

    /// <summary>Sets a unit or building back to full health. Returns false if the id is unknown.</summary>
    public bool RestoreHealth(int entityId)
    {
        if (_match.Units.TryGet(entityId, out var unit) && unit.IsAlive)
        {
            unit.Hp = unit.MaxHp;
            return true;
        }
        if (_match.Buildings.TryGet(entityId, out var building) && building.IsAlive)
        {
            building.Hp = building.MaxHp;
            return true;
        }
        return false;
    }

    /// <summary>Stops a building's spawn timer for a number of ticks.</summary>
    public bool PauseSpawning(int buildingId, int ticks)
    {
        if (!_match.Buildings.TryGet(buildingId, out var building)) return false;
        _match.PauseSpawning(building, ticks);
        return true;
    }

    private static void CheckPlayer(int player)
    {
        if (player < 0 || player > 1) throw new ArgumentOutOfRangeException(nameof(player), "Player must be 0 or 1.");
    }
}
