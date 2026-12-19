namespace LaneWars.Sim;

/// <summary>A building (castles included). Read-only for the client.</summary>
public sealed class Building : IEntity
{
    public int Id { get; internal set; }
    public int Player { get; internal set; }
    /// <summary>Current type. Changes when the building is upgraded into another one (Market → Guild Hall).</summary>
    public BuildingDef Def { get; internal set; } = null!;
    /// <summary>The type the building was placed as.</summary>
    public BuildingDef PlacedAs { get; internal set; } = null!;
    /// <summary>Lowest cell of the footprint in the owner's grid.</summary>
    public Cell Cell { get; internal set; }
    /// <summary>Centre of the footprint in world millimetres. Buildings never move.</summary>
    public int X { get; internal set; }
    public int Y { get; internal set; }
    /// <summary>Half the footprint size in millimetres.</summary>
    public int HalfWidth { get; internal set; }
    public int HalfHeight { get; internal set; }

    public int Hp { get; internal set; }
    public int MaxHp { get; internal set; }
    public bool IsAlive { get; internal set; }

    /// <summary>Gold the owner has put into this building: its price plus every upgrade bought at it. The demolish refund is a share of this.</summary>
    public int GoldSpent { get; internal set; }
    /// <summary>Special resource (Stone, Sap) the owner has put into this building.</summary>
    public int SpecialSpent { get; internal set; }

    /// <summary>
    /// Completed levels of a track upgrade (Weapons, Armor, Drill, Castle Walls) at this building; 0 or 1 for a
    /// morph. Levels belong to the building: they stay when it is specialised and are gone when it is.
    /// </summary>
    public int GetUpgradeLevel(UpgradeDef upgrade) => Levels == null ? 0 : Levels[upgrade.Index];
    /// <summary>True once the building was turned into another type by an upgrade (a specialisation, or Market into Guild Hall).</summary>
    public bool IsMorphed => !ReferenceEquals(Def, PlacedAs);
    /// <summary>Length of the upgrade that is running, in ticks; 0 if none. Progress is <see cref="UpgradeProgressTicks"/>.</summary>
    public int UpgradeTicks { get; internal set; }
    /// <summary>Health and spawn speed of this building in percent of its type's values, from its own upgrades (100 = none).</summary>
    public int HpPct { get; internal set; } = 100;
    public int UpgradeSpawnSpeedPct { get; internal set; } = 100;

    /// <summary>False while under construction.</summary>
    public bool IsComplete { get; internal set; }
    public int BuildProgressTicks { get; internal set; }
    public int BuildTicks { get; internal set; }

    /// <summary>False while a supply link (Farm → Mill → Bakery) is missing. Always true for buildings without a link.</summary>
    public bool IsLinked { get; internal set; }
    /// <summary>The building this one draws its supply from, 0 if none. For the cosmetic carts.</summary>
    public int SupplierId { get; internal set; }
    /// <summary>True while a spawn-speed aura (Bakery) covers this building.</summary>
    public bool IsBoosted { get; internal set; }
    /// <summary>True once a building of a race with growth has matured.</summary>
    public bool IsMature { get; internal set; }
    /// <summary>Ticks since completion.</summary>
    public int AgeTicks { get; internal set; }
    /// <summary>
    /// Growth from sapling to mature building, 0–1000. Always 1000 for buildings that do not grow (every building
    /// of a race without growth, and castles).
    /// </summary>
    public int MaturityPermille => MatureAfterTicks <= 0 || IsMature ? 1000 : Math.Min(999, (int)((long)AgeTicks * 1000 / MatureAfterTicks));
    /// <summary>Ticks until the building matures; 0 once it is mature or if it does not grow. Counts only while it is complete.</summary>
    public int TicksToMature => MatureAfterTicks <= 0 || IsMature ? 0 : Math.Max(1, MatureAfterTicks - AgeTicks);
    /// <summary>Remaining ticks of a spawn pause, 0 if not paused.</summary>
    public int SpawnPauseTicks { get; internal set; }

    /// <summary>Progress toward the next spawn, 0–1000.</summary>
    public int SpawnProgressPermille => SpawnTarget <= 0 || SpawnProgress <= 0 ? 0 : (int)(SpawnProgress * 1000 / SpawnTarget);
    /// <summary>Current spawn speed in percent of the base speed (120 with a Bakery, 0 while paused).</summary>
    public int SpawnSpeedPct => SpawnPauseTicks > 0 ? 0 : SpawnRate / 10;
    /// <summary>Ticks until the next unit at the current speed, −1 if the building does not spawn right now.</summary>
    public int TicksToNextSpawn
    {
        get
        {
            if (!IsComplete || SpawnTarget <= 0 || SpawnRate <= 0 || SpawnPauseTicks > 0) return -1;
            return (int)((SpawnTarget - SpawnProgress + SpawnRate - 1) / SpawnRate);
        }
    }

    /// <summary>
    /// Progress toward the next unit of special resource (a Quarry's next Stone), 0–1000. Stays where it is while
    /// the store is full. The stored amount itself belongs to the player: <see cref="PlayerState.Special"/>.
    /// </summary>
    public int ProductionProgressPermille => Def.Produces == null ? 0 : ProductionProgress * 1000 / Def.Produces.IntervalTicks;

    /// <summary>The upgrade being worked on, if any.</summary>
    public UpgradeDef? ActiveUpgrade { get; internal set; }
    public int UpgradeProgressTicks { get; internal set; }

    /// <summary>True when complete and supplied, i.e. its aura and production are active.</summary>
    public bool IsWorking => IsAlive && IsComplete && IsLinked;

    /// <summary>Id of the unit a building with an attack is aiming at, 0 if none.</summary>
    public int TargetId => TargetUnit is { IsAlive: true } ? TargetUnit.Id : 0;

    internal int[]? Levels;
    /// <summary>Stats of the units this building spawns at its current levels; null = the type's base stats.</summary>
    internal UnitMods? SpawnMods;
    /// <summary>Damage of the building's own attack in percent.</summary>
    internal int DamagePct = 100;
    internal long SpawnProgress;
    internal long SpawnTarget;
    internal int SpawnRate = 1000;
    internal int AuraSpeedPct = 100;
    internal int ProductionProgress;
    internal int BaseMaxHp;
    internal int DamageTakenPct = 100;
    internal Unit? TargetUnit;
    internal int Windup;
    internal int AttackCooldown;
    internal int SpawnCount;
    /// <summary>Ticks after completion at which the building matures; 0 = it does not grow.</summary>
    internal int MatureAfterTicks;
    /// <summary>Scratch values while supply links are recomputed.</summary>
    internal bool NewLinked;
    internal int NewSupplierId;
}
