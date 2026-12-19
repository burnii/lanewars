namespace LaneWars.Sim;

public enum UnitAction
{
    /// <summary>Standing: waiting for its attack to come off cooldown, or nothing to do.</summary>
    Idle,
    Moving,
    /// <summary>In the windup of an attack (between AttackStarted and the hit or the projectile).</summary>
    Attacking,
}

/// <summary>A unit on the battlefield. Read-only for the client; the simulation changes it during <see cref="Match.Step"/>.</summary>
public sealed class Unit : IEntity
{
    public int Id { get; internal set; }
    public int Player { get; internal set; }
    public UnitDef Def { get; internal set; } = null!;

    /// <summary>Position in millimetres after the last tick.</summary>
    public int X { get; internal set; }
    public int Y { get; internal set; }
    /// <summary>Position before the last tick. Draw at lerp(Prev, Current, alpha).</summary>
    public int PrevX { get; internal set; }
    public int PrevY { get; internal set; }
    /// <summary>Direction the unit looks in (toward its target or along its movement). Not normalised; never (0,0).</summary>
    public int FacingX { get; internal set; }
    public int FacingY { get; internal set; }

    public int Hp { get; internal set; }
    public int MaxHp { get; internal set; }
    public bool IsAlive { get; internal set; }
    public UnitAction Action { get; internal set; }
    /// <summary>Tick of the round at which the unit spawned.</summary>
    public int SpawnTick { get; internal set; }
    /// <summary>True while a one-shot ability such as the Knight's charge is ready.</summary>
    public bool AbilityReady { get; internal set; }
    /// <summary>True while the unit runs at a target with its charge ready (faster movement, lance down).</summary>
    public bool IsCharging => ChargeBoost && Action == UnitAction.Moving;
    /// <summary>
    /// Round tick (<see cref="Match.RoundTick"/>) at which the latest attack started, −1 before the first one.
    /// The hit or the projectile follows <c>Def.Attack.WindupTicks</c> later; the next attack starts no sooner
    /// than <c>Def.Attack.IntervalTicks</c> later.
    /// </summary>
    public int AttackStartTick { get; internal set; } = -1;
    /// <summary>Round tick at which the unit last used an active ability (a Monk's heal), −1 if never.</summary>
    public int CastStartTick { get; internal set; } = -1;

    /// <summary>Id of the unit or building being attacked or chased, 0 if none.</summary>
    public int TargetId => TargetUnit is { IsAlive: true } ? TargetUnit.Id : TargetBuilding is { IsAlive: true } ? TargetBuilding.Id : 0;
    public bool TargetIsBuilding => TargetUnit is not { IsAlive: true } && TargetBuilding is { IsAlive: true };

    internal Unit? TargetUnit;
    internal Building? TargetBuilding;
    internal UnitMods Mods = null!;
    internal int[] AbilityState = Array.Empty<int>();
    internal int Windup;
    internal int AttackCooldown;
    /// <summary>Round tick at which the unit last attacked or was damaged.</summary>
    internal int LastCombatTick;
    internal int BlockedTicks;
    internal int PassThroughTicks;
    internal int DetourTicks;
    /// <summary>While above 0 the unit keeps the building it is attacking instead of looking for units.</summary>
    internal int HoldTargetTicks;
    /// <summary>Movement speed modifier from abilities, in percent.</summary>
    internal int SpeedPct = 100;
    internal bool ChargeBoost;
    internal int Radius;
    /// <summary>Index into the spatial grid's cell array for this tick.</summary>
    internal int GridCell;
}

/// <summary>A unit type's stats for one player after upgrades.</summary>
internal sealed class UnitMods
{
    public int MaxHp;
    public int Damage;
    public int DamageTakenPct = 100;
    public int MoveSpeed;
    public int RangeMm;
    public int RangeVsBuildingsMm;
}
