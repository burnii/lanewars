namespace LaneWars.Sim;

/// <summary>A position in a player's build grid. X counts from the player's own back edge toward the enemy, Y across the lane.</summary>
public readonly record struct Cell(int X, int Y)
{
    public override string ToString() => $"({X},{Y})";
}

/// <summary>Attack types, armor types and the damage matrix (combat.json).</summary>
public sealed class CombatDef
{
    private readonly int[] _matrix;

    public IReadOnlyList<string> AttackTypes { get; }
    public IReadOnlyList<string> ArmorTypes { get; }
    public int MinimumDamage { get; }

    internal CombatDef(IReadOnlyList<string> attackTypes, IReadOnlyList<string> armorTypes, int[] matrix, int minimumDamage)
    {
        AttackTypes = attackTypes;
        ArmorTypes = armorTypes;
        _matrix = matrix;
        MinimumDamage = minimumDamage;
    }

    /// <summary>Damage dealt in percent of base damage (100 = neutral).</summary>
    public int DamagePct(int attackType, int armorType) => _matrix[attackType * ArmorTypes.Count + armorType];

    public int AttackTypeIndex(string id) => IndexOf(AttackTypes, id);
    public int ArmorTypeIndex(string id) => IndexOf(ArmorTypes, id);

    private static int IndexOf(IReadOnlyList<string> list, string id)
    {
        for (int i = 0; i < list.Count; i++) if (list[i] == id) return i;
        return -1;
    }
}

/// <summary>Gold income and bounties (economy.json).</summary>
public sealed class EconomyDef
{
    private readonly int[] _incomeByTier;
    private readonly int[] _unitBountyByTier;

    public int StartingGold { get; }
    public int BaseIncome { get; }
    /// <summary>Ticks between two gold payouts.</summary>
    public int GoldTickInterval { get; }
    /// <summary>Bounty for destroying a building, in percent of its gold cost.</summary>
    public int BuildingBountyPct { get; }
    /// <summary>Whether a unit killed by a building (the castle's own attack) pays its bounty to that building's owner.</summary>
    public bool BuildingKillsPayBounty { get; }
    /// <summary>Demolishing a finished building pays back this share of the gold spent on it, times its health share.</summary>
    public int DemolishRefundPct { get; internal init; }
    /// <summary>Share paid back for a building that is still under construction (times its health share if it was damaged).</summary>
    public int DemolishConstructionRefundPct { get; internal init; }
    /// <summary>Share of the special resource spent on the building that comes back. 0 = none.</summary>
    public int DemolishSpecialRefundPct { get; internal init; }
    public int MaxTier => _incomeByTier.Length;

    internal EconomyDef(int startingGold, int baseIncome, int goldTickInterval, int[] incomeByTier, int[] unitBountyByTier, int buildingBountyPct, bool buildingKillsPayBounty)
    {
        BuildingKillsPayBounty = buildingKillsPayBounty;
        StartingGold = startingGold;
        BaseIncome = baseIncome;
        GoldTickInterval = goldTickInterval;
        _incomeByTier = incomeByTier;
        _unitBountyByTier = unitBountyByTier;
        BuildingBountyPct = buildingBountyPct;
    }

    /// <summary>Income per gold tick of a completed building of the given tier (1-based). Tier 0 gives nothing.</summary>
    public int IncomeForTier(int tier) => tier >= 1 && tier <= _incomeByTier.Length ? _incomeByTier[tier - 1] : 0;

    public int UnitBountyForTier(int tier) => tier >= 1 && tier <= _unitBountyByTier.Length ? _unitBountyByTier[tier - 1] : 0;
}

/// <summary>The emergency power every player has (map.json, <c>lastResort</c>).</summary>
public sealed class LastResortDef
{
    /// <summary>Uses per round, or per match if <see cref="ChargesPerMatch"/>. 0 switches the power off.</summary>
    public int Charges { get; internal init; }
    /// <summary>False: the charges come back at every round start. True: they have to last for the whole match.</summary>
    public bool ChargesPerMatch { get; internal init; }
    /// <summary>Ticks between two uses.</summary>
    public int CooldownTicks { get; internal init; }
    /// <summary>Ticks between the call and the strike.</summary>
    public int WarningTicks { get; internal init; }
    public int RadiusMm { get; internal init; }
    /// <summary>Units of this tier and above are not destroyed but lose <see cref="SparedDamagePct"/> of their full health. 0 = everything dies.</summary>
    public int SpareFromTier { get; internal init; }
    public int SparedDamagePct { get; internal init; }
}

/// <summary>Geometry of the battlefield and the match rules (map.json). All lengths in millimetres.</summary>
public sealed class MapDef
{
    public int CellSizeMm { get; internal init; }
    /// <summary>Build grid columns (along the lane, X) and rows (across the lane, Y) per player.</summary>
    public int ZoneCols { get; internal init; }
    public int ZoneRows { get; internal init; }
    /// <summary>Length of the open lane between the two build zones.</summary>
    public int LaneLengthMm { get; internal init; }
    /// <summary>Cell of the castle's lowest corner in the player's local grid.</summary>
    public Cell CastleCell { get; internal init; }

    public int RoundsToWin { get; internal init; }
    public int IntermissionTicks { get; internal init; }
    /// <summary>A round that runs this long is decided by castle health. 0 = no limit.</summary>
    public int RoundTimeLimitTicks { get; internal init; }
    /// <summary>Health of a building when its construction starts, in percent of full health.</summary>
    public int ConstructionStartHpPct { get; internal init; }
    /// <summary>Rules of the emergency power.</summary>
    public LastResortDef LastResort { get; internal init; } = new();

    internal int RetargetTicks { get; init; }
    internal int SeparationPct { get; init; }
    internal int AllySeparationPct { get; init; }
    internal int AllySidestepPct { get; init; }
    internal int StuckTicks { get; init; }
    internal int PassThroughTicks { get; init; }
    internal int SpawnJitterMm { get; init; }
    /// <summary>Each spawn comes up to this many percent of the spawn interval early or late (the average stays the same).</summary>
    internal int SpawnTimeJitterPct { get; init; }

    /// <summary>
    /// In the open lane, units without a target drift toward a band this far to either side of the centre line,
    /// so the two armies meet instead of passing each other along opposite edges. 0 = no drift.
    /// </summary>
    public int LaneHalfWidthMm { get; internal init; }
    /// <summary>How steeply a unit outside the band walks toward it: sideways speed in percent of forward speed.</summary>
    internal int LaneDriftPct { get; init; }
    /// <summary>
    /// Inside the lane band, units without a target still drift gently toward this narrower band around the
    /// centre line, so that two armies walking along opposite edges of the lane come within sight of each other.
    /// </summary>
    internal int LaneMeetHalfWidthMm { get; init; }
    internal int LaneMeetDriftPct { get; init; }

    /// <summary>
    /// First and last grid row that open onto the lane band. A player's units leave the base through the front
    /// column of these rows; the base is wider than the lane, so they funnel toward it. All rows if there is no band.
    /// </summary>
    public int LaneRowFirst => LaneHalfWidthMm <= 0 ? 0 : Math.Max(0, (WidthMm / 2 - LaneHalfWidthMm) / CellSizeMm);
    public int LaneRowLast => LaneHalfWidthMm <= 0 ? ZoneRows - 1 : Math.Min(ZoneRows - 1, (WidthMm / 2 + LaneHalfWidthMm - 1) / CellSizeMm);

    public int ZoneDepthMm => ZoneCols * CellSizeMm;
    /// <summary>Total size along X.</summary>
    public int LengthMm => 2 * ZoneDepthMm + LaneLengthMm;
    /// <summary>Total size along Y.</summary>
    public int WidthMm => ZoneRows * CellSizeMm;

    /// <summary>+1 for player 0 (walks toward high X), −1 for player 1.</summary>
    public static int Forward(int player) => player == 0 ? 1 : -1;

    /// <summary>Converts a world X to the distance from the given player's own back edge (and back; the mapping is its own inverse).</summary>
    public int MirrorX(int player, int x) => player == 0 ? x : LengthMm - x;

    public bool IsCellInZone(Cell cell, int width = 1, int height = 1)
        => cell.X >= 0 && cell.Y >= 0 && cell.X + width <= ZoneCols && cell.Y + height <= ZoneRows;

    /// <summary>World X of the centre of a footprint whose lowest local cell is <paramref name="cell"/>.</summary>
    public int FootprintCenterX(int player, Cell cell, int width)
        => MirrorX(player, cell.X * CellSizeMm + width * CellSizeMm / 2);

    public int FootprintCenterY(Cell cell, int height) => cell.Y * CellSizeMm + height * CellSizeMm / 2;

    /// <summary>The cell of a player's grid that contains a world position. May be outside the zone; check with <see cref="IsCellInZone"/>.</summary>
    public Cell WorldToCell(int player, int x, int y)
    {
        int local = MirrorX(player, x);
        return new Cell(FloorDiv(local, CellSizeMm), FloorDiv(y, CellSizeMm));
    }

    /// <summary>
    /// The cell to pass to PlaceBuilding so that a footprint of the given size is centred as closely as possible
    /// on a world position (what a placement cursor wants).
    /// </summary>
    public Cell WorldToFootprintCell(int player, int x, int y, int width, int height)
    {
        int local = MirrorX(player, x);
        int cx = FloorDiv(local - width * CellSizeMm / 2 + CellSizeMm / 2, CellSizeMm);
        int cy = FloorDiv(y - height * CellSizeMm / 2 + CellSizeMm / 2, CellSizeMm);
        return new Cell(cx, cy);
    }

    /// <summary>True when a world X lies inside the given player's build zone.</summary>
    public bool IsInZone(int player, int x)
    {
        int local = MirrorX(player, x);
        return local >= 0 && local < ZoneDepthMm;
    }

    private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);
}

/// <summary>Rootgrowth-style building maturity: young buildings spawn slower, mature ones faster.</summary>
public sealed class GrowthDef
{
    /// <summary>Ticks from completion until a building is mature.</summary>
    public int MatureAfterTicks { get; internal init; }
    /// <summary>Spawn interval of a young building in percent (140 = 40% longer).</summary>
    public int YoungIntervalPct { get; internal init; }
    /// <summary>Spawn speed of a mature building in percent (115 = 15% faster).</summary>
    public int MatureSpeedPct { get; internal init; }
}

public sealed class RaceDef
{
    public string Id { get; internal init; } = "";
    public string Name { get; internal init; } = "";
    public int Index { get; internal init; }
    public BuildingDef Castle { get; internal set; } = null!;
    /// <summary>Id and display name of the race's special resource (Stone, Sap, …).</summary>
    public string SpecialResourceId { get; internal init; } = "";
    public string SpecialResourceName { get; internal init; } = "";
    /// <summary>Storage the player has without any building, on top of what producers add. 0 = none.</summary>
    public int SpecialResourceCap { get; internal init; }
    /// <summary>Presentation id and display name of the race's Last Resort (<c>signal_fire</c> / Signal Fire).</summary>
    public string LastResortId { get; internal init; } = "";
    public string LastResortName { get; internal init; } = "";
    public GrowthDef? Growth { get; internal init; }
    /// <summary>Buildings a player of this race can place, in build-menu order.</summary>
    public IReadOnlyList<BuildingDef> BuildMenu { get; internal set; } = Array.Empty<BuildingDef>();
    /// <summary>Every building of the race, including the castle and upgrade-only buildings.</summary>
    public IReadOnlyList<BuildingDef> Buildings { get; internal set; } = Array.Empty<BuildingDef>();
    public IReadOnlyList<UnitDef> Units { get; internal set; } = Array.Empty<UnitDef>();
    public IReadOnlyList<UpgradeDef> Upgrades { get; internal set; } = Array.Empty<UpgradeDef>();

    public override string ToString() => Id;
}

public enum TargetFilter
{
    /// <summary>Units and buildings.</summary>
    All,
    UnitsOnly,
    BuildingsOnly,
}

public sealed class ProjectileDef
{
    /// <summary>Join key for the projectile model and its effects (e.g. <c>arrow</c>).</summary>
    public string Id { get; internal init; } = "";
    /// <summary>Millimetres per tick.</summary>
    public int Speed { get; internal init; }
    /// <summary>Homing projectiles follow their target; others land where the target stood when they were fired.</summary>
    public bool Homing { get; internal init; }
    /// <summary>Height of the flight arc. Visual only.</summary>
    public int ArcHeightMm { get; internal init; }
}

/// <summary>An attack of a unit or of a building.</summary>
public sealed class AttackDef
{
    public int AttackType { get; internal init; }
    public string AttackTypeId { get; internal init; } = "";
    public int Damage { get; internal init; }
    /// <summary>Ticks between the starts of two attacks.</summary>
    public int IntervalTicks { get; internal init; }
    /// <summary>Ticks from the start of the attack until it hits (melee) or the projectile leaves (ranged).</summary>
    public int WindupTicks { get; internal init; }
    /// <summary>Reach beyond the attacker's and the target's own radius.</summary>
    public int RangeMm { get; internal init; }
    public int RangeVsBuildingsMm { get; internal init; }
    /// <summary>Targets closer than this cannot be attacked.</summary>
    public int MinRangeMm { get; internal init; }
    public int SplashRadiusMm { get; internal init; }
    /// <summary>Damage to secondary targets inside the splash radius, in percent.</summary>
    public int SplashPct { get; internal init; }
    public TargetFilter Targets { get; internal init; }
    /// <summary>Attacks a building in range before any unit.</summary>
    public bool PrefersBuildings { get; internal init; }
    /// <summary>Null for melee attacks.</summary>
    public ProjectileDef? Projectile { get; internal init; }

    public bool IsMelee => Projectile == null;
    public bool HasSplash => SplashRadiusMm > 0;
}

public sealed class UnitDef
{
    public string Id { get; internal init; } = "";
    public string Name { get; internal init; } = "";
    public int Index { get; internal init; }
    public string RaceId { get; internal init; } = "";
    public int Tier { get; internal init; }
    public int Hp { get; internal init; }
    public int ArmorType { get; internal init; }
    public string ArmorTypeId { get; internal init; } = "";
    /// <summary>Millimetres per tick.</summary>
    public int MoveSpeed { get; internal init; }
    public int RadiusMm { get; internal init; }
    public int AcquisitionRangeMm { get; internal init; }
    public AttackDef? Attack { get; internal init; }
    public IReadOnlyList<string> Tags { get; internal init; } = Array.Empty<string>();
    public IReadOnlyList<AbilityDef> Abilities { get; internal init; } = Array.Empty<AbilityDef>();
    /// <summary>Gold paid to the killer.</summary>
    public int Bounty { get; internal init; }
    /// <summary>The building that spawns this unit, if any.</summary>
    public BuildingDef? SpawnedBy { get; internal set; }

    internal AbilityDef[] AbilityArray { get; init; } = Array.Empty<AbilityDef>();

    public bool HasTag(string tag)
    {
        for (int i = 0; i < Tags.Count; i++) if (Tags[i] == tag) return true;
        return false;
    }

    public override string ToString() => Id;
}

public enum BuildingCategory
{
    Military,
    Economy,
    Support,
    Castle,
}

/// <summary>Per-building production of the race's special resource.</summary>
public sealed class ProductionDef
{
    public int Amount { get; internal init; }
    public int IntervalTicks { get; internal init; }
    /// <summary>Each completed producer raises the player's storage cap by this much. 0 = no cap.</summary>
    public int StorageCap { get; internal init; }
    /// <summary>Only produces once the building is mature (see <see cref="GrowthDef"/>).</summary>
    public bool RequiresMature { get; internal init; }
}

/// <summary>A supply link: the building only works while a working building of the required type is close by.</summary>
public sealed class LinkDef
{
    public BuildingDef Requires { get; internal set; } = null!;
    /// <summary>Largest distance between the two building centres.</summary>
    public int RangeMm { get; internal init; }
}

public enum AuraTargets
{
    /// <summary>Buildings that spawn units.</summary>
    Military,
    All,
}

/// <summary>An aura around a working building that changes the spawn speed of the owner's buildings in range.</summary>
public sealed class AuraDef
{
    /// <summary>Measured from the aura building's centre to the centre of the affected building.</summary>
    public int RadiusMm { get; internal init; }
    /// <summary>Spawn speed in percent (120 = 20% faster). Auras of the same building type do not stack.</summary>
    public int SpawnSpeedPct { get; internal init; }
    public AuraTargets Affects { get; internal init; }
}

public sealed class BuildingDef
{
    public string Id { get; internal init; } = "";
    public string Name { get; internal init; } = "";
    public int Index { get; internal init; }
    public string RaceId { get; internal init; } = "";
    public int Tier { get; internal init; }
    public BuildingCategory Category { get; internal init; }
    public int GoldCost { get; internal init; }
    /// <summary>Cost in the race's special resource.</summary>
    public int SpecialCost { get; internal init; }
    /// <summary>Extra gold for every building of this type the player already owns.</summary>
    public int GoldCostIncreasePerOwned { get; internal init; }
    public int BuildTicks { get; internal init; }
    public int Hp { get; internal init; }
    public int ArmorType { get; internal init; }
    public string ArmorTypeId { get; internal init; } = "";
    /// <summary>Footprint in cells along X and Y.</summary>
    public int FootprintW { get; internal init; }
    public int FootprintH { get; internal init; }
    public UnitDef? Spawns { get; internal set; }
    public int SpawnIntervalTicks { get; internal init; }
    /// <summary>Gold per gold tick while the building is complete.</summary>
    public int Income { get; internal init; }
    public ProductionDef? Produces { get; internal init; }
    public LinkDef? Link { get; internal init; }
    public AuraDef? Aura { get; internal init; }
    public AttackDef? Attack { get; internal init; }
    public int AcquisitionRangeMm { get; internal init; }
    /// <summary>False for castles and for buildings that only exist as an upgrade of another one.</summary>
    public bool Placeable { get; internal init; }
    public int Bounty { get; internal init; }
    /// <summary>
    /// Upgrades that can be bought at a building of this type: its morphs (specialisations) and the tracks of the
    /// building it descends from.
    /// </summary>
    public IReadOnlyList<UpgradeDef> Upgrades { get; internal set; } = Array.Empty<UpgradeDef>();
    /// <summary>
    /// The placeable building this type is an upgrade of (Barracks for a Pike Hall, Market for a Guild Hall);
    /// the building itself if it is not the result of a morph.
    /// </summary>
    public BuildingDef BaseBuilding { get; internal set; } = null!;

    internal string? SpawnsId { get; init; }
    internal string? LinkRequiresId { get; init; }

    public override string ToString() => Id;
}

public enum UpgradeKind
{
    /// <summary>Turns the building into another building type (Market → Guild Hall).</summary>
    Morph,
    /// <summary>
    /// No longer used. Stage 1 had research that improved every unit of a kind for the player; since GAME_DESIGN
    /// §9.3 every upgrade belongs to one building (<see cref="Track"/>).
    /// </summary>
    Research,
    /// <summary>
    /// Levels bought at one building. They change only that building and the units it spawns from then on
    /// (Weapons, Armor, Drill, Castle Walls).
    /// </summary>
    Track,
}

public enum UpgradeStat
{
    HpPct,
    DamagePct,
    DamageTakenPct,
    MoveSpeedPct,
    RangePct,
    /// <summary>The building spawns faster (Drill). Only for the building itself.</summary>
    SpawnSpeedPct,
}

public sealed class UpgradeEffect
{
    /// <summary>
    /// Who the effect changes. Every upgrade in the shipped data belongs to one building, so exactly one of
    /// <see cref="SpawnedUnits"/> and <see cref="ThisBuilding"/> is set; <see cref="Unit"/>, <see cref="Building"/>
    /// and <see cref="AllBuildings"/> are leftovers of the player-wide research of stage 1 and are never set.
    /// </summary>
    public UnitDef? Unit { get; internal init; }
    public BuildingDef? Building { get; internal init; }
    public bool AllBuildings { get; internal init; }
    /// <summary>The units the upgraded building spawns from now on. Units already on the field keep what they had.</summary>
    public bool SpawnedUnits { get; internal init; }
    /// <summary>The upgraded building itself.</summary>
    public bool ThisBuilding { get; internal init; }
    public UpgradeStat Stat { get; internal init; }
    /// <summary>Change in percentage points per level (20 = +20%, −15 = −15%).</summary>
    public int Value { get; internal init; }
}

/// <summary>One level of a track upgrade: what it costs and how long it takes.</summary>
public sealed class UpgradeLevelDef
{
    /// <summary>Fixed gold part of the price.</summary>
    public int GoldCost { get; internal init; }
    /// <summary>Further gold in percent of the price of the building the upgrade is bought at (the type it was placed as).</summary>
    public int GoldCostPct { get; internal init; }
    public int SpecialCost { get; internal init; }
    public int Ticks { get; internal init; }
}

public sealed class UpgradeDef
{
    public string Id { get; internal init; } = "";
    public string Name { get; internal init; } = "";
    public int Index { get; internal init; }
    public string RaceId { get; internal init; } = "";
    public UpgradeKind Kind { get; internal init; }
    /// <summary>The building type the upgrade is bought at.</summary>
    public BuildingDef At { get; internal init; } = null!;
    public BuildingDef? MorphTo { get; internal init; }
    public int GoldCost { get; internal init; }
    public int SpecialCost { get; internal init; }
    public int Ticks { get; internal init; }
    public int MaxLevel { get; internal init; }
    public IReadOnlyList<UpgradeEffect> Effects { get; internal init; } = Array.Empty<UpgradeEffect>();
    /// <summary>
    /// For a <see cref="UpgradeKind.Track"/>: which track it is (<c>weapons</c>, <c>armor</c>, <c>drill</c>,
    /// <c>walls</c>); the same for every race, so the client can use one icon slot per track. Empty for a morph.
    /// </summary>
    public string TrackId { get; internal init; } = "";
    /// <summary>
    /// Every building type the upgrade is offered at as placed; a specialised building keeps the tracks of the
    /// building it was placed as. <see cref="At"/> is the first entry. For what a given building offers, read
    /// <see cref="BuildingDef.Upgrades"/>.
    /// </summary>
    public IReadOnlyList<BuildingDef> AtBuildings { get; internal init; } = Array.Empty<BuildingDef>();
    /// <summary>
    /// One entry per level, cheapest first. For a morph a single entry with its price. <see cref="GoldCost"/>,
    /// <see cref="SpecialCost"/> and <see cref="Ticks"/> are the fixed values of the first level; the real price
    /// of the next level at a given building comes from <see cref="Match.GetUpgradeOffer"/>.
    /// </summary>
    public IReadOnlyList<UpgradeLevelDef> Levels { get; internal init; } = Array.Empty<UpgradeLevelDef>();

    public override string ToString() => Id;
}

/// <summary>A fixed build order an AI follows before it decides freely (ai.json).</summary>
public sealed class AiOpeningDef
{
    public string Id { get; internal init; } = "";
    public string Name { get; internal init; } = "";
    public string RaceId { get; internal init; } = "";
    public IReadOnlyList<BuildingDef> Build { get; internal init; } = Array.Empty<BuildingDef>();
}

/// <summary>AI configuration (ai.json).</summary>
public sealed class AiDef
{
    public IReadOnlyList<AiDifficultyDef> Difficulties { get; internal init; } = Array.Empty<AiDifficultyDef>();
    public IReadOnlyList<AiOpeningDef> Openings { get; internal init; } = Array.Empty<AiOpeningDef>();

    internal IReadOnlyList<int> CorridorRows { get; init; } = Array.Empty<int>();
    internal int EconomyColumn { get; init; }
    internal int SupportColumn { get; init; }
    internal int MilitaryColumn { get; init; }
    /// <summary>Placement scores: per half cell away from the wanted column, random spread, and the three bonuses.</summary>
    internal int ColumnWeight { get; init; }
    internal int PlacementJitter { get; init; }
    internal int SupplierScore { get; init; }
    internal int InAuraScore { get; init; }
    internal int CoversSpawnerScore { get; init; }
    internal AiScoresDef Scores { get; init; } = null!;
    internal AiRulesDef Rules { get; init; } = null!;
    internal IReadOnlyList<AiCounterTable> Counters { get; init; } = Array.Empty<AiCounterTable>();

    internal AiCounterTable? FindCounters(RaceDef race, RaceDef against)
    {
        foreach (var t in Counters) if (t.RaceId == race.Id && t.AgainstId == against.Id) return t;
        return null;
    }

    public AiDifficultyDef? FindDifficulty(string id)
    {
        foreach (var d in Difficulties) if (d.Id == id) return d;
        return null;
    }

    public AiOpeningDef? FindOpening(string id)
    {
        foreach (var o in Openings) if (o.Id == id) return o;
        return null;
    }
}
