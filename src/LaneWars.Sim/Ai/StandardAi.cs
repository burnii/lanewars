namespace LaneWars.Sim;

/// <summary>
/// The built-in AI. It reads only what a human player can see (the public match state), has the same gold and
/// obeys the same rules on every difficulty; the levels differ in how often it acts, how many mistakes it makes
/// and which parts of the game it uses (see ai.json).
///
/// Every few seconds it lists what it could do next (military buildings, income buildings up to a share of its
/// spending, the supply chain, the special resource and its upgrades), picks the best option it can pay for
/// within its saving horizon, and waits if it cannot pay yet.
///
/// For its army it looks at what the enemy has on the field and is producing, finds the closest enemy
/// composition in the measured answer table (ai.json, "counters") and builds toward the rotation that did best
/// against it in real rounds. That answer already contains cost, spawn times, abilities and the combat matrix,
/// because it was played out and not estimated.
/// </summary>
internal sealed class StandardAi : IAiController
{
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
    private readonly AiScoresDef _scores;
    private readonly AiRulesDef _rules;
    private readonly AiOpeningDef? _forcedOpening;
    private readonly SimRng _rng;
    /// <summary>Cap on the work of one Last Resort decision; not a balance value.</summary>
    private const int MaxLastResortCentres = 32;

    private readonly List<Option> _options = new();
    private readonly List<Unit> _intruders = new();
    private readonly List<BuildingDef> _opening = new();
    private readonly List<BuildingDef> _chain = new();
    private readonly int[] _myCount;
    private readonly int[] _enemyWeight;
    private int _openingIndex;
    private int _nextThink;
    /// <summary>Whether the next military building comes from the answer table; decided once per purchase.</summary>
    private bool? _usesTable;

    // Survey results of the current decision.
    private int _military;
    private int _economy;
    private int _enemyEconomy;
    private int _producers;
    private int _enemySpawners;
    private long _enemyTotal;
    private bool _threat;

    public StandardAi(GameData data, AiDifficultyDef difficulty, ulong seed, AiOpeningDef? forcedOpening)
    {
        _data = data;
        _difficulty = difficulty;
        _scores = data.Ai.Scores;
        _rules = data.Ai.Rules;
        _forcedOpening = forcedOpening;
        _rng = new SimRng(seed);
        _myCount = new int[data.Buildings.Count];
        _enemyWeight = new int[data.Buildings.Count];
    }

    public void OnRoundStarted(Match match, int player)
    {
        _opening.Clear();
        _openingIndex = 0;
        _usesTable = null;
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
        if (_difficulty.UsesLastResort) ConsiderLastResort(match, player, commands);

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
        int horizonTicks = _difficulty.SaveHorizonTicks;
        if (_threat) horizonTicks = horizonTicks * _rules.ThreatSaveHorizonPct / 100;
        if (me.Race.Growth != null) horizonTicks = horizonTicks * _rules.GrowthSaveHorizonPct / 100;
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

    /// <summary>
    /// Calls the Last Resort on the spot inside the own base where one strike destroys the most valuable crowd of
    /// enemy units, if that crowd is big enough. The cooldown keeps it from spending both charges on one attack,
    /// and the last charge waits for a bigger catch unless the castle is already in danger.
    /// </summary>
    private void ConsiderLastResort(Match match, int player, List<Command> commands)
    {
        var me = match.Players[player];
        if (me.LastResortCharges <= 0 || me.LastResortCooldownTicks > 0 || me.PendingLastResort != null) return;
        var map = _data.Map;
        _intruders.Clear();
        foreach (var u in match.Units)
            if (u.Player != player && map.IsInZone(player, u.X)) _intruders.Add(u);
        if (_intruders.Count == 0) return;

        long needed = _rules.LastResortMinBounty;
        bool castleInDanger = (long)me.Castle.Hp * 100 < (long)me.Castle.MaxHp * _rules.LastResortCastlePct;
        if (castleInDanger) needed /= 2;
        else if (me.LastResortCharges == 1) needed = needed * _rules.LastResortLastChargePct / 100;

        long radius = map.LastResort.RadiusMm;
        long best = 0;
        Unit? centre = null;
        // Every intruder is a candidate centre; with very many of them, every n-th is enough.
        int stride = 1 + _intruders.Count / MaxLastResortCentres;
        for (int i = 0; i < _intruders.Count; i += stride)
        {
            var c = _intruders[i];
            long value = 0;
            foreach (var u in _intruders)
            {
                long reach = radius + u.Radius;
                if (IntMath.DistSq(u.X, u.Y, c.X, c.Y) <= reach * reach) value += u.Def.Bounty;
            }
            if (value <= best) continue;
            best = value;
            centre = c;
        }
        if (centre == null || best < needed) return;
        if (match.CanUseLastResort(player, centre.X, centre.Y) != CommandResult.Ok) return;
        commands.Add(new UseLastResortCommand(player, centre.X, centre.Y));
    }

    private bool Execute(Match match, int player, in Option option, List<Command> commands)
    {
        if (option.Upgrade != null)
        {
            if (match.CanUpgrade(player, option.UpgradeBuildingId, option.Upgrade.Id) != CommandResult.Ok) return false;
            commands.Add(new UpgradeBuildingCommand(player, option.UpgradeBuildingId, option.Upgrade.Id));
            return true;
        }
        if (!TryPlace(match, player, option.Building!, commands)) return false;
        if (option.IsMilitary) _usesTable = null;
        return true;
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
        _enemyEconomy = 0;
        _producers = 0;
        _enemySpawners = 0;
        _enemyTotal = 0;

        foreach (var b in match.Buildings)
        {
            if (b.Player == player)
            {
                _myCount[b.Def.Index]++;
                if (b.Def.Spawns != null) _military++;
                if (IsProducer(b.Def)) _producers++;
                else if (b.Def.Category == BuildingCategory.Economy) _economy++;
            }
            else if (b.Def.Spawns != null)
            {
                // What the enemy is producing: every spawner, finished or not.
                _enemySpawners++;
                _enemyWeight[b.Def.Index] += _rules.SpawnerWeight;
                _enemyTotal += _rules.SpawnerWeight;
            }
            else if (b.Def.Category == BuildingCategory.Economy && !IsProducer(b.Def))
            {
                _enemyEconomy++;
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
            // What the enemy has on the field, counted under the building type that makes it.
            if (u.Def.SpawnedBy != null)
            {
                _enemyWeight[u.Def.SpawnedBy.Index]++;
                _enemyTotal++;
            }
            if (map.IsInZone(player, u.X)) intruders++;
        }

        int cheapest = int.MaxValue;
        foreach (var b in match.Players[player].Race.BuildMenu)
            if (b.Spawns != null && b.GoldCost < cheapest) cheapest = b.GoldCost;
        if (cheapest == int.MaxValue) cheapest = 0;
        _threat = intruders >= _rules.ThreatIntruders
            || enemyValue * 100 > (myValue + (long)_rules.ThreatGraceSpawners * cheapest) * _difficulty.ThreatPct;
    }

    // ---------------------------------------------------------------- options

    private void BuildOptions(Match match, int player)
    {
        _options.Clear();
        var me = match.Players[player];
        var race = me.Race;
        var d = _difficulty;

        _usesTable ??= _rng.Chance(d.CounterPickPct);
        var table = _usesTable.Value ? _data.Ai.FindCounters(race, match.Players[1 - player].Race) : null;
        bool wantsSpecial = table != null ? AddAnswerOptions(me, table) : AddVarietyOptions(me);

        if (_threat) return;

        AddEconomyOption(match, player);

        if (d.UsesSupplyChain && _military >= d.SupplyChainAtMilitary) AddSupplyChainOptions(match, player);

        if (d.UsesSpecialResource)
        {
            // The special resource comes after a first army: earlier when the answer to the enemy needs it.
            int producerAt = wantsSpecial ? d.ProducerAtMilitary / 2 : d.ProducerAtMilitary;
            if (_producers == 0 && _military >= producerAt)
            {
                foreach (var b in race.BuildMenu)
                    if (IsProducer(b)) Add(b, _scores.Producer, me, false);
            }
        }
        // Special resource the answer needs for a building is not spent on upgrades.
        if (d.UsesUpgrades && !wantsSpecial) AddTrackOptions(match, player);
    }

    /// <summary>
    /// The buildings of the measured answer to the enemy's army. The type that is furthest behind its share of
    /// the answer scores highest, so the AI ends up building the rotation in its proportions.
    /// Returns true when the answer asks for a building the player lacks the special resource for.
    /// </summary>
    private bool AddAnswerOptions(PlayerState me, AiCounterTable table)
    {
        // One or two enemy buildings say little about the army to come: until more show, build the rotation that
        // does best against everything.
        var answer = _enemySpawners < _rules.CounterAtEnemySpawners ? table.Default : table.Answer(_enemyWeight, _enemyTotal);
        int owned = 0;
        foreach (var (building, _) in answer) owned += _myCount[building.Index];

        bool wantsSpecial = false;
        foreach (var (building, share) in answer)
        {
            if (building.SpecialCost > 0)
            {
                if (!_difficulty.UsesSpecialResource) continue;
                if (me.Special < building.SpecialCost)
                {
                    wantsSpecial = true;
                    continue;
                }
            }
            // Share it should have of the next building minus the share it has, in percent.
            int behindPct = (share * (owned + 1) - _myCount[building.Index] * AiCounterTable.ShareUnit) * 100 / (AiCounterTable.ShareUnit * (owned + 1));
            Add(building, _scores.Military * (100 + behindPct) / 100, me, true);
        }
        return wantsSpecial;
    }

    /// <summary>Without the answer table: any military building, the fewer the AI has of a type the better.</summary>
    private bool AddVarietyOptions(PlayerState me)
    {
        foreach (var b in me.Race.BuildMenu)
        {
            if (b.Spawns == null) continue;
            if (b.SpecialCost > 0 && (!_difficulty.UsesSpecialResource || me.Special < b.SpecialCost)) continue;
            int sharePct = _myCount[b.Index] * 100 / (_military + 1);
            int score = _scores.Military * (100 - sharePct * _difficulty.DiversityPct / 100) / 100;
            Add(b, score * _rng.Range(95, 105) / 100, me, true);
        }
        return false;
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
            if (b.Category == BuildingCategory.Economy && !IsProducer(b)) spentOnEconomy += me.Stats.GetGoldSpent(b);

        bool behindEnemy = d.FollowsEnemyEconomy && _economy < _enemyEconomy;
        BuildingDef? bestBuilding = null;
        UpgradeDef? bestUpgrade = null;
        int bestAt = 0;
        long bestCost = 0, bestGain = 0;
        void Consider(int cost, int gain, BuildingDef? building, UpgradeDef? upgrade, int at)
        {
            if (gain <= 0) return;
            if (!behindEnemy && (spentOnEconomy + cost) * 100 > (spent + cost) * d.EconomySharePct) return;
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
                if (b.Category == BuildingCategory.Economy && !IsProducer(b)) Consider(me.GetGoldCost(b), b.Income, b, null, 0);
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

        if (bestBuilding != null) Add(bestBuilding, _scores.Economy, me, false);
        else if (bestUpgrade != null) Add(bestUpgrade, bestAt, _scores.Morph, bestUpgrade.GoldCost, bestUpgrade.SpecialCost);
    }

    /// <summary>
    /// A building whose job is to make the special resource (Quarry). Buildings that drip it on the side once
    /// they are mature (every Verdant building) are not producers.
    /// </summary>
    private static bool IsProducer(BuildingDef building) => building.Produces is { RequiresMature: false };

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

    private void Add(UpgradeDef upgrade, int buildingId, int score, int gold, int special)
    {
        _options.Add(new Option
        {
            Upgrade = upgrade,
            UpgradeBuildingId = buildingId,
            Score = score,
            Gold = gold,
            Special = special,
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
                    Add(link, _scores.SupplyChain, me, false);
                    break;
                }
                continue;
            }

            // The chain works: a further aura building pays off once enough spawners stand outside every aura.
            int uncovered = 0;
            foreach (var b in match.Buildings)
                if (b.Player == player && b.Def.Spawns != null && b.IsComplete && !b.IsBoosted) uncovered++;
            if (uncovered >= _rules.ExtraAuraAtUncovered && _myCount[auraDef.Index] < _rules.MaxAuraBuildings) Add(auraDef, _scores.ExtraAura, me, false);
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

    /// <summary>
    /// Upgrades belong to single buildings, so the question is asked per building: is the next level of one of
    /// its tracks a better buy than another building? A level is worth the share it adds to what the building
    /// puts out, times the building's price; it is wanted when that reaches the configured share of its own
    /// price. Only the best level on offer becomes an option. An upgrade that makes the castle tougher is
    /// bought once the castle is under real pressure.
    /// </summary>
    private void AddTrackOptions(Match match, int player)
    {
        var me = match.Players[player];
        UpgradeDef? best = null;
        int bestAt = 0, bestGold = 0, bestSpecial = 0;
        long bestReturn = 0;
        bool castleDamaged = (long)me.Castle.Hp * 100 < (long)me.Castle.MaxHp * _rules.CastleDamagedPct;
        foreach (var b in match.Buildings)
        {
            if (b.Player != player || !b.IsComplete || b.ActiveUpgrade != null) continue;
            foreach (var upgrade in b.Def.Upgrades)
            {
                if (upgrade.Kind != UpgradeKind.Track) continue;
                var offer = match.GetUpgradeOffer(player, b.Id, upgrade);
                if (offer.Level >= offer.MaxLevel || offer.SpecialCost > me.Special || offer.GoldCost <= 0) continue;

                long gain = 0;
                bool defensive = false;
                foreach (var effect in upgrade.Effects)
                {
                    if (effect.SpawnedUnits || effect.Stat == UpgradeStat.SpawnSpeedPct) gain += Math.Abs(effect.Value);
                    else defensive = true;
                }
                long returnPct;
                if (gain > 0) returnPct = gain * b.PlacedAs.GoldCost * 100 / ((long)offer.GoldCost * 100);
                else if (defensive && castleDamaged) returnPct = _rules.UpgradeMinReturnPct;
                else continue;
                if (returnPct < _rules.UpgradeMinReturnPct || returnPct <= bestReturn) continue;
                best = upgrade;
                bestAt = b.Id;
                bestGold = offer.GoldCost;
                bestSpecial = offer.SpecialCost;
                bestReturn = returnPct;
            }
        }
        if (best != null) Add(best, bestAt, _scores.Upgrade + _rng.Next(10), bestGold, bestSpecial);
    }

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
                int score = -Math.Abs(2 * cx + def.FootprintW - (2 * targetColumn + 1)) * ai.ColumnWeight + _rng.Next(ai.PlacementJitter);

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
                        score += ai.SupplierScore;

                    // Spawners want to stand in an aura; an aura building wants to cover spawners.
                    if (def.Spawns != null && b.Def.Aura != null && distSq <= (long)b.Def.Aura.RadiusMm * b.Def.Aura.RadiusMm)
                        score += ai.InAuraScore;
                    if (def.Aura != null && b.Def.Spawns != null && distSq <= (long)def.Aura.RadiusMm * def.Aura.RadiusMm)
                        covered++;
                }
                if (!supplied) continue;
                score += covered * ai.CoversSpawnerScore;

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
