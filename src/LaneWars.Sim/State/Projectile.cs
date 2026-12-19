namespace LaneWars.Sim;

/// <summary>A projectile in flight. Read-only for the client.</summary>
public sealed class Projectile : IEntity
{
    public int Id { get; internal set; }
    public int Player { get; internal set; }
    public ProjectileDef Def { get; internal set; } = null!;
    public int X { get; internal set; }
    public int Y { get; internal set; }
    public int PrevX { get; internal set; }
    public int PrevY { get; internal set; }
    /// <summary>Where it started. Together with the target point this gives the flight fraction for the arc.</summary>
    public int StartX { get; internal set; }
    public int StartY { get; internal set; }
    /// <summary>Where it is heading. Follows the target for homing projectiles.</summary>
    public int TargetX { get; internal set; }
    public int TargetY { get; internal set; }
    public bool IsAlive { get; internal set; }
    /// <summary>Round tick at which it was fired. It starts moving on the tick after.</summary>
    public int FiredTick { get; internal set; }
    /// <summary>Ticks from firing to impact, as expected when it was fired.</summary>
    public int FlightTicks { get; internal set; }
    /// <summary>Id of the unit or building that fired it (may be dead by now).</summary>
    public int SourceId { get; internal set; }
    /// <summary>Id of the unit or building aimed at, 0 once that target is gone.</summary>
    public int TargetId => TargetUnit is { IsAlive: true } ? TargetUnit.Id : TargetBuilding is { IsAlive: true } ? TargetBuilding.Id : 0;

    internal Unit? TargetUnit;
    internal Building? TargetBuilding;
    internal AttackDef Attack = null!;
    internal UnitDef? SourceUnitDef;
    internal int Damage;
    internal DamageFlags Flags;
}
