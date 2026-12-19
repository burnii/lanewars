using System.Text.Json.Nodes;
using LaneWars.Sim;
using static LaneWars.Sim.Tests.MatchExtensions;

namespace LaneWars.Sim.Tests;

/// <summary>Demolishing own buildings (GAME_DESIGN §9.4) and the Last Resort (§9.6).</summary>
public class PowersTests
{
    private static Match Quiet(GameData? data = null) => NewMatch(data ?? TestData.WithoutCastleAttack());

    private static EventLog Demolish(Match match, int player, Building b)
    {
        Assert.Equal(CommandResult.Ok, match.Enqueue(new DemolishBuildingCommand(player, b.Id)));
        return new EventLog().Run(match, 1);
    }

    // ---------------------------------------------------------------- demolish

    [Fact]
    public void Demolishing_a_healthy_building_pays_back_half_its_price_and_frees_the_cells_at_once()
    {
        var match = Quiet();
        var economy = match.Data.Economy;
        Assert.Equal(50, economy.DemolishRefundPct);
        var barracks = match.Place(0, "barracks", 4, 2);
        int price = barracks.Def.GoldCost;
        Assert.Equal(price, barracks.GoldSpent);
        Assert.Equal(CommandResult.CellOccupied, match.CanPlace(0, "barracks", new Cell(4, 2)));
        Assert.Equal(price / 2, match.GetDemolishRefund(barracks.Id));

        int gold = match.Players[0].Gold;
        var log = Demolish(match, 0, barracks);
        var e = Assert.Single(log.BuildingDemolished).E;
        Assert.Equal(new BuildingDemolishedEvent(barracks.Id, 0, barracks.Def, barracks.X, barracks.Y, price / 2, 0, true), e);
        Assert.Empty(log.BuildingDestroyed); // not a kill: no ruin, no bounty
        Assert.Empty(log.Bounty);
        Assert.Equal(gold + price / 2, match.Players[0].Gold);
        Assert.False(barracks.IsAlive);
        Assert.Null(match.Buildings.Find(barracks.Id));
        Assert.Equal(0, match.Players[0].GetOwnedCount(barracks.Def));
        Assert.Equal(1, match.Players[0].Stats.BuildingsDemolished);
        Assert.Equal(0, match.Players[0].Stats.BuildingsLost);
        Assert.NotEqual(CommandResult.CellOccupied, match.CanPlace(0, "barracks", new Cell(4, 2)));
        match.Place(0, "farm", 4, 2); // the same cells, in the next tick
    }

    [Fact]
    public void The_refund_shrinks_with_the_damage_the_building_has_taken()
    {
        var match = Quiet();
        var barracks = match.Place(0, "barracks", 4, 2);
        match.Debug.Damage(barracks.Id, barracks.MaxHp * 3 / 4);
        int expected = (int)((long)barracks.GoldSpent * 50 * barracks.Hp / ((long)barracks.MaxHp * 100));
        Assert.InRange(expected, 1, barracks.GoldSpent / 8 + 1);
        Assert.Equal(expected, match.GetDemolishRefund(barracks.Id));
        var log = Demolish(match, 0, barracks);
        Assert.Equal(expected, log.BuildingDemolished[0].E.Refund);
    }

    [Fact]
    public void A_building_under_construction_pays_back_three_quarters()
    {
        var match = Quiet();
        var site = match.Place(0, "barracks", 4, 2, finish: false);
        match.Run(20);
        Assert.False(site.IsComplete);
        Assert.True(site.Hp < site.MaxHp); // little health because it is unfinished, which is not damage
        Assert.Equal(site.GoldSpent * 3 / 4, match.GetDemolishRefund(site.Id));

        match.Debug.Damage(site.Id, site.Hp / 2);
        int damaged = match.GetDemolishRefund(site.Id);
        Assert.InRange(damaged, site.GoldSpent * 3 / 8 - 2, site.GoldSpent * 3 / 8 + 2);
        var log = Demolish(match, 0, site);
        var e = log.BuildingDemolished[0].E;
        Assert.False(e.WasComplete);
        Assert.InRange(e.Refund, damaged - 1, damaged + 1); // one more tick of construction went by
    }

    [Fact]
    public void Gold_spent_on_upgrades_counts_for_the_refund_and_the_special_resource_does_not_come_back()
    {
        var match = Quiet();
        match.Debug.AddGold(0, 5000);
        var market = match.Place(0, "market", 4, 2);
        var upgrade = match.Data.GetUpgrade("guild_hall_upgrade");
        int price = market.GoldSpent;
        Assert.Equal(CommandResult.Ok, match.Enqueue(new UpgradeBuildingCommand(0, market.Id, upgrade.Id)));
        match.Step();
        match.Debug.FinishUpgrades();
        match.Step();
        Assert.Equal("guild_hall", market.Def.Id);
        Assert.Equal(price + upgrade.GoldCost, market.GoldSpent);
        Assert.Equal((price + upgrade.GoldCost) / 2, match.GetDemolishRefund(market.Id));

        var workshop = match.Place(0, "siege_workshop", 8, 2);
        Assert.True(workshop.Def.SpecialCost > 0);
        Assert.Equal(workshop.Def.SpecialCost, workshop.SpecialSpent);
        int stone = match.Players[0].Special;
        Assert.Equal(0, match.GetDemolishSpecialRefund(workshop.Id));
        var log = Demolish(match, 0, workshop);
        Assert.Equal(0, log.BuildingDemolished[0].E.SpecialRefund);
        Assert.Equal(stone, match.Players[0].Special);
    }

    [Fact]
    public void The_castle_enemy_buildings_and_unknown_ids_cannot_be_demolished()
    {
        var match = Quiet();
        var enemy = match.Place(1, "barracks", 4, 2);
        Assert.Equal(CommandResult.CannotDemolishCastle, match.CanDemolish(0, match.Players[0].Castle.Id));
        Assert.Equal(CommandResult.CannotDemolishCastle, match.Enqueue(new DemolishBuildingCommand(0, match.Players[0].Castle.Id)));
        Assert.Equal(CommandResult.NotYourBuilding, match.CanDemolish(0, enemy.Id));
        Assert.Equal(CommandResult.UnknownBuilding, match.CanDemolish(0, 99999));
        Assert.Equal(CommandResult.InvalidPlayer, match.CanDemolish(2, enemy.Id));
        Assert.Equal(0, match.GetDemolishRefund(match.Players[0].Castle.Id));
        Assert.Equal(0, match.GetDemolishRefund(99999));
        Assert.Equal(CommandResult.Ok, match.CanDemolish(1, enemy.Id));
    }

    [Fact]
    public void A_command_for_a_building_that_is_gone_when_it_applies_is_rejected()
    {
        var match = Quiet();
        var barracks = match.Place(0, "barracks", 4, 2);
        Assert.Equal(CommandResult.Ok, match.Enqueue(new DemolishBuildingCommand(0, barracks.Id)));
        Assert.Equal(CommandResult.Ok, match.Enqueue(new DemolishBuildingCommand(0, barracks.Id))); // both valid when queued
        int gold = match.Players[0].Gold;
        var log = new EventLog().Run(match, 1);
        Assert.Single(log.BuildingDemolished);
        var rejected = Assert.Single(log.CommandRejected).E;
        Assert.Equal(CommandResult.UnknownBuilding, rejected.Reason);
        Assert.Equal(gold + barracks.Def.GoldCost / 2, match.Players[0].Gold); // paid once
    }

    [Fact]
    public void Income_and_supply_links_end_with_the_demolished_building()
    {
        var match = Quiet();
        var market = match.Place(0, "market", 4, 2);
        var farm = match.Place(0, "farm", 4, 14);
        var mill = match.Place(0, "mill", 6, 14);
        match.Step();
        Assert.True(mill.IsLinked);
        int income = match.Players[0].Income;
        int secondMarket = match.Players[0].GetGoldCost(market.Def);

        var log = Demolish(match, 0, farm);
        Assert.False(mill.IsLinked);
        Assert.Contains(log.BuildingStatusChanged, x => x.E.BuildingId == mill.Id && !x.E.IsLinked);

        Demolish(match, 0, market);
        Assert.Equal(income - market.Def.Income - farm.Def.Income, match.Players[0].Income);
        Assert.True(match.Players[0].GetGoldCost(market.Def) < secondMarket, "the rising price of markets falls again");
    }

    [Fact]
    public void Units_walk_through_the_gap_a_demolished_building_leaves()
    {
        var match = Quiet();
        var map = match.Data.Map;
        var wall = new List<Building>();
        for (int row = 0; row + 2 <= map.ZoneRows; row += 2) wall.Add(match.Place(0, "farm", 20, row));
        var gate = wall[map.ZoneRows / 4];
        Demolish(match, 0, gate);
        var unit = match.Spawn(0, "militia", 30000, gate.Y);
        for (int t = 0; t < 20 * Tps && unit.X < 44000; t++)
        {
            match.Step();
            foreach (var b in wall)
                if (b.IsAlive) Assert.False(Math.Abs(unit.X - b.X) < b.HalfWidth && Math.Abs(unit.Y - b.Y) < b.HalfHeight, "the unit walked through a standing building");
        }
        Assert.True(unit.X >= 44000, "the unit should have walked through the gap");
    }

    // ---------------------------------------------------------------- last resort

    private static (int X, int Y) OwnGround(Match match, int player)
    {
        var map = match.Data.Map;
        return (map.MirrorX(player, map.ZoneDepthMm - 12000), map.WidthMm / 2);
    }

    [Theory]
    [InlineData(0, "signal_fire")]
    [InlineData(1, "grove_wrath")]
    public void The_last_resort_destroys_every_enemy_unit_in_the_circle_after_the_warning(int player, string effectId)
    {
        var match = NewMatch(TestData.WithoutCastleAttack(), race0: "highmark", race1: "verdant");
        var def = match.Data.Map.LastResort;
        Assert.Equal(2, def.Charges);
        Assert.Equal(effectId, match.Players[player].Race.LastResortId);
        var (x, y) = OwnGround(match, player);
        int enemy = 1 - player;
        var inside = new List<Unit>
        {
            match.Spawn(enemy, "dummy_heavy", x, y),
            match.Spawn(enemy, "dummy_light", x + def.RadiusMm - 600, y),
            match.Spawn(enemy, "dummy_medium", x, y - def.RadiusMm + 600),
        };
        var edge = match.Spawn(enemy, "dummy_heavy", x, y + def.RadiusMm + 300); // its body reaches into the circle
        var outside = match.Spawn(enemy, "dummy_heavy", x, y + def.RadiusMm + 1200);
        var own = match.Spawn(player, "dummy_heavy", x + 500, y + 500);
        var ownBuilding = match.Place(player, player == 0 ? "barracks" : "bramble_nest", 24, 2);
        int buildingHp = ownBuilding.Hp, castleHp = match.Players[player].Castle.Hp;
        int gold = match.Players[player].Gold;

        Assert.Equal(CommandResult.Ok, match.CanUseLastResort(player, x, y));
        Assert.Equal(CommandResult.Ok, match.Enqueue(new UseLastResortCommand(player, x, y)));
        var log = new EventLog().Run(match, 1);
        var called = Assert.Single(log.LastResortCalled).E;
        Assert.Equal(new LastResortCalledEvent(player, effectId, x, y, def.RadiusMm, def.WarningTicks, match.Tick + def.WarningTicks, 1), called);
        Assert.Equal(1, match.Players[player].LastResortCharges);
        Assert.Equal(new LastResortStrike(x, y, def.RadiusMm, called.ImpactTick), match.Players[player].PendingLastResort);
        Assert.All(inside, u => Assert.True(u.IsAlive)); // the warning comes first

        log.Run(match, def.WarningTicks - 1);
        Assert.Empty(log.LastResortStruck);
        Assert.All(inside, u => Assert.True(u.IsAlive));
        log.Run(match, 1);
        Assert.Equal(called.ImpactTick, match.Tick);
        var struck = Assert.Single(log.LastResortStruck).E;
        Assert.Equal(new LastResortStruckEvent(player, effectId, x, y, def.RadiusMm, 4, 0), struck);
        Assert.All(inside, u => Assert.False(u.IsAlive));
        Assert.False(edge.IsAlive);
        Assert.True(outside.IsAlive);
        Assert.True(own.IsAlive);
        Assert.Equal(own.MaxHp, own.Hp);
        Assert.Equal(buildingHp, ownBuilding.Hp);
        Assert.Equal(castleHp, match.Players[player].Castle.Hp);
        Assert.Null(match.Players[player].PendingLastResort);
        Assert.Equal(4, log.UnitDied.Count);
        Assert.All(log.UnitDied, d => Assert.Equal((player, 0, -1), (d.E.KillerPlayer, d.E.KillerId, d.E.AttackType)));
        Assert.Equal(4, match.Players[player].Stats.LastResortKills);
    }

    [Fact]
    public void Kills_by_the_last_resort_pay_no_bounty()
    {
        var match = Quiet();
        var (x, y) = OwnGround(match, 0);
        for (int i = 0; i < 10; i++) match.Spawn(1, "knight", x + i * 300, y);
        Assert.True(match.Data.GetUnit("knight").Bounty > 0);
        match.Enqueue(new UseLastResortCommand(0, x, y));
        int gold = match.Players[0].Gold;
        var log = new EventLog().Run(match, match.Data.Map.LastResort.WarningTicks + 1);
        Assert.Equal(10, log.LastResortStruck[0].E.UnitsKilled);
        Assert.Empty(log.Bounty);
        Assert.Equal(0, match.Players[0].Stats.GoldFromBounties);
        Assert.Equal(gold + log.GoldTick.Where(g => g.E.Player == 0).Sum(g => g.E.Amount), match.Players[0].Gold);
    }

    [Fact]
    public void The_last_resort_only_works_inside_the_own_build_zone()
    {
        var match = Quiet();
        var map = match.Data.Map;
        int y = map.WidthMm / 2;
        Assert.Equal(CommandResult.Ok, match.CanUseLastResort(0, 0, 0));
        Assert.Equal(CommandResult.Ok, match.CanUseLastResort(0, map.ZoneDepthMm - 1, map.WidthMm - 1));
        Assert.Equal(CommandResult.LastResortOutsideOwnZone, match.CanUseLastResort(0, map.ZoneDepthMm, y)); // the lane
        Assert.Equal(CommandResult.LastResortOutsideOwnZone, match.CanUseLastResort(0, map.LengthMm - 1000, y)); // the enemy base
        Assert.Equal(CommandResult.LastResortOutsideOwnZone, match.CanUseLastResort(0, 1000, -1));
        Assert.Equal(CommandResult.LastResortOutsideOwnZone, match.CanUseLastResort(0, 1000, map.WidthMm));
        Assert.Equal(CommandResult.Ok, match.CanUseLastResort(1, map.LengthMm - 1000, y));
        Assert.Equal(CommandResult.LastResortOutsideOwnZone, match.CanUseLastResort(1, 1000, y));
        Assert.Equal(CommandResult.LastResortOutsideOwnZone, match.Enqueue(new UseLastResortCommand(0, map.LengthMm / 2, y)));
        Assert.Equal(2, match.Players[0].LastResortCharges);
        Assert.Equal(CommandResult.InvalidPlayer, match.CanUseLastResort(2, 1000, y));
    }

    [Fact]
    public void Two_charges_with_a_cooldown_between_them()
    {
        var match = Quiet();
        var def = match.Data.Map.LastResort;
        var (x, y) = OwnGround(match, 0);
        var player = match.Players[0];
        Assert.Equal(0, player.LastResortCooldownTicks);
        Assert.Equal(CommandResult.Ok, match.Enqueue(new UseLastResortCommand(0, x, y)));
        match.Step();
        Assert.Equal(def.CooldownTicks, player.LastResortCooldownTicks);
        Assert.Equal(CommandResult.LastResortOnCooldown, match.CanUseLastResort(0, x, y));
        Assert.Equal(CommandResult.LastResortOnCooldown, match.Enqueue(new UseLastResortCommand(0, x, y)));
        match.Run(def.CooldownTicks - 1);
        Assert.Equal(1, player.LastResortCooldownTicks);
        Assert.Equal(CommandResult.LastResortOnCooldown, match.CanUseLastResort(0, x, y));
        match.Step();
        Assert.Equal(CommandResult.Ok, match.CanUseLastResort(0, x, y));
        Assert.Equal(CommandResult.Ok, match.Enqueue(new UseLastResortCommand(0, x, y)));
        match.Step();
        Assert.Equal(0, player.LastResortCharges);
        match.Run(def.CooldownTicks);
        Assert.Equal(CommandResult.LastResortNoCharges, match.CanUseLastResort(0, x, y));
        Assert.Equal(CommandResult.LastResortNoCharges, match.Enqueue(new UseLastResortCommand(0, x, y)));
        Assert.Equal(2, player.Stats.LastResortsUsed);
        Assert.Equal(2, match.Players[1].LastResortCharges); // the other side still has its own
    }

    private static void WinRound(Match match, int winner)
    {
        match.Debug.Damage(match.Players[1 - winner].Castle.Id, 1_000_000);
        match.RunUntil(() => match.Phase != MatchPhase.Playing, 5);
        match.RunUntil(() => match.Phase == MatchPhase.Playing, match.Data.Map.IntermissionTicks + 5);
    }

    [Theory]
    [InlineData("round", 2)]
    [InlineData("match", 1)]
    public void Charges_come_back_every_round_unless_the_data_says_per_match(string per, int chargesInRoundTwo)
    {
        var data = TestData.Patched(r =>
        {
            TestData.RemoveCastleAttacks(r);
            r["map.json"]["lastResort"]!["chargesPer"] = per;
        });
        var match = NewMatch(data, roundsToWin: 2);
        Assert.Equal(per == "match", data.Map.LastResort.ChargesPerMatch);
        var (x, y) = OwnGround(match, 0);
        Assert.Equal(CommandResult.Ok, match.Enqueue(new UseLastResortCommand(0, x, y)));
        match.Step();
        Assert.NotNull(match.Players[0].PendingLastResort);
        WinRound(match, 1);
        Assert.Equal(2, match.Round);
        Assert.Equal(chargesInRoundTwo, match.Players[0].LastResortCharges);
        Assert.Equal(0, match.Players[0].LastResortCooldownTicks); // a new round starts ready
        Assert.Null(match.Players[0].PendingLastResort);
        match.Run(match.Data.Map.LastResort.WarningTicks + 2);
        Assert.Equal(0, match.Events.LastResortStruck.Count); // a strike called in the old round never lands in the new one
    }

    [Fact]
    public void With_the_data_switch_big_units_are_only_badly_hurt()
    {
        var data = TestData.Patched(r =>
        {
            TestData.RemoveCastleAttacks(r);
            r["map.json"]["lastResort"]!["spareFromTier"] = 3;
            r["map.json"]["lastResort"]!["sparedDamagePct"] = 60;
        });
        var match = NewMatch(data);
        var (x, y) = OwnGround(match, 0);
        var militia = match.Spawn(1, "militia", x, y);
        var fresh = match.Spawn(1, "trebuchet", x + 2000, y);
        var wounded = match.Spawn(1, "trebuchet", x - 2000, y);
        Assert.Equal(3, fresh.Def.Tier);
        match.Debug.Damage(wounded.Id, wounded.MaxHp / 2);
        match.Enqueue(new UseLastResortCommand(0, x, y));
        var log = new EventLog().Run(match, data.Map.LastResort.WarningTicks + 1);
        Assert.Equal((2, 1), (log.LastResortStruck[0].E.UnitsKilled, log.LastResortStruck[0].E.UnitsDamaged));
        Assert.False(militia.IsAlive);
        Assert.False(wounded.IsAlive); // 60 % of its full health was more than it had left
        Assert.True(fresh.IsAlive);
        Assert.Equal(fresh.MaxHp - fresh.MaxHp * 60 / 100, fresh.Hp);
        var hit = Assert.Single(log.DamageDealt, d => d.E.TargetId == fresh.Id).E;
        Assert.Equal((fresh.MaxHp * 60 / 100, DamageFlags.Ability, fresh.Hp), (hit.Amount, hit.Flags, hit.RemainingHp));
    }

    [Fact]
    public void Zero_charges_in_the_data_switch_the_power_off()
    {
        var data = TestData.Patched(r => r["map.json"]["lastResort"]!["charges"] = 0);
        var match = NewMatch(data);
        var (x, y) = OwnGround(match, 0);
        Assert.Equal(CommandResult.LastResortNoCharges, match.CanUseLastResort(0, x, y));
    }

    [Fact]
    public void A_pending_strike_and_the_cooldown_are_part_of_the_checksum()
    {
        var a = Quiet();
        var b = Quiet();
        var (x, y) = OwnGround(a, 0);
        Assert.Equal(a.Checksum(), b.Checksum());
        a.Enqueue(new UseLastResortCommand(0, x, y));
        b.Enqueue(new UseLastResortCommand(0, x + 1, y));
        a.Step();
        b.Step();
        Assert.NotEqual(a.Checksum(), b.Checksum());
    }
}
