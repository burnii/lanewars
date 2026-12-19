namespace LaneWars.Sim;

/// <summary>Tuning of one AI difficulty level (ai.json). The values only steer decisions; no level gets extra gold or information.</summary>
public sealed class AiDifficultyDef
{
    public string Id { get; private init; } = "";
    public string Name { get; private init; } = "";

    /// <summary>Ticks between two decisions.</summary>
    internal int ThinkTicks { get; private init; }
    /// <summary>Chance to skip a decision altogether.</summary>
    internal int IdlePct { get; private init; }
    /// <summary>Chance to pick any possible option instead of the best one.</summary>
    internal int MistakePct { get; private init; }
    /// <summary>How strongly the combat matrix against the enemy's army steers the choice of military buildings (0 = ignore).</summary>
    internal int CounterPickPct { get; private init; }
    /// <summary>How strongly a building type the AI already owns many of is marked down.</summary>
    internal int DiversityPct { get; private init; }
    /// <summary>Score bonus per tier above 1.</summary>
    internal int TierBonusPct { get; private init; }
    /// <summary>Share of all gold spent that should go into income buildings.</summary>
    internal int EconomySharePct { get; private init; }
    internal int MaxEconomyBuildings { get; private init; }
    /// <summary>Round time after which the AI stops buying income buildings; they would not pay for themselves any more.</summary>
    internal int EconomyUntilTicks { get; private init; }
    /// <summary>Share of its spawners the AI wants to be healer buildings. 0 = never builds them on purpose.</summary>
    internal int HealerSharePct { get; private init; }
    /// <summary>How long the AI is willing to save for the best option before settling for a cheaper one.</summary>
    internal int SaveHorizonTicks { get; private init; }
    /// <summary>
    /// How much an option loses of its score for every gold tick the AI would have to wait for it, in percent.
    /// Makes the AI buy what it can afford while its income is small and save for better things once it is rich.
    /// </summary>
    internal int ImpatiencePct { get; private init; }
    /// <summary>Enemy army value in percent of the own army at which the AI drops everything but military.</summary>
    internal int ThreatPct { get; private init; }
    internal bool UsesSupplyChain { get; private init; }
    internal int SupplyChainAtMilitary { get; private init; }
    internal bool UsesSpecialResource { get; private init; }
    internal int ProducerAtMilitary { get; private init; }
    internal bool UsesUpgrades { get; private init; }
    internal bool UsesMorphs { get; private init; }
    internal IReadOnlyList<(string Id, int Weight)> Openings { get; private init; } = Array.Empty<(string, int)>();

    internal static AiDifficultyDef Read(JObj o, string id, IReadOnlyList<(string, int)> openings) => new()
    {
        Id = id,
        Name = o.Str("name"),
        ThinkTicks = o.Ticks("thinkIntervalMs", 1),
        IdlePct = o.Int("idlePct", 0, 95),
        MistakePct = o.Int("mistakePct", 0, 100),
        CounterPickPct = o.Int("counterPickPct", 0, 100),
        DiversityPct = o.Int("diversityPct", 0, 100),
        TierBonusPct = o.Int("tierBonusPct", 0, 200),
        EconomySharePct = o.Int("economySharePct", 0, 100),
        MaxEconomyBuildings = o.Int("maxEconomyBuildings", 0),
        EconomyUntilTicks = o.Ticks("economyUntilMs"),
        HealerSharePct = o.Int("healerSharePct", 0, 100),
        SaveHorizonTicks = o.Ticks("saveHorizonMs"),
        ImpatiencePct = o.Int("impatiencePct", 0, 1000),
        ThreatPct = o.Int("threatPct", 100, 1000),
        UsesSupplyChain = o.BoolOr("usesSupplyChain", false),
        SupplyChainAtMilitary = o.IntOr("supplyChainAtMilitary", 3, 0),
        UsesSpecialResource = o.BoolOr("usesSpecialResource", false),
        ProducerAtMilitary = o.IntOr("producerAtMilitary", 5, 0),
        UsesUpgrades = o.BoolOr("usesUpgrades", false),
        UsesMorphs = o.BoolOr("usesMorphs", false),
        Openings = openings,
    };
}
