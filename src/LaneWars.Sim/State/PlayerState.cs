namespace LaneWars.Sim;

/// <summary>One side of the match. Read-only for the client.</summary>
public sealed class PlayerState
{
    public int Index { get; }
    public RaceDef Race { get; }
    public int Gold { get; internal set; }
    /// <summary>Gold received at the next gold tick.</summary>
    public int Income { get; internal set; }
    /// <summary>Amount of the race's special resource (Stone for Highmark).</summary>
    public int Special { get; internal set; }
    /// <summary>Production stops while <see cref="Special"/> is at or above this. 0 = the player has no storage.</summary>
    public int SpecialCap { get; internal set; }
    /// <summary>The player's castle. After it fell, the destroyed building object stays here until the next round.</summary>
    public Building Castle { get; internal set; } = null!;
    /// <summary>Statistics of the current round.</summary>
    public PlayerStats Stats { get; internal set; }
    /// <summary>Rounds won in this series.</summary>
    public int RoundsWon { get; internal set; }

    /// <summary>Uses of the Last Resort the player has left (this round, or this match if the data says so).</summary>
    public int LastResortCharges { get; internal set; }
    /// <summary>Ticks until the Last Resort can be used again, 0 if it is ready.</summary>
    public int LastResortCooldownTicks { get; internal set; }
    /// <summary>The strike that has been called and has not landed yet, or null.</summary>
    public LastResortStrike? PendingLastResort { get; internal set; }

    internal readonly int[] UpgradeLevels;
    internal readonly int[] OwnedByPlacedType;
    internal readonly UnitMods[] UnitMods;
    internal readonly int[] BuildingHpPct;
    internal readonly int[] BuildingDamageTakenPct;
    internal readonly int[] BuildingDamagePct;
    internal bool SupportDirty;

    internal PlayerState(int index, RaceDef race, GameData data)
    {
        Index = index;
        Race = race;
        UpgradeLevels = new int[data.Upgrades.Count];
        OwnedByPlacedType = new int[data.Buildings.Count];
        UnitMods = new UnitMods[data.Units.Count];
        for (int i = 0; i < UnitMods.Length; i++) UnitMods[i] = new UnitMods();
        BuildingHpPct = new int[data.Buildings.Count];
        BuildingDamageTakenPct = new int[data.Buildings.Count];
        BuildingDamagePct = new int[data.Buildings.Count];
        Stats = new PlayerStats(data);
    }

    /// <summary>Completed levels of a research upgrade.</summary>
    public int GetUpgradeLevel(UpgradeDef upgrade) => UpgradeLevels[upgrade.Index];

    /// <summary>Number of standing buildings (including construction sites) that were placed as the given type.</summary>
    public int GetOwnedCount(BuildingDef placedAs) => OwnedByPlacedType[placedAs.Index];

    /// <summary>What the next building of this type costs in gold, including the rising price of Markets.</summary>
    public int GetGoldCost(BuildingDef building)
        => building.GoldCost + building.GoldCostIncreasePerOwned * OwnedByPlacedType[building.Index];
}

/// <summary>A Last Resort that has been called: where it lands and when.</summary>
/// <param name="X">World position of the centre, millimetres.</param>
/// <param name="ImpactTick">Value of <see cref="Match.Tick"/> in the tick the strike lands.</param>
public readonly record struct LastResortStrike(int X, int Y, int RadiusMm, int ImpactTick);

/// <summary>Per-round statistics of one player, for the end-of-round screen and for balancing.</summary>
public sealed class PlayerStats
{
    public int GoldEarned { get; internal set; }
    public int GoldFromBounties { get; internal set; }
    public int GoldSpent { get; internal set; }
    public int UnitsSpawned { get; internal set; }
    public int UnitsLost { get; internal set; }
    public int UnitsKilled { get; internal set; }
    public int BuildingsPlaced { get; internal set; }
    public int BuildingsLost { get; internal set; }
    public int BuildingsDestroyed { get; internal set; }
    public long DamageDealt { get; internal set; }
    public long DamageToCastle { get; internal set; }
    public long HealingDone { get; internal set; }
    public int BuildingsDemolished { get; internal set; }
    public int GoldRefunded { get; internal set; }
    public int LastResortsUsed { get; internal set; }
    public int LastResortKills { get; internal set; }

    internal readonly int[] SpawnedByUnit;
    internal readonly int[] KillsByUnit;
    internal readonly long[] DamageByUnit;
    internal readonly long[] BuildingDamageByUnit;
    internal readonly long[] HealingByUnit;
    internal readonly int[] PlacedByBuilding;
    internal readonly int[] GoldSpentByBuilding;
    internal readonly int[] UpgradesBought;

    internal PlayerStats(GameData data)
    {
        SpawnedByUnit = new int[data.Units.Count];
        KillsByUnit = new int[data.Units.Count];
        DamageByUnit = new long[data.Units.Count];
        BuildingDamageByUnit = new long[data.Units.Count];
        HealingByUnit = new long[data.Units.Count];
        PlacedByBuilding = new int[data.Buildings.Count];
        GoldSpentByBuilding = new int[data.Buildings.Count];
        UpgradesBought = new int[data.Upgrades.Count];
    }

    public int GetSpawned(UnitDef unit) => SpawnedByUnit[unit.Index];
    public int GetKills(UnitDef unit) => KillsByUnit[unit.Index];
    /// <summary>Damage dealt by units of this type, to units and buildings.</summary>
    public long GetDamage(UnitDef unit) => DamageByUnit[unit.Index];
    public long GetBuildingDamage(UnitDef unit) => BuildingDamageByUnit[unit.Index];
    public long GetHealing(UnitDef unit) => HealingByUnit[unit.Index];
    /// <summary>Buildings placed as (or upgraded into) this type.</summary>
    public int GetPlaced(BuildingDef building) => PlacedByBuilding[building.Index];
    public int GetGoldSpent(BuildingDef building) => GoldSpentByBuilding[building.Index];
    public int GetUpgradesBought(UpgradeDef upgrade) => UpgradesBought[upgrade.Index];
}
