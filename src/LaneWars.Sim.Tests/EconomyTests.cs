using LaneWars.Sim;
using static LaneWars.Sim.Tests.MatchExtensions;

namespace LaneWars.Sim.Tests;

public class EconomyTests
{
    private const int GoldTick = 10 * Tps;

    [Fact]
    public void Players_start_with_200_gold_and_10_income()
    {
        var match = NewMatch();
        foreach (var p in match.Players)
        {
            Assert.Equal(200, p.Gold);
            Assert.Equal(10, p.Income);
            Assert.Equal(0, p.Special);
        }
    }

    [Fact]
    public void Gold_arrives_every_ten_seconds()
    {
        var match = NewMatch();
        Assert.Equal(GoldTick, match.TicksToNextGoldTick);
        match.Run(GoldTick - 1);
        Assert.Equal(200, match.Players[0].Gold);
        Assert.Equal(1, match.TicksToNextGoldTick);
        Assert.Equal(0, match.Events.GoldTick.Count);

        match.Step();
        Assert.Equal(210, match.Players[0].Gold);
        Assert.Equal(210, match.Players[1].Gold);
        Assert.Equal(2, match.Events.GoldTick.Count);
        Assert.Equal(new GoldTickEvent(0, 10, 210), match.Events.GoldTick[0]);
        Assert.Equal(new GoldTickEvent(1, 10, 210), match.Events.GoldTick[1]);

        match.Run(GoldTick);
        Assert.Equal(220, match.Players[0].Gold);
        Assert.Equal(20, match.Players[0].Stats.GoldEarned);
    }

    [Theory]
    [InlineData("barracks", 2)]
    [InlineData("archery_range", 2)]
    [InlineData("stable", 4)]
    [InlineData("monastery", 4)]
    [InlineData("siege_workshop", 6)]
    [InlineData("farm", 2)]
    [InlineData("quarry", 2)]
    public void A_building_adds_income_by_its_tier(string building, int income)
    {
        var match = NewMatch();
        var b = match.Place(0, building, 5, 0, finish: false);
        Assert.Equal(10, match.Players[0].Income); // nothing while it is being built
        match.Debug.FinishConstruction();
        match.Step();
        Assert.True(b.IsComplete);
        Assert.Equal(10 + income, match.Players[0].Income);
        Assert.Equal(10, match.Players[1].Income);
    }

    [Fact]
    public void Income_is_lost_again_when_the_building_is_destroyed()
    {
        var match = NewMatch();
        var b = match.Place(0, "stable", 5, 0);
        Assert.Equal(14, match.Players[0].Income);
        match.Debug.Damage(b.Id, b.Hp);
        match.Step();
        Assert.Equal(10, match.Players[0].Income);
    }

    [Fact]
    public void Placing_a_building_costs_its_gold_price()
    {
        var match = NewMatch();
        Assert.Equal(CommandResult.Ok, match.Enqueue(new PlaceBuildingCommand(0, "barracks", new Cell(5, 0))));
        match.Step();
        Assert.Equal(120, match.Players[0].Gold);
        Assert.Equal(80, match.Players[0].Stats.GoldSpent);
        Assert.Equal(1, match.Players[0].Stats.BuildingsPlaced);
        Assert.Equal(1, match.Players[0].Stats.GetPlaced(match.Data.GetBuilding("barracks")));
        Assert.Equal(200, match.Players[1].Gold);
    }

    [Fact]
    public void A_market_costs_150_gold_and_gives_8_gold_per_tick()
    {
        var match = NewMatch();
        Assert.Equal(150, match.Players[0].GetGoldCost(match.Data.GetBuilding("market")));
        match.Place(0, "market", 5, 0);
        Assert.Equal(18, match.Players[0].Income);
        int before = match.Players[0].Gold;
        match.RunUntil(() => match.Events.GoldTick.Count > 0, GoldTick + 1);
        Assert.Equal(before + 18, match.Players[0].Gold);
    }

    [Fact]
    public void Each_additional_market_costs_25_gold_more()
    {
        var match = NewMatch();
        var market = match.Data.GetBuilding("market");
        var player = match.Players[0];
        match.Debug.AddGold(0, 10_000);
        int[] expected = { 150, 175, 200, 225 };
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], player.GetGoldCost(market));
            int before = player.Gold;
            var (x, y) = Slot(i);
            match.Place(0, "market", x, y, finish: false);
            Assert.Equal(before - expected[i], player.Gold);
        }
        Assert.Equal(4, player.GetOwnedCount(market));
        Assert.Equal(150, match.Players[1].GetGoldCost(market)); // the other player's price is their own
    }

    [Fact]
    public void A_lost_market_makes_the_next_one_cheaper_again()
    {
        var match = NewMatch();
        var market = match.Data.GetBuilding("market");
        var first = match.Place(0, "market", 4, 0);
        match.Place(0, "market", 6, 0);
        Assert.Equal(200, match.Players[0].GetGoldCost(market));
        match.Debug.Damage(first.Id, first.Hp);
        Assert.Equal(175, match.Players[0].GetGoldCost(market));
    }

    [Fact]
    public void A_market_upgrades_into_a_guild_hall_for_250_gold_and_then_gives_15()
    {
        var match = NewMatch();
        var market = match.Place(0, "market", 5, 0);
        int id = market.Id;
        var upgrade = match.Data.GetUpgrade("guild_hall_upgrade");
        Assert.Equal(250, upgrade.GoldCost);
        Assert.Equal(CommandResult.NotEnoughGold, match.CanUpgrade(0, id, upgrade.Id));

        match.Debug.AddGold(0, 250 - match.Players[0].Gold);
        Assert.Equal(CommandResult.Ok, match.Enqueue(new UpgradeBuildingCommand(0, id, upgrade.Id)));
        match.Step();
        Assert.Equal(0, match.Players[0].Gold);
        Assert.Same(upgrade, market.ActiveUpgrade);
        Assert.Equal(1, match.Events.UpgradeStarted.Count);
        Assert.Equal(18, match.Players[0].Income); // still a Market while the work runs

        int startTick = match.Tick;
        var log = new EventLog().RunUntil(match, () => market.ActiveUpgrade == null, upgrade.Ticks + 2);
        Assert.Equal(upgrade.Ticks - 1, log.UpgradeCompleted[0].Tick - startTick); // the tick it starts on counts
        Assert.Equal("guild_hall", market.Def.Id);
        Assert.Equal("market", market.PlacedAs.Id);
        Assert.Equal(id, market.Id);
        Assert.Equal(25, match.Players[0].Income); // 10 + 15, the Market's 8 is replaced
        Assert.Equal(match.Data.GetBuilding("guild_hall").Hp, market.MaxHp);
        var done = log.UpgradeCompleted[0].E;
        Assert.Equal("market", done.OldType.Id);
        Assert.Equal("guild_hall", done.NewType.Id);
        Assert.Equal(id, done.BuildingId);
    }

    [Fact]
    public void A_guild_hall_still_counts_as_a_market_for_the_price_of_the_next_market()
    {
        var match = NewMatch();
        var market = match.Place(0, "market", 5, 0);
        match.Debug.AddGold(0, 1000);
        match.Enqueue(new UpgradeBuildingCommand(0, market.Id, "guild_hall_upgrade"));
        match.Step();
        match.Debug.FinishUpgrades();
        match.Step();
        Assert.Equal("guild_hall", market.Def.Id);
        Assert.Equal(175, match.Players[0].GetGoldCost(match.Data.GetBuilding("market")));
    }

    [Fact]
    public void A_quarry_produces_one_stone_every_45_seconds()
    {
        var match = NewMatch();
        var quarry = match.Place(0, "quarry", 5, 0);
        Assert.Equal(5, match.Players[0].SpecialCap);
        var log = new EventLog().Run(match, 45 * Tps - 1);
        Assert.Equal(0, match.Players[0].Special);
        log.Run(match, 1);
        Assert.Equal(1, match.Players[0].Special);
        var e = Assert.Single(log.ResourceProduced).E;
        Assert.Equal(new ResourceProducedEvent(0, quarry.Id, quarry.X, quarry.Y, 1, 1), e);
        log.Run(match, 45 * Tps);
        Assert.Equal(2, match.Players[0].Special);
        Assert.Equal(0, match.Players[1].Special);
    }

    [Fact]
    public void A_quarry_stores_at_most_five_stone_and_continues_when_stone_is_spent()
    {
        var match = NewMatch();
        match.Place(0, "quarry", 5, 0);
        match.Run(10 * 45 * Tps);
        Assert.Equal(5, match.Players[0].Special);

        // Spending two Stone on a Siege Workshop frees room and production resumes.
        match.Place(0, "siege_workshop", 7, 0, finish: false);
        Assert.Equal(3, match.Players[0].Special);
        match.Run(45 * Tps);
        Assert.Equal(4, match.Players[0].Special);
    }

    [Fact]
    public void Each_quarry_adds_five_to_the_stone_store()
    {
        var match = NewMatch();
        match.Place(0, "quarry", 4, 0);
        match.Place(0, "quarry", 6, 0);
        Assert.Equal(10, match.Players[0].SpecialCap);
        match.Run(45 * Tps + 5);
        Assert.Equal(2, match.Players[0].Special);
    }

    [Fact]
    public void A_siege_workshop_costs_450_gold_and_two_stone()
    {
        var match = NewMatch();
        match.Debug.AddGold(0, 1000);
        var cell = new Cell(5, 0);
        Assert.Equal(CommandResult.NotEnoughSpecialResource, match.CanPlace(0, "siege_workshop", cell));
        match.Debug.AddSpecial(0, 1);
        Assert.Equal(CommandResult.NotEnoughSpecialResource, match.CanPlace(0, "siege_workshop", cell));
        match.Debug.AddSpecial(0, 2);
        Assert.Equal(CommandResult.Ok, match.Enqueue(new PlaceBuildingCommand(0, "siege_workshop", cell)));
        match.Step();
        Assert.Equal(1200 - 450, match.Players[0].Gold);
        Assert.Equal(1, match.Players[0].Special);
    }

    [Theory]
    [InlineData("militia", 1)]
    [InlineData("longbowman", 1)]
    [InlineData("knight", 2)]
    [InlineData("monk", 2)]
    [InlineData("trebuchet", 3)]
    public void Killing_a_unit_pays_a_bounty_by_its_tier(string victim, int tier)
    {
        var data = TestData.WithoutCastleAttack();
        var match = NewMatch(data);
        var (x, y) = match.LaneCentre();
        var killer = match.Spawn(0, "knight", x, y);
        var target = match.Spawn(1, victim, x + 1500, y);
        int bounty = data.Economy.UnitBountyForTier(tier);
        Assert.Equal(bounty, target.Def.Bounty);
        Assert.InRange(bounty, 2, 10);

        match.Debug.Damage(target.Id, target.Hp - 1);
        var log = new EventLog().RunUntil(match, () => !target.IsAlive, 20 * Tps);
        Assert.True(killer.IsAlive);
        var paid = Assert.Single(log.Bounty).E;
        Assert.Equal(0, paid.Player);
        Assert.Equal(bounty, paid.Amount);
        Assert.Equal(target.Id, paid.VictimId);
        Assert.False(paid.VictimIsBuilding);
        Assert.Equal(bounty, match.Players[0].Stats.GoldFromBounties);
        Assert.Equal(1, match.Players[0].Stats.UnitsKilled);
        Assert.Equal(1, match.Players[1].Stats.UnitsLost);
        Assert.Equal(1, match.Players[0].Stats.GetKills(killer.Def));
    }

    [Fact]
    public void Destroying_a_building_pays_a_share_of_its_price()
    {
        var data = TestData.WithoutCastleAttack();
        var match = NewMatch(data);
        var stable = match.Place(1, "stable", 12, 0);
        Assert.Equal(260 * data.Economy.BuildingBountyPct / 100, stable.Def.Bounty);
        var attacker = match.Spawn(0, "militia", stable.X - stable.HalfWidth - 600, stable.Y);
        match.Debug.Damage(stable.Id, stable.Hp - 1);
        int gold = match.Players[0].Gold;
        var log = new EventLog().RunUntil(match, () => !stable.IsAlive, 10 * Tps);
        var paid = Assert.Single(log.Bounty).E;
        Assert.True(paid.VictimIsBuilding);
        Assert.Equal(stable.Def.Bounty, paid.Amount);
        Assert.Equal(gold + stable.Def.Bounty, match.Players[0].Gold);
        Assert.True(attacker.IsAlive);
        Assert.Equal(1, match.Players[0].Stats.BuildingsDestroyed);
        Assert.Equal(1, match.Players[1].Stats.BuildingsLost);
    }

    [Fact]
    public void Castle_kills_pay_a_bounty_only_when_the_data_says_so()
    {
        foreach (bool pays in new[] { true, false })
        {
            var data = TestData.Patched(r => r["economy.json"]["buildingKillsPayBounty"] = pays);
            Assert.Equal(pays, data.Economy.BuildingKillsPayBounty);
            var match = NewMatch(data);
            var castle = match.Players[0].Castle;
            var victim = match.Spawn(1, "longbowman", castle.X + castle.HalfWidth + 3000, castle.Y);
            match.Debug.Damage(victim.Id, victim.Hp - 1);
            var log = new EventLog().RunUntil(match, () => !victim.IsAlive, 10 * Tps);
            Assert.Equal(pays ? 1 : 0, log.Bounty.Count);
            Assert.Equal(1, match.Players[0].Stats.UnitsKilled);
        }
    }

    [Fact]
    public void Gold_always_equals_start_plus_earned_minus_spent()
    {
        var match = NewMatch(ai0: "hard", ai1: "medium", seed: 5);
        for (int i = 0; i < 4 * 60 * Tps && match.Phase == MatchPhase.Playing; i++)
        {
            match.Step();
            foreach (var p in match.Players)
            {
                Assert.True(p.Gold >= 0);
                Assert.Equal(match.Data.Economy.StartingGold + p.Stats.GoldEarned - p.Stats.GoldSpent, p.Gold);
            }
        }
    }
}
