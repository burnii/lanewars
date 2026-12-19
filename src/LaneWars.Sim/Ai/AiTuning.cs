namespace LaneWars.Sim;

/// <summary>
/// How much the AI wants each kind of purchase (ai.json, "scores"). Of everything it could buy within its saving
/// horizon it takes the highest score, so these set the order of its plan: what it does before more army.
/// </summary>
internal sealed class AiScoresDef
{
    public int Military { get; private init; }
    public int Economy { get; private init; }
    public int Morph { get; private init; }
    public int SupplyChain { get; private init; }
    public int Producer { get; private init; }
    public int Upgrade { get; private init; }
    public int ExtraAura { get; private init; }

    internal static AiScoresDef Read(JObj o) => new()
    {
        Military = o.Int("military", 1),
        Economy = o.Int("economy", 0),
        Morph = o.Int("morph", 0),
        SupplyChain = o.Int("supplyChain", 0),
        Producer = o.Int("producer", 0),
        Upgrade = o.Int("upgrade", 0),
        ExtraAura = o.Int("extraAura", 0),
    };
}

/// <summary>Thresholds of the AI's rules of thumb (ai.json, "rules").</summary>
internal sealed class AiRulesDef
{
    /// <summary>An enemy spawner counts like this many of its units when the AI reads the enemy's army.</summary>
    public int SpawnerWeight { get; private init; }
    /// <summary>Enemy spawners that must stand before the AI answers the enemy's army instead of building its default rotation.</summary>
    public int CounterAtEnemySpawners { get; private init; }
    /// <summary>Enemy units inside the own build zone from which the AI feels attacked.</summary>
    public int ThreatIntruders { get; private init; }
    /// <summary>The enemy army may be ahead by the price of this many cheapest spawners before the AI feels attacked.</summary>
    public int ThreatGraceSpawners { get; private init; }
    /// <summary>Under attack the AI saves only for this share of its usual saving horizon.</summary>
    public int ThreatSaveHorizonPct { get; private init; }
    /// <summary>Spawners outside every aura from which a further aura building pays off.</summary>
    public int ExtraAuraAtUncovered { get; private init; }
    public int MaxAuraBuildings { get; private init; }
    /// <summary>
    /// A unit upgrade is bought when its percentage times the gold price of the spawners it improves reaches this
    /// many percent of its own price. 100 = as soon as it adds as much as the same gold in spawners would.
    /// </summary>
    public int UpgradeMinReturnPct { get; private init; }
    /// <summary>Castle health in percent below which the AI buys upgrades for the castle and for buildings.</summary>
    public int CastleDamagedPct { get; private init; }
    /// <summary>
    /// For races whose buildings grow: the saving horizon in percent of the usual one. Below 100 the AI plants what
    /// it can pay for now instead of saving, because a sapling planted earlier matures earlier.
    /// </summary>
    public int GrowthSaveHorizonPct { get; private init; }
    /// <summary>
    /// The AI calls its Last Resort when the enemy units one strike would destroy inside its base are worth at
    /// least this much, counted in bounty gold (a tier 1 unit is worth 3 with the shipped data).
    /// </summary>
    public int LastResortMinBounty { get; private init; }
    /// <summary>Castle health in percent below which half of that is enough: the base is about to fall.</summary>
    public int LastResortCastlePct { get; private init; }
    /// <summary>The last charge is kept for a bigger catch: the threshold in percent of the usual one while the castle is healthy.</summary>
    public int LastResortLastChargePct { get; private init; }

    internal static AiRulesDef Read(JObj o) => new()
    {
        SpawnerWeight = o.Int("spawnerWeight", 0, 100),
        CounterAtEnemySpawners = o.Int("counterAtEnemySpawners", 0),
        ThreatIntruders = o.Int("threatIntruders", 1),
        ThreatGraceSpawners = o.Int("threatGraceSpawners", 0),
        ThreatSaveHorizonPct = o.Int("threatSaveHorizonPct", 0, 100),
        ExtraAuraAtUncovered = o.Int("extraAuraAtUncovered", 1),
        MaxAuraBuildings = o.Int("maxAuraBuildings", 1),
        UpgradeMinReturnPct = o.Int("upgradeMinReturnPct", 0),
        CastleDamagedPct = o.Int("castleDamagedPct", 0, 100),
        GrowthSaveHorizonPct = o.Int("growthSaveHorizonPct", 0, 100),
        LastResortMinBounty = o.Int("lastResortMinBounty", 1),
        LastResortCastlePct = o.Int("lastResortCastlePct", 0, 100),
        LastResortLastChargePct = o.Int("lastResortLastChargePct", 100, 1000),
    };
}

/// <summary>
/// The measured answers of one race to the army compositions of another (ai.json, "counters"; written by the
/// auto-battle tool from rounds between fixed build orders). A composition is a short rotation of military
/// buildings, e.g. Barracks + Archery Range + Archery Range.
/// </summary>
internal sealed class AiCounterTable
{
    /// <summary>Shares of a rotation are kept in 60ths so that rotations of one to six buildings compare without fractions.</summary>
    public const int ShareUnit = 60;
    public const int MaxRotation = 6;

    internal sealed class Row
    {
        /// <summary>The enemy's rotation: building types and their share of it in 60ths.</summary>
        public (BuildingDef Building, int Share)[] Enemy = Array.Empty<(BuildingDef, int)>();
        public (BuildingDef Building, int Share)[] Build = Array.Empty<(BuildingDef, int)>();
    }

    public string RaceId { get; init; } = "";
    public string AgainstId { get; init; } = "";
    /// <summary>What to build while the enemy has shown nothing.</summary>
    public (BuildingDef Building, int Share)[] Default { get; init; } = Array.Empty<(BuildingDef, int)>();
    public IReadOnlyList<Row> Rows { get; init; } = Array.Empty<Row>();

    /// <summary>
    /// The answer to the row that is closest to the enemy's army. <paramref name="enemyWeight"/> holds a weight
    /// per building type (indexed by <see cref="BuildingDef.Index"/>), <paramref name="total"/> their sum.
    /// </summary>
    public (BuildingDef Building, int Share)[] Answer(int[] enemyWeight, long total)
    {
        if (total <= 0 || Rows.Count == 0) return Default;
        Row? best = null;
        long bestDistance = long.MaxValue;
        foreach (var row in Rows)
        {
            // Sum over all types of |weight share - row share|, scaled by total * ShareUnit. Types outside the
            // row add their whole weight.
            long distance = total * ShareUnit;
            foreach (var (building, share) in row.Enemy)
            {
                long weight = (long)enemyWeight[building.Index] * ShareUnit;
                distance += Math.Abs(weight - share * total) - weight;
            }
            if (distance >= bestDistance) continue;
            bestDistance = distance;
            best = row;
        }
        return best!.Build;
    }
}
