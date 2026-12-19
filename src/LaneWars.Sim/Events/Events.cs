namespace LaneWars.Sim;

// Every event carries the ids, types and positions the client needs, because the entity itself may
// already be gone from the state lists when the client reads the event.

public readonly record struct UnitSpawnedEvent(int UnitId, int Player, UnitDef Type, int X, int Y, int BuildingId);

/// <param name="KillerId">Unit or building that dealt the killing blow, 0 if unknown.</param>
/// <param name="AttackType">Index into <see cref="CombatDef.AttackTypes"/>, −1 if not killed by an attack.</param>
public readonly record struct UnitDiedEvent(int UnitId, int Player, UnitDef Type, int X, int Y, int KillerId, int KillerPlayer, int AttackType);

/// <summary>A unit or a building began an attack. The hit or the projectile follows <see cref="WindupTicks"/> later.</summary>
public readonly record struct AttackStartedEvent(
    int AttackerId, bool AttackerIsBuilding, int Player, int X, int Y,
    int TargetId, bool TargetIsBuilding, int TargetX, int TargetY,
    int WindupTicks, bool IsRanged);

[Flags]
public enum DamageFlags
{
    None = 0,
    /// <summary>Secondary target of a splash attack.</summary>
    Splash = 1,
    /// <summary>Damage returned to a melee attacker (Thornling).</summary>
    Reflected = 2,
    /// <summary>Boosted by an ability such as the Knight's charge. Worth a bigger damage number.</summary>
    Empowered = 4,
    /// <summary>The target died from this damage.</summary>
    Killed = 8,
    /// <summary>Came from an ability, not from a normal attack (death burst).</summary>
    Ability = 16,
}

/// <param name="SourceId">Unit or building that caused it, 0 if it no longer applies.</param>
/// <param name="Amount">Health actually removed, after the combat matrix and upgrades.</param>
/// <param name="AttackType">Index into <see cref="CombatDef.AttackTypes"/>.</param>
/// <param name="ArmorType">Index into <see cref="CombatDef.ArmorTypes"/>.</param>
/// <param name="EffectivenessPct">The combat matrix entry that applied (200 = strong hit, 35 = weak hit).</param>
public readonly record struct DamageDealtEvent(
    int SourceId, int SourcePlayer, int TargetId, bool TargetIsBuilding, int TargetPlayer,
    int X, int Y, int Amount, int AttackType, int ArmorType, int EffectivenessPct,
    DamageFlags Flags, int RemainingHp);

/// <param name="TargetId">0 for a shot at the ground.</param>
/// <param name="FlightTicks">Expected ticks until impact.</param>
public readonly record struct ProjectileFiredEvent(
    int ProjectileId, ProjectileDef Type, int SourceId, bool SourceIsBuilding, int Player,
    int X, int Y, int TargetId, bool TargetIsBuilding, int TargetX, int TargetY, int FlightTicks);

/// <param name="TargetId">The unit or building hit, 0 if it hit the ground or its target was already gone.</param>
/// <param name="SplashRadiusMm">0 for single-target projectiles.</param>
public readonly record struct ProjectileHitEvent(int ProjectileId, ProjectileDef Type, int Player, int X, int Y, int TargetId, bool TargetIsBuilding, int SplashRadiusMm);

/// <param name="SourceId">The healer, or the unit itself for regeneration.</param>
public readonly record struct HealedEvent(int SourceId, int TargetId, int Player, int X, int Y, int Amount, int NewHp);

/// <param name="TargetId">Unit or building the ability was used on, 0 if none.</param>
public readonly record struct AbilityTriggeredEvent(int UnitId, int Player, UnitDef UnitType, AbilityDef Ability, int X, int Y, int TargetId, int TargetX, int TargetY);

public readonly record struct BuildingPlacedEvent(int BuildingId, int Player, BuildingDef Type, Cell Cell, int X, int Y, int BuildTicks);

public readonly record struct BuildingCompletedEvent(int BuildingId, int Player, BuildingDef Type, int X, int Y);

public readonly record struct BuildingDestroyedEvent(int BuildingId, int Player, BuildingDef Type, int X, int Y, int KillerId, int KillerPlayer, bool WasComplete);

/// <summary>
/// The owner tore the building down. Not a <see cref="BuildingDestroyedEvent"/>: nobody gets a bounty and nothing
/// was fought over, so the client should let it vanish without a ruin.
/// </summary>
/// <param name="Refund">Gold paid back to the owner.</param>
/// <param name="SpecialRefund">Special resource paid back (0 with the shipped data).</param>
public readonly record struct BuildingDemolishedEvent(int BuildingId, int Player, BuildingDef Type, int X, int Y, int Refund, int SpecialRefund, bool WasComplete);

/// <summary>A player called their Last Resort. Both sides see the warning; the strike follows at <see cref="ImpactTick"/>.</summary>
/// <param name="EffectId">Presentation id of the caller's race (<c>signal_fire</c>, <c>grove_wrath</c>).</param>
/// <param name="WarningTicks">Ticks from now until the strike.</param>
/// <param name="ImpactTick">Value of <see cref="Match.Tick"/> in the tick the strike lands.</param>
/// <param name="ChargesLeft">Charges the player has left after this use.</param>
public readonly record struct LastResortCalledEvent(int Player, string EffectId, int X, int Y, int RadiusMm, int WarningTicks, int ImpactTick, int ChargesLeft);

/// <summary>A Last Resort landed. Every unit it killed also raised a <see cref="UnitDiedEvent"/> in this tick.</summary>
/// <param name="UnitsKilled">Enemy units destroyed.</param>
/// <param name="UnitsDamaged">Enemy units that were only damaged (the "spare big units" data switch).</param>
public readonly record struct LastResortStruckEvent(int Player, string EffectId, int X, int Y, int RadiusMm, int UnitsKilled, int UnitsDamaged);

/// <summary>A supply link, aura boost, maturity or spawn pause of a building changed. Carries the new values.</summary>
public readonly record struct BuildingStatusChangedEvent(int BuildingId, int Player, BuildingDef Type, int X, int Y, bool IsLinked, int SupplierId, bool IsBoosted, bool IsMature, bool IsPaused, int SpawnSpeedPct);

/// <summary>A building of a race with growth (Verdant Choir) turned from a sapling into its mature form.</summary>
public readonly record struct BuildingMaturedEvent(int BuildingId, int Player, BuildingDef Type, int X, int Y);

public readonly record struct UpgradeStartedEvent(int BuildingId, int Player, UpgradeDef Upgrade, int X, int Y, int Ticks);

/// <param name="Level">New level of a research upgrade; 1 for a morph.</param>
/// <param name="NewType">The building's type after the upgrade (changed for a morph).</param>
public readonly record struct UpgradeCompletedEvent(int BuildingId, int Player, UpgradeDef Upgrade, int X, int Y, int Level, BuildingDef OldType, BuildingDef NewType);

public readonly record struct GoldTickEvent(int Player, int Amount, int Gold);

public readonly record struct BountyEvent(int Player, int Amount, int X, int Y, int VictimId, bool VictimIsBuilding);

public readonly record struct ResourceProducedEvent(int Player, int BuildingId, int X, int Y, int Amount, int Total);

public readonly record struct CommandRejectedEvent(int Player, Command Command, CommandResult Reason);

public readonly record struct RoundStartedEvent(int Round);

public enum RoundEndReason
{
    CastleDestroyed,
    /// <summary>The round hit its time limit and was decided by castle health.</summary>
    TimeLimit,
}

public readonly record struct RoundEndedEvent(int Round, int Winner, RoundEndReason Reason, int RoundsWonPlayer0, int RoundsWonPlayer1, int RoundTicks);

public readonly record struct MatchEndedEvent(int Winner, int RoundsWonPlayer0, int RoundsWonPlayer1);

/// <summary>The events of one kind from the last tick. Enumerating with <c>foreach</c> does not allocate.</summary>
public sealed class EventList<T> where T : struct
{
    private T[] _items = new T[16];
    private int _count;

    public int Count => _count;

    public ref readonly T this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_count) throw new ArgumentOutOfRangeException(nameof(index));
            return ref _items[index];
        }
    }

    public ReadOnlySpan<T> AsSpan() => new(_items, 0, _count);

    public ReadOnlySpan<T>.Enumerator GetEnumerator() => AsSpan().GetEnumerator();

    internal void Add(in T item)
    {
        if (_count == _items.Length) Array.Resize(ref _items, _items.Length * 2);
        _items[_count++] = item;
    }

    internal void Clear()
    {
        // Events hold references to definitions and commands only, so stale slots keep nothing alive that matters.
        _count = 0;
    }
}

/// <summary>
/// Everything that happened during the last <see cref="Match.Step"/>. The lists are cleared at the start of
/// the next step, so read them after every single step, also when several steps run in one frame.
/// </summary>
public sealed class MatchEvents
{
    public EventList<UnitSpawnedEvent> UnitSpawned { get; } = new();
    public EventList<UnitDiedEvent> UnitDied { get; } = new();
    public EventList<AttackStartedEvent> AttackStarted { get; } = new();
    public EventList<DamageDealtEvent> DamageDealt { get; } = new();
    public EventList<ProjectileFiredEvent> ProjectileFired { get; } = new();
    public EventList<ProjectileHitEvent> ProjectileHit { get; } = new();
    public EventList<HealedEvent> Healed { get; } = new();
    public EventList<AbilityTriggeredEvent> AbilityTriggered { get; } = new();
    public EventList<BuildingPlacedEvent> BuildingPlaced { get; } = new();
    public EventList<BuildingCompletedEvent> BuildingCompleted { get; } = new();
    public EventList<BuildingDestroyedEvent> BuildingDestroyed { get; } = new();
    public EventList<BuildingDemolishedEvent> BuildingDemolished { get; } = new();
    public EventList<LastResortCalledEvent> LastResortCalled { get; } = new();
    public EventList<LastResortStruckEvent> LastResortStruck { get; } = new();
    public EventList<BuildingStatusChangedEvent> BuildingStatusChanged { get; } = new();
    public EventList<BuildingMaturedEvent> BuildingMatured { get; } = new();
    public EventList<UpgradeStartedEvent> UpgradeStarted { get; } = new();
    public EventList<UpgradeCompletedEvent> UpgradeCompleted { get; } = new();
    public EventList<GoldTickEvent> GoldTick { get; } = new();
    public EventList<BountyEvent> Bounty { get; } = new();
    public EventList<ResourceProducedEvent> ResourceProduced { get; } = new();
    public EventList<CommandRejectedEvent> CommandRejected { get; } = new();
    public EventList<RoundStartedEvent> RoundStarted { get; } = new();
    public EventList<RoundEndedEvent> RoundEnded { get; } = new();
    public EventList<MatchEndedEvent> MatchEnded { get; } = new();

    internal void Clear()
    {
        UnitSpawned.Clear();
        UnitDied.Clear();
        AttackStarted.Clear();
        DamageDealt.Clear();
        ProjectileFired.Clear();
        ProjectileHit.Clear();
        Healed.Clear();
        AbilityTriggered.Clear();
        BuildingPlaced.Clear();
        BuildingCompleted.Clear();
        BuildingDestroyed.Clear();
        BuildingDemolished.Clear();
        LastResortCalled.Clear();
        LastResortStruck.Clear();
        BuildingStatusChanged.Clear();
        BuildingMatured.Clear();
        UpgradeStarted.Clear();
        UpgradeCompleted.Clear();
        GoldTick.Clear();
        Bounty.Clear();
        ResourceProduced.Clear();
        CommandRejected.Clear();
        RoundStarted.Clear();
        RoundEnded.Clear();
        MatchEnded.Clear();
    }
}
