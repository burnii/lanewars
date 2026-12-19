namespace LaneWars.Sim;

/// <summary>
/// The built-in AI. It reads only what a human player can see (the public match state), has the same gold and
/// obeys the same rules on every difficulty; the levels differ in how often it acts, how many mistakes it makes
/// and which parts of the game it uses (see ai.json).
///
/// Every few seconds it lists what it could do next (military buildings scored with the combat matrix against
/// the enemy's army, income buildings up to a share of its spending, the supply chain, the special resource and
/// its upgrades), picks the best option it can pay for within its saving horizon, and waits if it cannot pay yet.
/// </summary>
internal sealed class StandardAi : IAiController
{
    private const int ScoreEconomy = 300;
    private const int ScoreMorph = 280;
    private const int ScoreSupplyChain = 260;
    private const int ScoreProducer = 240;
    private const int ScoreTier3 = 220;
    private const int ScoreUpgrade = 200;
    private const int ScoreExtraAura = 120;
    private const int ScoreHealer = 180;
    /// <summary>An enemy spawner counts like this many of its units when the AI judges the enemy's army.</summary>
    private const int SpawnerWeight = 3;

    private struct Option
    {
        public BuildingDef? Building;
        public UpgradeDef? Upgrade;
        public int UpgradeBuildingId;
        public int Score;
        public int Gold;
        public int Special;
        public bool IsMilitary;
    }

    private readonly GameData _data;
    private readonly AiDifficultyDef _difficulty;
    private readonly AiOpeningDef? _forcedOpening;
    private readonly SimRng _rng;
    private readonly List<Option> _options = new();
    private readonly List<BuildingDef> _opening = new();
    private readonly List<BuildingDef> _chain = new();
    private readonly int[] _myCount;
    private readonly int[] _enemyWeight;
    private int _openingIndex;
    private int _nextThink;

    // Survey results of the current decision.
    private int _military;
    private int _economy;
    private int _producers;
    private int _tier3;
    private bool _threat;

    public StandardAi(GameData data, AiDifficultyDef difficulty, ulong seed, AiOpeningDef? forcedOpening)
    {
        _data = data;
        _difficulty = difficulty;
        _forcedOpening = forcedOpening;
        _rng = new SimRng(seed);
        _myCount = new int[data.Buildings.Count];
        _enemyWeight = new int[data.Units.Count];
    }

    public void OnRoundStarted(Match match, int player)
    {
        _opening.Clear();
        _openingIndex = 0;
        var opening = _forcedOpening ?? PickOpening(match.Players[player].Race);
        if (opening != null) _opening.AddRange(opening.Build);
        _nextThink = 1 + _rng.Next(_difficulty.ThinkTicks);
    }

    private AiOpeningDef? PickOpening(RaceDef race)
    {
        int total = 0;
        foreach (var (id, weight) in _difficulty.Openings)
            if (_data.Ai.FindOpening(id)?.RaceId == race.Id) total += weight;
        if (total <= 0) return null;
        int roll = _rng.Next(total);
        foreach (var (id, weight) in _difficulty.Openings)
        {
            var opening = _data.Ai.FindOpening(id);
            if (opening == null || opening.RaceId != race.Id) continue;
            if (roll < weight) return opening;
            roll -= weight;
        }
        return null;
    }

    public void Think(Match match, int player, List<Command> commands)
    {
        if (match.RoundTick < _nextThink) return;
        _nextThink = match.RoundTick + _difficulty.ThinkTicks;
        if (_rng.Chance(_difficulty.IdlePct)) return;

        var me = match.Players[player];

        // The opening is a fixed build order: save for the next entry, place it, move on.
        while (_openingIndex < _opening.Count)
        {
            var next = _opening[_openingIndex];
            if (me.Gold < me.GetGoldCost(next) || me.Special < next.SpecialCost) return;
            _openingIndex++;
            if (TryPlace(match, player, next, commands)) return;
        }

        Survey(match, player);
        BuildOptions(match, player);
        if (_options.Count == 0) return;

        if (_rng.Chance(_difficulty.MistakePct))
        {
            // A mistake: anything it can pay for right now, good or not.
            int start = _rng.Next(_options.Count);
            for (int k = 0; k < _options.Count; k++)
            {
                var option = _options[(start + k) % _options.Count];
                if (option.Gold > me.Gold || option.Special > me.Special) continue;
                if (Execute(match, player, option, commands)) return;
            }
            return;
        }

        // Under attack it still saves for a counter, but not for long.
        int horizonTicks = _threat ? _difficulty.SaveHorizonTicks / 3 : _difficulty.SaveHorizonTicks;
        int horizonGold = (int)((long)me.Income * horizonTicks / _data.Economy.GoldTickInterval);
        int budget = me.Gold + horizonGold;
        while (_options.Count > 0)
        {
            int best = -1;
            int bestScore = 0;
            for (int i = 0; i < _options.Count; i++)
            {
                var option = _options[i];
                if (option.Gold > budget || option.Special > me.Special) continue;
                int score = option.Score;
                if (option.Gold > me.Gold)
                {
                    // Waiting costs tempo: the longer the wait, the less the option is worth.
                    long waitTicks = (long)(option.Gold - me.Gold) * _data.Economy.GoldTickInterval / Math.Max(1, me.Income);
                    score = (int)(score * 100L / (100 + waitTicks * _difficulty.ImpatiencePct / _data.Economy.GoldTickInterval));
                }
                if (best >= 0 && score <= bestScore) continue;
                best = i;
                bestScore = score;
            }
            if (best < 0) return;
            var chosen = _options[best];
            if (chosen.Gold > me.Gold) return; // worth waiting for
            if (Execute(match, player, chosen, commands)) return;
            _options.RemoveAt(best); // no room for it: try the next best
        }
    }

    private bool Execute(Match match, int player, in Option option, List<Command> commands)
    {
        if (option.Upgrade != null)
        {
            if (match.CanUpgrade(player, option.UpgradeBuildingId, option.Upgrade.Id) != CommandResult.Ok) return false;
            commands.Add(new UpgradeBuildingCommand(player, option.UpgradeBuildingId, option.Upgrade.Id));
            return true;
        }
        return TryPlace(match, player, option.Building!, commands);
    }

    // ---------------------------------------------------------------- looking at the battlefield

    private static int ValueOf(UnitDef unit) => unit.SpawnedBy?.GoldCost ?? 100;

    private void Survey(Match match, int player)
    {
        var map = _data.Map;
        Array.Clear(_myCount);
        Array.Clear(_enemyWeight);
        _military = 0;
        _economy = 0;
        _producers = 0;
        _tier3 = 0;

        foreach (var b in match.Buildings)
        {
            if (b.Player == player)
            {
                _myCount[b.Def.Index]++;
                if (b.Def.Spawns != null)
                {
                    _military++;
                    if (b.Def.SpecialCost > 0) _tier3++;
                }
                if (b.Def.Produces != null) _producers++;
                else if (b.Def.Category == BuildingCategory.Economy) _economy++;
            }
            else if (b.Def.Spawns != null)
            {
                _enemyWeight[b.Def.Spawns.Index] += SpawnerWeight;
            }
        }

        long myValue = 0, enemyValue = 0;
        int intruders = 0;
        foreach (var u in match.Units)
        {
            if (u.Player == player)
            {
                myValue += ValueOf(u.Def);
                continue;
            }
            enemyValue += ValueOf(u.Def);
            _enemyWeight[u.Def.Index]++;
            if (map.IsInZone(player, u.X)) intruders++;
        }

        int cheapest = int.MaxValue;
        foreach (var b in match.Players[player].Race.BuildMenu)
            if (b.Spawns != null && b.GoldCost < cheapest) cheapest = b.GoldCost;
        if (cheapest == int.MaxValue) cheapest = 0;
        _threat = intruders >= 3 || enemyValue * 100 > (myValue + 2L * cheapest) * _difficulty.ThreatPct;
    }

    /// <summary>
    /// How well a unit does against what the enemy fields, in percent: its damage into their armor divided by
    /// their damage into its armor, both from the combat matrix and weighted by the enemy's army.
    /// </summary>
    private int Matchup(UnitDef unit)
    {
        var attack = unit.Attack;
        if (attack == null || attack.PrefersBuildings) return 100;
        var combat = _data.Combat;
        long offense = 0, defense = 0, weight = 0;
        foreach (var enemy in _data.Units)
        {
            int w = _enemyWeight[enemy.Index];
            if (w == 0) continue;
            weight += w;
            offense += (long)w * combat.DamagePct(attack.AttackType, enemy.ArmorType);
            defense += (long)w * (enemy.Attack == null ? 100 : combat.DamagePct(enemy.Attack.AttackType, unit.ArmorType));
        }
        if (weight == 0 || defense == 0) return 100;
        int value = (int)(offense * 100 / defense);
        return 100 + (value - 100) * _difficulty.CounterPickPct / 100;
    }

    // ---------------------------------------------------------------- options

    private void BuildOptions(Match match, int player)
    {
        _options.Clear();
        var me = match.Players[player];
        var race = me.Race;
        var d = _difficulty;

        // Military buildings.
        foreach (var b in race.BuildMenu)
        {
            if (b.Spawns == null) continue;
            if (b.SpecialCost > 0)
            {
                if (!d.UsesSpecialResource || me.Special < b.SpecialCost) continue;
                // Turn the special resource into top-tier buildings first; upgrades come after.
                if (_tier3 < 1 + _military / 6)
                {
                    Add(b, ScoreTier3, me, true);
                    continue;
                }
            }
            int sharePct = _myCount[b.Index] * 100 / (_military + 1);
            if (IsHealer(b.Spawns))
            {
                // Healers do not win fights on their own: keep them at a fixed share of the army instead of
                // scoring their (weak) attack with the combat matrix.
                if (d.HealerSharePct == 0 || _military < 3 || sharePct >= d.HealerSharePct) continue;
                Add(b, ScoreHealer + _rng.Next(10), me, true);
                continue;
            }
            int score = Matchup(b.Spawns);
            score = score * (100 - sharePct * d.DiversityPct / 100) / 100;
            score = score * (100 + d.TierBonusPct * (b.Tier - 1)) / 100;
            score = score * _rng.Range(95, 105) / 100;
            Add(b, score, me, true);
        }
        if (_threat) return;

        AddEconomyOption(match, player);

        if (d.UsesSupplyChain && _military >= d.SupplyChainAtMilitary) AddSupplyChainOptions(match, player);

        if (d.UsesSpecialResource)
        {
            if (_producers == 0 && _military >= d.ProducerAtMilitary)
            {
                foreach (var b in race.BuildMenu)
                    if (b.Produces != null) Add(b, ScoreProducer, me, false);
            }
            if (d.UsesUpgrades && _producers > 0) AddResearchOptions(match, player);
        }
    }

    /// <summary>
    /// Income buildings pay for themselves slowly, so the AI only buys them early in a round and only up to a
    /// share of everything it has spent. Of a new building and an upgrade it takes whichever costs less gold
    /// per point of income.
    /// </summary>
    private void AddEconomyOption(Match match, int player)
    {
        var me = match.Players[player];
        var d = _difficulty;
        if (match.RoundTick > d.EconomyUntilTicks) return;

        long spent = me.Stats.GoldSpent;
        long spentOnEconomy = 0;
        foreach (var b in me.Race.Buildings)
            if (b.Category == BuildingCategory.Economy && b.Produces == null) spentOnEconomy += me.Stats.GetGoldSpent(b);

        BuildingDef? bestBuilding = null;
        UpgradeDef? bestUpgrade = null;
        int bestAt = 0;
        long bestCost = 0, bestGain = 0;
        void Consider(int cost, int gain, BuildingDef? building, UpgradeDef? upgrade, int at)
        {
            if (gain <= 0) return;
            if ((spentOnEconomy + cost) * 100 > (spent + cost) * d.EconomySharePct) return;
            // cost / gain < bestCost / bestGain, without dividing
            if (bestGain != 0 && (long)cost * bestGain >= bestCost * gain) return;
            bestCost = cost;
            bestGain = gain;
            bestBuilding = building;
            bestUpgrade = upgrade;
            bestAt = at;
        }

        if (_economy < d.MaxEconomyBuildings)
        {
            foreach (var b in me.Race.BuildMenu)
                if (b.Category == BuildingCategory.Economy && b.Produces == null) Consider(me.GetGoldCost(b), b.Income, b, null, 0);
        }
        if (d.UsesMorphs)
        {
            foreach (var upgrade in me.Race.Upgrades)
            {
                if (upgrade.Kind != UpgradeKind.Morph || upgrade.MorphTo == null) continue;
                int at = FindUpgradeBuilding(match, player, upgrade);
                if (at != 0) Consider(upgrade.GoldCost, upgrade.MorphTo.Income - upgrade.At.Income, null, upgrade, at);
            }
        }

        if (bestBuilding != null) Add(bestBuilding, ScoreEconomy, me, false);
        else if (bestUpgrade != null) Add(bestUpgrade, bestAt, ScoreMorph);
    }

    private static bool IsHealer(UnitDef unit)
    {
        foreach (var ability in unit.Abilities)
            if (ability is HealAbility) return true;
        return false;
    }

    private void Add(BuildingDef building, int score, PlayerState me, bool military)
    {
        _options.Add(new Option
        {
            Building = building,
            Score = score,
            Gold = me.GetGoldCost(building),
            Special = building.SpecialCost,
            IsMilitary = military,
        });
    }

    private void Add(UpgradeDef upgrade, int buildingId, int score)
    {
        _options.Add(new Option
        {
            Upgrade = upgrade,
            UpgradeBuildingId = buildingId,
            Score = score,
            Gold = upgrade.GoldCost,
            Special = upgrade.SpecialCost,
        });
    }

    /// <summary>Id of a finished, idle building of the player that offers the upgrade, 0 if there is none.</summary>
    private static int FindUpgradeBuilding(Match match, int player, UpgradeDef upgrade)
    {
        foreach (var b in match.Buildings)
        {
            if (b.Player != player || !b.IsComplete || b.ActiveUpgrade != null) continue;
            if (ReferenceEquals(b.Def, upgrade.At)) return b.Id;
        }
        return 0;
    }

    private void AddSupplyChainOptions(Match match, int player)
    {
        var me = match.Players[player];
        foreach (var auraDef in me.Race.BuildMenu)
        {
            if (auraDef.Aura == null) continue;

            // The chain from its first link to the aura building, e.g. Farm, Mill, Bakery.
            _chain.Clear();
            for (BuildingDef? link = auraDef; link != null; link = link.Link?.Requires) _chain.Insert(0, link);

            bool working = false;
            foreach (var b in match.Buildings)
                if (b.Player == player && ReferenceEquals(b.Def, auraDef) && b.IsWorking) working = true;

            if (!working)
            {
                // Build (or rebuild) the first link that is missing. A link counts when one of its buildings stands
                // in range of a counting building of the link before it, finished or not.
                foreach (var link in _chain)
                {
                    if (HasUsable(match, player, link)) continue;
                    Add(link, ScoreSupplyChain, me, false);
                    break;
                }
                continue;
            }

            // The chain works: a further aura building pays off once enough spawners stand outside every aura.
            int uncovered = 0;
            foreach (var b in match.Buildings)
                if (b.Player == player && b.Def.Spawns != null && b.IsComplete && !b.IsBoosted) uncovered++;
            if (uncovered >= 3 && _myCount[auraDef.Index] < 3) Add(auraDef, ScoreExtraAura, me, false);
        }
    }

    private static bool HasUsable(Match match, int player, BuildingDef def)
    {
        foreach (var b in match.Buildings)
            if (b.Player == player && ReferenceEquals(b.Def, def) && IsUsable(match, player, b, 0)) return true;
        return false;
    }

    private static bool IsUsable(Match match, int player, Building b, int depth)
    {
        var link = b.Def.Link;
        if (link == null || depth > 8) return true;
        long rangeSq = (long)link.RangeMm * link.RangeMm;
        foreach (var s in match.Buildings)
        {
            if (s.Player != player || !ReferenceEquals(s.Def, link.Requires)) continue;
            if (IntMath.DistSq(s.X, s.Y, b.X, b.Y) > rangeSq) continue;
            if (IsUsable(match, player, s, depth + 1)) return true;
        }
        return false;
    }

    private void AddResearchOptions(Match match, int player)
    {
        var me = match.Players[player];
        foreach (var upgrade in me.Race.Upgrades)
        {
            if (upgrade.Kind != UpgradeKind.Research) continue;
            if (me.GetUpgradeLevel(upgrade) >= upgrade.MaxLevel || me.Special < upgrade.SpecialCost) continue;
            int at = FindUpgradeBuilding(match, player, upgrade);
            if (at == 0 || match.CanUpgrade(player, at, upgrade.Id) is CommandResult.UpgradeInProgress or CommandResult.BuildingBusy) continue;

            // Worth it when the upgrade touches enough of what the AI owns, or when the store is full anyway.
            int relevance = 0;
            foreach (var effect in upgrade.Effects)
            {
                if (effect.Unit?.SpawnedBy != null) relevance += _myCount[effect.Unit.SpawnedBy.Index];
                else if (effect.AllBuildings) relevance += 2;
                else if (effect.Building != null) relevance += effect.Building.Category == BuildingCategory.Castle ? CastleNeed(me) : _myCount[effect.Building.Index];
            }
            bool storeFull = me.SpecialCap > 0 && me.Special >= me.SpecialCap;
            if (relevance < 2 && !storeFull) continue;
            Add(upgrade, at, ScoreUpgrade + relevance * 5 + _rng.Next(10));
        }
    }

    /// <summary>2 once the castle has taken real damage, otherwise 0.</summary>
    private static int CastleNeed(PlayerState me) => me.Castle.Hp * 100 < me.Castle.MaxHp * 80 ? 2 : 0;

    // ---------------------------------------------------------------- placement

    private bool TryPlace(Match match, int player, BuildingDef def, List<Command> commands)
    {
        if (!FindCell(match, player, def, out var cell)) return false;
        if (match.CanPlace(player, def, cell) != CommandResult.Ok) return false;
        commands.Add(new PlaceBuildingCommand(player, def.Id, cell));
        return true;
    }

    /// <summary>
    /// Picks a cell: income buildings at the back, the supply chain in the middle, spawners toward the front and
    /// inside an aura if there is one. Some rows are kept free as roads so that units can always walk out.
    /// </summary>
    private bool FindCell(Match match, int player, BuildingDef def, out Cell best)
    {
        var map = _data.Map;
        var ai = _data.Ai;
        best = default;
        int bestScore = int.MinValue;
        int targetColumn = def.Category switch
        {
            BuildingCategory.Military => ai.MilitaryColumn,
            BuildingCategory.Economy => ai.EconomyColumn,
            _ => ai.SupportColumn,
        };

        bool needsSupplier = false;
        if (def.Link != null)
        {
            foreach (var b in match.Buildings)
                if (b.Player == player && ReferenceEquals(b.Def, def.Link.Requires)) needsSupplier = true;
        }

        for (int cy = 0; cy + def.FootprintH <= map.ZoneRows; cy++)
        {
            if (CrossesRoad(cy, def.FootprintH)) continue;
            for (int cx = 0; cx + def.FootprintW <= map.ZoneCols; cx++)
            {
                var cell = new Cell(cx, cy);
                var result = match.CanPlace(player, def, cell);
                if (result != CommandResult.Ok && result != CommandResult.NotEnoughGold && result != CommandResult.NotEnoughSpecialResource) continue;

                int x = map.FootprintCenterX(player, cell, def.FootprintW);
                int y = map.FootprintCenterY(cell, def.FootprintH);
                int score = -Math.Abs(2 * cx + def.FootprintW - (2 * targetColumn + 1)) * 3 + _rng.Next(4);

                bool supplied = !needsSupplier;
                int covered = 0;
                foreach (var b in match.Buildings)
                {
                    if (b.Player != player) continue;
                    long distSq = IntMath.DistSq(b.X, b.Y, x, y);

                    // Next to the building that supplies it, and to buildings it would supply.
                    if (def.Link != null && ReferenceEquals(b.Def, def.Link.Requires) && distSq <= (long)def.Link.RangeMm * def.Link.RangeMm)
                        supplied = true;
                    if (b.Def.Link != null && ReferenceEquals(b.Def.Link.Requires, def) && distSq <= (long)b.Def.Link.RangeMm * b.Def.Link.RangeMm)
                        score += 100;

                    // Spawners want to stand in an aura; an aura building wants to cover spawners.
                    if (def.Spawns != null && b.Def.Aura != null && distSq <= (long)b.Def.Aura.RadiusMm * b.Def.Aura.RadiusMm)
                        score += 40;
                    if (def.Aura != null && b.Def.Spawns != null && distSq <= (long)def.Aura.RadiusMm * def.Aura.RadiusMm)
                        covered++;
                }
                if (!supplied) continue;
                score += covered * 25;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = cell;
                }
            }
        }
        return bestScore != int.MinValue;
    }

    private bool CrossesRoad(int cy, int height)
    {
        foreach (int row in _data.Ai.CorridorRows)
            if (row >= cy && row < cy + height) return true;
        return false;
    }
}
