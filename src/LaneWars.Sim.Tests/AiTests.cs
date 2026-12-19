using LaneWars.Sim;
using static LaneWars.Sim.Tests.MatchExtensions;

namespace LaneWars.Sim.Tests;

public class AiTests
{
    /// <summary>Plays single rounds and collects, per player, the building types placed and upgrades bought.</summary>
    private static (HashSet<string> Placed, HashSet<string> Upgrades, int Wins) PlayRounds(string ai, string opponent, int rounds, ulong firstSeed)
    {
        var placed = new HashSet<string>();
        var upgrades = new HashSet<string>();
        int wins = 0;
        for (int i = 0; i < rounds; i++)
        {
            // Swap sides every round so a side advantage cannot decide the count.
            int side = i % 2;
            var match = NewMatch(seed: firstSeed + (ulong)i, ai0: side == 0 ? ai : opponent, ai1: side == 0 ? opponent : ai, roundsToWin: 1);
            int limit = match.Data.Map.RoundTimeLimitTicks + 10;
            for (int t = 0; t < limit && match.Phase == MatchPhase.Playing; t++)
            {
                match.Step();
                foreach (var e in match.Events.BuildingPlaced) if (e.Player == side) placed.Add(e.Type.Id);
                foreach (var e in match.Events.UpgradeStarted) if (e.Player == side) upgrades.Add(e.Upgrade.Id);
            }
            Assert.Equal(MatchPhase.MatchOver, match.Phase);
            if (match.Winner == side) wins++;
        }
        return (placed, upgrades, wins);
    }

    [Fact]
    public void There_are_three_difficulty_levels()
    {
        var ids = TestData.Real.Ai.Difficulties.Select(d => d.Id).ToList();
        Assert.Equal(new[] { "easy", "medium", "hard" }, ids);
        foreach (var d in TestData.Real.Ai.Difficulties) Assert.False(string.IsNullOrWhiteSpace(d.Name));
    }

    [Theory]
    [InlineData("easy", "highmark")]
    [InlineData("medium", "highmark")]
    [InlineData("hard", "highmark")]
    [InlineData("easy", "verdant")]
    [InlineData("medium", "verdant")]
    [InlineData("hard", "verdant")]
    public void An_ai_only_issues_commands_that_work_and_builds_an_army(string difficulty, string race)
    {
        var match = NewMatch(seed: 31, ai0: difficulty, ai1: difficulty, race0: race, race1: race);
        var map = match.Data.Map;
        int rejected = 0;
        for (int t = 0; t < 6 * 60 * Tps && match.Phase == MatchPhase.Playing; t++)
        {
            match.Step();
            rejected += match.Events.CommandRejected.Count;
            foreach (var e in match.Events.BuildingPlaced)
                Assert.True(map.IsCellInZone(e.Cell, e.Type.FootprintW, e.Type.FootprintH));
            if (match.RoundTick == 90 * Tps)
            {
                foreach (var p in match.Players)
                    Assert.True(match.Buildings.Count(b => b.Player == p.Index && b.Def.Spawns != null) >= 1, $"{difficulty} has no military building after 90 s");
            }
        }
        Assert.Equal(0, rejected);
        Assert.True(match.Players[0].Stats.UnitsSpawned > 10);
        Assert.True(match.Players[1].Stats.UnitsSpawned > 10);
    }

    [Fact]
    public void A_forced_opening_is_built_in_order()
    {
        var data = TestData.Real;
        foreach (var opening in data.Ai.Openings)
        {
            var match = new Match(data, new MatchConfig
            {
                Seed = 4,
                Player0 = new PlayerConfig { RaceId = opening.RaceId, AiDifficultyId = "hard", AiOpeningId = opening.Id },
                Player1 = new PlayerConfig(opening.RaceId),
            });
            var built = new List<string>();
            for (int t = 0; t < 5 * 60 * Tps && built.Count < opening.Build.Count; t++)
            {
                match.Step();
                foreach (var e in match.Events.BuildingPlaced) if (e.Player == 0) built.Add(e.Type.Id);
            }
            Assert.Equal(opening.Build.Select(b => b.Id), built.Take(opening.Build.Count));
        }
    }

    [Fact]
    public void The_openings_cover_army_first_economy_first_and_something_between()
    {
        var data = TestData.Real;
        var army = data.Ai.FindOpening("highmark_army_first")!;
        var economy = data.Ai.FindOpening("highmark_economy_first")!;
        Assert.NotNull(data.Ai.FindOpening("highmark_balanced"));
        Assert.Equal(BuildingCategory.Military, army.Build[0].Category);
        Assert.DoesNotContain(army.Build, b => b.Category == BuildingCategory.Economy);
        Assert.Equal(BuildingCategory.Economy, economy.Build[0].Category);
        // Both can be paid for from the same gold: the comparison is about order, not about amount.
        Assert.InRange(Math.Abs(army.Build.Sum(b => b.GoldCost) - economy.Build.Sum(b => b.GoldCost)), 0, 100);
    }

    [Fact]
    public void The_ai_keeps_the_roads_of_its_base_free()
    {
        var match = NewMatch(seed: 8, ai0: "hard", ai1: "medium");
        var roads = match.Data.Ai.CorridorRows;
        Assert.NotEmpty(roads);
        for (int t = 0; t < 7 * 60 * Tps && match.Phase == MatchPhase.Playing; t++)
        {
            match.Step();
            foreach (var e in match.Events.BuildingPlaced)
            {
                if (e.Type.Category == BuildingCategory.Castle) continue;
                foreach (int row in roads)
                    Assert.False(row >= e.Cell.Y && row < e.Cell.Y + e.Type.FootprintH, $"{e.Type.Id} at {e.Cell} blocks road row {row}");
            }
        }
    }

    [Fact]
    public void The_hard_ai_uses_every_part_of_the_game_the_easy_ai_only_the_basics()
    {
        var data = TestData.Real;
        var hard = data.Ai.FindDifficulty("hard")!;
        var easy = data.Ai.FindDifficulty("easy")!;
        Assert.True(hard.UsesSupplyChain && hard.UsesSpecialResource && hard.UsesUpgrades && hard.UsesMorphs);
        Assert.True(hard.CounterPickPct > 0 && hard.EconomySharePct > 0);
        Assert.False(easy.UsesSupplyChain || easy.UsesSpecialResource || easy.UsesUpgrades);
        Assert.Equal(0, easy.CounterPickPct);

        var (placed, upgrades, _) = PlayRounds("hard", "hard", rounds: 8, firstSeed: 100);
        // Which military buildings it picks depends on the answer table; the rest of the game it must use.
        Assert.True(placed.Count(id => data.GetBuilding(id).Spawns != null) >= 2);
        foreach (string id in new[] { "market", "farm", "mill", "bakery", "quarry" })
            Assert.Contains(id, placed);
        Assert.Contains(upgrades, u => data.GetUpgrade(u).Kind == UpgradeKind.Track); // it develops single buildings
        Assert.True(placed.Contains("siege_workshop") || upgrades.Contains("castle_walls") || data.Upgrades.Any(u => upgrades.Contains(u.Id) && u.Levels[^1].SpecialCost > 0), "Stone has a use");

        var (easyPlaced, easyUpgrades, _) = PlayRounds("easy", "easy", rounds: 4, firstSeed: 200);
        Assert.DoesNotContain("bakery", easyPlaced);
        Assert.DoesNotContain("quarry", easyPlaced);
        Assert.Empty(easyUpgrades);
    }

    [Fact]
    public void No_difficulty_gets_gold_or_income_a_player_would_not_get()
    {
        foreach (var difficulty in TestData.Real.Ai.Difficulties)
        {
            var match = NewMatch(seed: 17, ai0: difficulty.Id, ai1: difficulty.Id, race0: "highmark", race1: "verdant");
            var eco = match.Data.Economy;
            for (int t = 0; t < 6 * 60 * Tps && match.Phase == MatchPhase.Playing; t++)
            {
                match.Step();
                if (t % 10 != 0) continue;
                foreach (var p in match.Players)
                {
                    int income = eco.BaseIncome;
                    foreach (var b in match.Buildings)
                        if (b.Player == p.Index && b.IsComplete) income += b.Def.Income;
                    Assert.Equal(income, p.Income);
                    Assert.Equal(eco.StartingGold + p.Stats.GoldEarned - p.Stats.GoldSpent, p.Gold);
                    // Everything earned is gold ticks at the visible income, or bounties with an event.
                    Assert.True(p.Stats.GoldFromBounties <= p.Stats.GoldEarned);
                    Assert.True(p.Special >= 0);
                }
            }
        }
    }

    /// <summary>
    /// Plays single rounds between two sides, swapping sides every round, and counts the rounds the first one wins.
    /// A side is either a difficulty id or a factory for a controller.
    /// </summary>
    private static int WinsOfFirst(Func<PlayerConfig> first, Func<PlayerConfig> second, int rounds, ulong firstSeed)
    {
        int wins = 0;
        Parallel.For(0, rounds, i =>
        {
            int side = i % 2;
            var match = new Match(TestData.Real, new MatchConfig
            {
                Seed = firstSeed + (ulong)i,
                Player0 = side == 0 ? first() : second(),
                Player1 = side == 0 ? second() : first(),
                RoundsToWin = 1,
            });
            int limit = match.Data.Map.RoundTimeLimitTicks + 10;
            for (int t = 0; t < limit && match.Phase == MatchPhase.Playing; t++) match.Step();
            Assert.Equal(MatchPhase.MatchOver, match.Phase);
            if (match.Winner == side) Interlocked.Increment(ref wins);
        });
        return wins;
    }

    private static Func<PlayerConfig> Ai(string difficulty) => () => new PlayerConfig { RaceId = "highmark", AiDifficultyId = difficulty };

    [Theory]
    [InlineData("hard", "easy")]
    [InlineData("hard", "medium")]
    [InlineData("medium", "easy")]
    public void A_higher_difficulty_wins_most_rounds_against_a_lower_one(string stronger, string weaker)
    {
        const int rounds = 12;
        int wins = WinsOfFirst(Ai(stronger), Ai(weaker), rounds, firstSeed: 300);
        Assert.True(wins > rounds / 2, $"{stronger} won only {wins} of {rounds} rounds against {weaker}");
    }

    /// <summary>
    /// What a new player does after reading the build menu once: a few buildings to start with, then the same
    /// short list over and over, each as soon as the gold is there, in tidy rows. No reaction to the enemy,
    /// no supply chain, no upgrades.
    /// </summary>
    private sealed class BuildOrderPlayer : IAiController
    {
        private readonly string[] _first;
        private readonly string[] _order;
        private int _next;

        public BuildOrderPlayer(string[] first, string[] thenRepeat)
        {
            _first = first;
            _order = thenRepeat;
        }

        public void OnRoundStarted(Match match, int player) => _next = 0;

        public void Think(Match match, int player, List<Command> commands)
        {
            if (match.RoundTick % Tps != 0) return;
            var me = match.Players[player];
            string id = _next < _first.Length ? _first[_next] : _order[(_next - _first.Length) % _order.Length];
            var def = match.Data.GetBuilding(id);
            if (me.Gold < me.GetGoldCost(def)) return;
            var map = match.Data.Map;
            // Columns from the middle of the zone outward, every third row left free as a road.
            for (int k = 0; k < map.ZoneCols; k++)
            {
                int cx = map.ZoneCols / 2 + ((k & 1) == 0 ? k / 2 : -(k + 1) / 2);
                if (cx % def.FootprintW != 0) continue;
                for (int cy = 0; cy + def.FootprintH <= map.ZoneRows; cy += def.FootprintH + 1)
                {
                    var cell = new Cell(cx, cy);
                    if (match.CanPlace(player, def, cell) != CommandResult.Ok) continue;
                    commands.Add(new PlaceBuildingCommand(player, def.Id, cell));
                    _next++;
                    return;
                }
            }
        }
    }

    [Fact]
    public void The_easy_ai_loses_to_a_player_who_repeats_a_simple_build_order()
    {
        const int rounds = 16;
        Func<PlayerConfig> player = () => new PlayerConfig
        {
            RaceId = "highmark",
            Controller = new BuildOrderPlayer(new[] { "market" }, new[] { "barracks", "archery_range", "barracks", "stable" }),
        };
        int wins = WinsOfFirst(player, Ai("easy"), rounds, firstSeed: 400);
        Assert.True(wins > rounds / 2, $"the build order won only {wins} of {rounds} rounds against easy");
    }

    private sealed class CountingController : IAiController
    {
        public int RoundsStarted, Thoughts;
        public readonly List<Command> Orders = new();

        public void OnRoundStarted(Match match, int player) => RoundsStarted++;

        public void Think(Match match, int player, List<Command> commands)
        {
            Thoughts++;
            commands.AddRange(Orders);
            Orders.Clear();
        }
    }

    [Fact]
    public void A_custom_controller_is_asked_every_tick_and_can_only_act_for_its_own_side()
    {
        var controller = new CountingController();
        var match = new Match(TestData.Real, new MatchConfig
        {
            Seed = 1,
            Player0 = new PlayerConfig("highmark"),
            Player1 = new PlayerConfig { RaceId = "highmark", Controller = controller },
        });
        Assert.Equal(1, controller.RoundsStarted);
        controller.Orders.Add(new PlaceBuildingCommand(1, "barracks", new Cell(8, 0)));
        controller.Orders.Add(new PlaceBuildingCommand(0, "archery_range", new Cell(8, 0))); // not its side
        match.Run(10);
        Assert.Equal(10, controller.Thoughts);
        Assert.Equal(1, match.Buildings.Count(b => b.Player == 1 && b.Def.Id == "barracks"));
        Assert.Equal(0, match.Buildings.Count(b => b.Player == 0 && b.Def.Category != BuildingCategory.Castle));
        Assert.Equal(200, match.Players[0].Gold);

        // No thinking between rounds, and a fresh call when the next round starts.
        match.Debug.Damage(match.Players[0].Castle.Id, int.MaxValue / 2);
        match.Step();
        int thoughts = controller.Thoughts;
        match.Run(match.Data.Map.IntermissionTicks);
        Assert.Equal(MatchPhase.Playing, match.Phase);
        Assert.Equal(thoughts, controller.Thoughts);
        Assert.Equal(2, controller.RoundsStarted);
    }

    // ---------------------------------------------------------------- last resort

    private static List<Unit> Invade(Match match, int defender, string unitId, int count)
    {
        var map = match.Data.Map;
        var units = new List<Unit>();
        for (int i = 0; i < count; i++)
            units.Add(match.Spawn(1 - defender, unitId, map.MirrorX(defender, map.ZoneDepthMm - 6000 - i % 6 * 700), map.WidthMm / 2 - 2000 + i / 6 * 700));
        return units;
    }

    [Theory]
    [InlineData("medium", 0)]
    [InlineData("hard", 1)]
    public void The_ai_calls_its_last_resort_on_a_big_crowd_in_its_base(string difficulty, int defender)
    {
        var data = TestData.WithoutCastleAttack();
        var rules = data.Ai.Rules;
        var match = defender == 0 ? NewMatch(data, ai0: difficulty) : NewMatch(data, ai1: difficulty);
        var militia = data.GetUnit("militia");
        int enough = rules.LastResortMinBounty / militia.Bounty + 5;
        var crowd = Invade(match, defender, "militia", enough);
        var log = new EventLog();
        log.RunUntil(match, () => log.LastResortStruck.Count > 0, 25 * Tps);
        var called = Assert.Single(log.LastResortCalled).E;
        Assert.Equal(defender, called.Player);
        var struck = Assert.Single(log.LastResortStruck).E;
        Assert.True(struck.UnitsKilled >= enough * 8 / 10, $"the strike caught only {struck.UnitsKilled} of {enough}");
        Assert.Equal(1, match.Players[defender].LastResortCharges);
    }

    [Fact]
    public void The_ai_does_not_waste_its_last_resort_on_a_handful_of_units_and_easy_never_uses_it()
    {
        var data = TestData.WithoutCastleAttack();
        var militia = data.GetUnit("militia");
        int few = data.Ai.Rules.LastResortMinBounty / militia.Bounty / 2;

        var match = NewMatch(data, ai0: "hard");
        Invade(match, 0, "militia", few);
        var log = new EventLog().Run(match, 10 * Tps);
        Assert.Empty(log.LastResortCalled);
        Assert.Equal(2, match.Players[0].LastResortCharges);

        var easy = NewMatch(data, ai0: "easy");
        Invade(easy, 0, "militia", few * 6);
        log = new EventLog().Run(easy, 30 * Tps);
        Assert.Empty(log.LastResortCalled);
    }

    [Fact]
    public void The_ai_keeps_its_last_charge_for_a_bigger_attack_unless_the_castle_is_about_to_fall()
    {
        var data = TestData.WithoutCastleAttack();
        var rules = data.Ai.Rules;
        var militia = data.GetUnit("militia");
        int enough = rules.LastResortMinBounty / militia.Bounty + 2;
        Assert.True(rules.LastResortLastChargePct > 100);
        var match = NewMatch(data, ai0: "hard");
        var castle = match.Players[0].Castle;

        Invade(match, 0, "militia", enough);
        var log = new EventLog();
        log.RunUntil(match, () => log.LastResortStruck.Count > 0, 10 * Tps);
        Assert.Single(log.LastResortStruck);

        // The same attack again, right away and after the cooldown: one charge is left and the castle is healthy.
        Invade(match, 0, "militia", enough);
        for (int t = 0; t < data.Map.LastResort.CooldownTicks + 10 * Tps; t++)
        {
            match.Step();
            log.Read(match);
            match.Debug.RestoreHealth(castle.Id);
        }
        Assert.Single(log.LastResortCalled);
        Assert.Equal(1, match.Players[0].LastResortCharges);

        // With the castle badly damaged it does not wait any longer.
        match.Debug.Damage(castle.Id, castle.MaxHp * (100 - rules.LastResortCastlePct + 10) / 100);
        Assert.True(match.Units.Count(1) * militia.Bounty >= rules.LastResortMinBounty / 2);
        log.RunUntil(match, () => log.LastResortStruck.Count > 1, 10 * Tps);
        Assert.Equal(2, log.LastResortStruck.Count);
        Assert.Equal(0, match.Players[0].LastResortCharges);
    }
}
