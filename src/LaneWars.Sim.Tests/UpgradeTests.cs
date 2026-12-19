using LaneWars.Sim;
using static LaneWars.Sim.Tests.MatchExtensions;

namespace LaneWars.Sim.Tests;

public class UpgradeTests
{
    private static Match Rich()
    {
        var match = NewMatch(TestData.WithoutCastleAttack());
        for (int p = 0; p < 2; p++)
        {
            match.Debug.AddGold(p, 5000);
            match.Debug.AddSpecial(p, 20);
        }
        return match;
    }

    /// <summary>Buys an upgrade through the command path and finishes it.</summary>
    private static void Research(Match match, int player, Building at, string upgradeId)
    {
        Assert.Equal(CommandResult.Ok, match.Enqueue(new UpgradeBuildingCommand(player, at.Id, upgradeId)));
        match.Step();
        match.Debug.FinishUpgrades();
        match.Step();
        Assert.Null(at.ActiveUpgrade);
    }

    public static IEnumerable<object[]> Races() => new[]
    {
        new object[] { "highmark", "tempered_arms", "plate_and_mail", "drill_yard", "castle_walls" },
        new object[] { "verdant", "barbed_growth", "ironbark", "quickening", "living_walls" },
    };

    [Theory]
    [MemberData(nameof(Races))]
    public void Every_unit_building_has_three_tracks_of_three_levels_and_the_castle_its_walls(string raceId, string weapons, string armor, string drill, string walls)
    {
        var data = TestData.Real;
        var race = data.GetRace(raceId);
        Assert.DoesNotContain(data.Upgrades, u => u.Kind == UpgradeKind.Research); // nothing improves all units of a kind
        var spawners = race.BuildMenu.Where(b => b.Spawns != null).ToList();
        Assert.Equal(5, spawners.Count);
        foreach (var building in spawners)
        {
            var tracks = building.Upgrades.Where(u => u.Kind == UpgradeKind.Track).ToList();
            Assert.Equal(new[] { "armor", "drill", "weapons" }, tracks.Select(t => t.TrackId).OrderBy(t => t).ToArray());
            Assert.Equal(new[] { armor, drill, weapons }.OrderBy(x => x), tracks.Select(t => t.Id).OrderBy(x => x));
            foreach (var track in tracks)
            {
                Assert.Equal(3, track.MaxLevel);
                Assert.Equal(3, track.Levels.Count);
                Assert.True(track.Levels[0].GoldCostPct < track.Levels[1].GoldCostPct && track.Levels[1].GoldCostPct < track.Levels[2].GoldCostPct, "the price rises");
                Assert.Equal((0, 0), (track.Levels[0].SpecialCost, track.Levels[1].SpecialCost));
                Assert.True(track.Levels[2].SpecialCost > 0, "the third level costs the tier 3 resource");
                var effect = Assert.Single(track.Effects);
                Assert.True(effect.SpawnedUnits ^ effect.ThisBuilding);
                Assert.Null(effect.Unit);
                Assert.False(effect.AllBuildings);
            }
            Assert.Same(building, building.BaseBuilding);
        }
        Assert.Equal(UpgradeStat.DamagePct, data.GetUpgrade(weapons).Effects[0].Stat);
        Assert.Equal(UpgradeStat.HpPct, data.GetUpgrade(armor).Effects[0].Stat);
        Assert.Equal(UpgradeStat.SpawnSpeedPct, data.GetUpgrade(drill).Effects[0].Stat);
        var castleTrack = Assert.Single(race.Castle.Upgrades);
        Assert.Equal((walls, "walls", UpgradeKind.Track), (castleTrack.Id, castleTrack.TrackId, castleTrack.Kind));
        Assert.True(castleTrack.Effects[0].ThisBuilding);
    }

    [Fact]
    public void An_upgrade_takes_gold_stone_and_time()
    {
        var match = Rich();
        var castle = match.Players[0].Castle;
        var walls = match.Data.GetUpgrade("castle_walls");
        int gold = match.Players[0].Gold, stone = match.Players[0].Special;
        var offer = match.GetUpgradeOffer(0, castle.Id, walls);
        Assert.Equal(new UpgradeOffer(walls, 0, 3, walls.Levels[0].GoldCost, walls.Levels[0].SpecialCost, walls.Ticks, CommandResult.Ok), offer);
        Assert.Equal(CommandResult.Ok, match.Enqueue(new UpgradeBuildingCommand(0, castle.Id, walls.Id)));
        var log = new EventLog().Run(match, 1);
        Assert.Equal(gold - offer.GoldCost, match.Players[0].Gold);
        Assert.Equal(stone - offer.SpecialCost, match.Players[0].Special);
        var started = Assert.Single(log.UpgradeStarted).E;
        Assert.Equal(new UpgradeStartedEvent(castle.Id, 0, walls, castle.X, castle.Y, walls.Ticks), started);
        Assert.Same(walls, castle.ActiveUpgrade);
        Assert.Equal(walls.Ticks, castle.UpgradeTicks);
        Assert.Equal(0, castle.GetUpgradeLevel(walls));

        log.Run(match, walls.Ticks - 2);
        Assert.Equal(walls.Ticks - 1, castle.UpgradeProgressTicks);
        Assert.Empty(log.UpgradeCompleted);
        log.Run(match, 1);
        var done = Assert.Single(log.UpgradeCompleted).E;
        Assert.Equal(1, done.Level);
        Assert.Equal(castle.Id, done.BuildingId);
        Assert.Same(castle.Def, done.NewType);
        Assert.Equal(1, castle.GetUpgradeLevel(walls));
        Assert.Equal(0, castle.UpgradeTicks);
        Assert.Equal(1, match.Players[0].GetUpgradeLevel(walls));
        Assert.Equal(1, match.Players[0].Stats.GetUpgradesBought(walls));
        Assert.Equal(offer.GoldCost, match.Players[0].Stats.GoldSpentOnUpgrades);
        Assert.Equal(0, match.Players[1].Castle.GetUpgradeLevel(walls));
        Assert.Equal(0, match.Players[1].GetUpgradeLevel(walls));
    }

    [Fact]
    public void Castle_walls_add_health_to_the_castle_per_level_up_to_the_maximum()
    {
        var match = Rich();
        var castle = match.Players[0].Castle;
        var walls = match.Data.GetUpgrade("castle_walls");
        int pct = walls.Effects[0].Value;
        Assert.Equal(UpgradeStat.HpPct, walls.Effects[0].Stat);
        int baseHp = castle.Def.Hp;
        match.Debug.Damage(castle.Id, 1000);

        for (int level = 1; level <= walls.MaxLevel; level++)
        {
            Research(match, 0, castle, walls.Id);
            int max = baseHp * (100 + pct * level) / 100;
            Assert.Equal(max, castle.MaxHp);
            Assert.Equal(100 + pct * level, castle.HpPct);
            Assert.Equal(max - 1000, castle.Hp); // the new health is added, old wounds stay
        }
        Assert.Equal(CommandResult.UpgradeAtMaxLevel, match.CanUpgrade(0, castle.Id, walls.Id));
        Assert.Equal(new UpgradeOffer(walls, 3, 3, 0, 0, 0, CommandResult.UpgradeAtMaxLevel), match.GetUpgradeOffer(0, castle.Id, walls));
        Assert.Equal(baseHp, match.Players[1].Castle.MaxHp);
    }

    /// <summary>Waits for the next unit a building spawns.</summary>
    private static Unit NextSpawn(Match match, Building from)
    {
        for (int t = 0; t < 120 * Tps; t++)
        {
            match.Step();
            foreach (var e in match.Events.UnitSpawned)
                if (e.BuildingId == from.Id) return match.Units.Find(e.UnitId)!;
        }
        throw new Xunit.Sdk.XunitException($"{from.Def.Id} spawned nothing");
    }

    [Theory]
    [InlineData("highmark", "barracks", "tempered_arms")]
    [InlineData("highmark", "archery_range", "tempered_arms")]
    [InlineData("verdant", "bramble_nest", "barbed_growth")]
    [InlineData("verdant", "pollen_spire", "barbed_growth")]
    public void Weapons_raise_the_damage_of_units_from_this_one_building_from_then_on(string race, string buildingId, string upgradeId)
    {
        var match = NewMatch(TestData.WithoutCastleAttack(), race0: race, race1: race);
        match.Debug.AddGold(0, 5000);
        var upgraded = match.Place(0, buildingId, 20, 2);
        var plain = match.Place(0, buildingId, 20, 14);
        var upgrade = match.Data.GetUpgrade(upgradeId);
        int pct = upgrade.Effects[0].Value;
        var before = NextSpawn(match, upgraded);
        int baseDamage = before.Def.Attack!.Damage;
        Assert.Equal((baseDamage, 100), (before.AttackDamage, before.DamagePct));

        Research(match, 0, upgraded, upgradeId);
        Assert.Equal(1, upgraded.GetUpgradeLevel(upgrade));
        Assert.Equal(0, plain.GetUpgradeLevel(upgrade));
        var after = NextSpawn(match, upgraded);
        var other = NextSpawn(match, plain);
        Assert.Equal(upgraded.Id, after.SourceBuildingId);
        Assert.Equal((baseDamage * (100 + pct) / 100, 100 + pct), (after.AttackDamage, after.DamagePct));
        Assert.Equal(baseDamage, other.AttackDamage);  // the other building of the same kind is not upgraded
        Assert.Equal(baseDamage, before.AttackDamage); // a unit keeps what it was spawned with

        // And the number is what it hits with.
        var target = match.Spawn(1, "dummy_heavy", after.X + 1300, after.Y);
        var log = new EventLog().RunUntil(match, () => target.Hp < target.MaxHp, 10 * Tps);
        var hit = log.DamageDealt.First(d => d.E.TargetId == target.Id && !d.E.Flags.HasFlag(DamageFlags.Splash)).E;
        var source = match.Units.Find(hit.SourceId)!;
        int effectiveness = match.Data.Combat.DamagePct(source.Def.Attack!.AttackType, target.Def.ArmorType);
        Assert.Equal(source.AttackDamage * effectiveness / 100, hit.Amount);
    }

    [Theory]
    [InlineData("highmark", "stable", "plate_and_mail")]
    [InlineData("verdant", "root_hollow", "ironbark")]
    public void Armor_raises_the_health_of_units_from_this_building_from_then_on(string race, string buildingId, string upgradeId)
    {
        var match = NewMatch(TestData.WithoutCastleAttack(), race0: race, race1: race);
        match.Debug.AddGold(0, 5000);
        var building = match.Place(0, buildingId, 20, 2);
        var upgrade = match.Data.GetUpgrade(upgradeId);
        int pct = upgrade.Effects[0].Value;
        var before = NextSpawn(match, building);
        int baseHp = before.Def.Hp;
        Research(match, 0, building, upgradeId);
        Research(match, 0, building, upgradeId);
        var after = NextSpawn(match, building);
        Assert.Equal(baseHp * (100 + 2 * pct) / 100, after.MaxHp);
        Assert.Equal(after.MaxHp, after.Hp);
        Assert.Equal(baseHp, before.MaxHp);
        Assert.Equal(before.Def.Attack!.Damage, after.AttackDamage); // armor is not weapons
    }

    [Theory]
    [InlineData("highmark", "barracks", "drill_yard")]
    [InlineData("verdant", "bramble_nest", "quickening")]
    public void Drill_makes_this_building_spawn_faster(string race, string buildingId, string upgradeId)
    {
        var match = NewMatch(TestData.WithoutCastleAttack(), race0: race, race1: race);
        match.Debug.AddGold(0, 5000);
        var drilled = match.Place(0, buildingId, 20, 2);
        var plain = match.Place(0, buildingId, 20, 14);
        var upgrade = match.Data.GetUpgrade(upgradeId);
        int pct = upgrade.Effects[0].Value;
        int speedBefore = drilled.SpawnSpeedPct;
        Research(match, 0, drilled, upgradeId);
        Assert.Equal(100 + pct, drilled.UpgradeSpawnSpeedPct);
        Assert.InRange(drilled.SpawnSpeedPct, speedBefore * (100 + pct) / 100, speedBefore * (100 + pct) / 100 + 1);
        Assert.Equal(speedBefore, plain.SpawnSpeedPct);
        Assert.Equal(100, plain.UpgradeSpawnSpeedPct);

        int a = 0, b = 0;
        for (int t = 0; t < 170 * Tps; t++)
        {
            match.Step();
            foreach (var e in match.Events.UnitSpawned)
            {
                if (e.BuildingId == drilled.Id) a++;
                if (e.BuildingId == plain.Id) b++;
            }
        }
        Assert.True(a > b, $"{a} against {b} spawns");
        Assert.InRange(a * 100, b * (100 + pct) - 150, b * (100 + pct) + 150);
    }

    [Fact]
    public void Every_level_costs_more_and_the_price_follows_the_price_of_the_building()
    {
        var match = NewMatch(TestData.WithoutCastleAttack());
        match.Debug.AddGold(0, 5000);
        var barracks = match.Place(0, "barracks", 20, 2);
        var stable = match.Place(0, "stable", 20, 14);
        var arms = match.Data.GetUpgrade("tempered_arms");
        var first = match.GetUpgradeOffer(0, barracks.Id, arms);
        Assert.Equal(barracks.Def.GoldCost * arms.Levels[0].GoldCostPct / 100, first.GoldCost);
        Assert.Equal(stable.Def.GoldCost * arms.Levels[0].GoldCostPct / 100, match.GetUpgradeOffer(0, stable.Id, arms).GoldCost);
        Assert.True(match.GetUpgradeOffer(0, stable.Id, arms).GoldCost > first.GoldCost);

        int spentBefore = barracks.GoldSpent;
        Research(match, 0, barracks, arms.Id);
        Assert.Equal(spentBefore + first.GoldCost, barracks.GoldSpent); // counts for the demolish refund
        var second = match.GetUpgradeOffer(0, barracks.Id, arms);
        Assert.Equal((1, barracks.Def.GoldCost * arms.Levels[1].GoldCostPct / 100, 0), (second.Level, second.GoldCost, second.SpecialCost));
        Assert.True(second.GoldCost > first.GoldCost);
        Research(match, 0, barracks, arms.Id);

        // The third level needs the tier 3 resource.
        var third = match.GetUpgradeOffer(0, barracks.Id, arms);
        Assert.Equal((2, arms.Levels[2].SpecialCost, CommandResult.NotEnoughSpecialResource), (third.Level, third.SpecialCost, third.Result));
        Assert.True(third.GoldCost > second.GoldCost);
        match.Debug.AddSpecial(0, third.SpecialCost);
        Research(match, 0, barracks, arms.Id);
        Assert.Equal(0, match.Players[0].Special);
        Assert.Equal(3, barracks.GetUpgradeLevel(arms));
        Assert.Equal(CommandResult.UpgradeAtMaxLevel, match.CanUpgrade(0, barracks.Id, arms.Id));
        Assert.Equal(CommandResult.UpgradeAtMaxLevel, match.Enqueue(new UpgradeBuildingCommand(0, barracks.Id, arms.Id)));
        Assert.Equal(3, match.Players[0].GetUpgradeLevel(arms)); // the highest level at any one building
        Assert.Equal(0, stable.GetUpgradeLevel(arms));
        Assert.Equal(first.GoldCost + second.GoldCost + third.GoldCost, match.Players[0].Stats.GoldSpentOnUpgrades);

        var unit = NextSpawn(match, barracks);
        Assert.Equal(unit.Def.Attack!.Damage * (100 + 3 * arms.Effects[0].Value) / 100, unit.AttackDamage);
    }

    [Fact]
    public void Two_buildings_can_work_on_the_same_track_at_once_and_each_keeps_its_own_levels()
    {
        var match = Rich();
        var first = match.Place(0, "barracks", 20, 2);
        var second = match.Place(0, "barracks", 20, 14);
        var arms = match.Data.GetUpgrade("tempered_arms");
        var mail = match.Data.GetUpgrade("plate_and_mail");
        Assert.Equal(CommandResult.Ok, match.Enqueue(new UpgradeBuildingCommand(0, first.Id, arms.Id)));
        Assert.Equal(CommandResult.Ok, match.Enqueue(new UpgradeBuildingCommand(0, second.Id, arms.Id)));
        match.Step();
        Assert.Same(arms, first.ActiveUpgrade);
        Assert.Same(arms, second.ActiveUpgrade);
        Assert.Equal(CommandResult.BuildingBusy, match.CanUpgrade(0, first.Id, mail.Id)); // one upgrade at a time per building
        match.Debug.FinishUpgrades();
        match.Step();
        Research(match, 0, first, mail.Id);
        Assert.Equal((1, 1), (first.GetUpgradeLevel(arms), first.GetUpgradeLevel(mail)));
        Assert.Equal((1, 0), (second.GetUpgradeLevel(arms), second.GetUpgradeLevel(mail)));
    }

    [Fact]
    public void Levels_are_lost_with_the_building_and_a_new_building_starts_plain()
    {
        var match = Rich();
        var barracks = match.Place(0, "barracks", 20, 2);
        var arms = match.Data.GetUpgrade("tempered_arms");
        Research(match, 0, barracks, arms.Id);
        var veteran = NextSpawn(match, barracks);

        match.Enqueue(new UpgradeBuildingCommand(0, barracks.Id, arms.Id)); // the second level is under way
        match.Step();
        match.Debug.Damage(barracks.Id, barracks.Hp);
        match.Step();
        Assert.False(barracks.IsAlive);
        Assert.True(veteran.IsAlive);
        Assert.Equal(115, veteran.DamagePct); // units on the field keep their stats

        var rebuilt = match.Place(0, "barracks", 20, 2);
        Assert.Equal(0, rebuilt.GetUpgradeLevel(arms));
        Assert.Equal(0, match.GetUpgradeOffer(0, rebuilt.Id, arms).Level);
        Assert.Equal(100, NextSpawn(match, rebuilt).DamagePct);
    }

    [Fact]
    public void Weapons_also_strengthen_the_healing_of_a_healer()
    {
        var match = Rich();
        var monastery = match.Place(0, "monastery", 20, 2);
        var arms = match.Data.GetUpgrade("tempered_arms");
        Research(match, 0, monastery, arms.Id);
        var monk = NextSpawn(match, monastery);
        var heal = monk.Def.Abilities.OfType<HealAbility>().Single();
        var wounded = match.Spawn(0, "knight", monk.X + 1500, monk.Y);
        match.Debug.Damage(wounded.Id, 600);
        var log = new EventLog().RunUntil(match, () => wounded.Hp > wounded.MaxHp - 600, 20 * Tps);
        Assert.Equal(heal.Amount * (100 + arms.Effects[0].Value) / 100, log.Healed.First(h => h.E.TargetId == wounded.Id).E.Amount);
    }

    [Fact]
    public void Levels_stay_with_the_building_when_it_is_turned_into_another_type()
    {
        // A specialisation for the test: the Barracks can become a hall that spawns Knights.
        var data = TestData.Patched(r =>
        {
            TestData.RemoveCastleAttacks(r);
            var hall = r.Building("barracks").Clone(("id", "test_hall"), ("name", "Test Hall"), ("placeable", false));
            hall["spawns"]!["unit"] = "knight";
            r["buildings.json"]["buildings"]!.AsArray().Add(hall);
            r["upgrades.json"]["upgrades"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject
            {
                ["id"] = "test_hall_upgrade", ["name"] = "Test Hall", ["race"] = "highmark", ["kind"] = "morph",
                ["at"] = "barracks", ["morphTo"] = "test_hall", ["timeMs"] = 5000,
                ["cost"] = new System.Text.Json.Nodes.JsonObject { ["gold"] = 100 },
            });
        });
        var hallDef = data.GetBuilding("test_hall");
        var arms = data.GetUpgrade("tempered_arms");
        var morph = data.GetUpgrade("test_hall_upgrade");
        Assert.Same(data.GetBuilding("barracks"), hallDef.BaseBuilding);
        Assert.Contains(arms, hallDef.Upgrades);         // the tracks of the building it was placed as
        Assert.DoesNotContain(morph, hallDef.Upgrades);  // but it cannot be specialised twice

        var match = NewMatch(data);
        match.Debug.AddGold(0, 5000);
        var barracks = match.Place(0, "barracks", 20, 2);
        Research(match, 0, barracks, arms.Id);
        Research(match, 0, barracks, arms.Id);
        Assert.False(barracks.IsMorphed);
        Research(match, 0, barracks, morph.Id);
        Assert.Same(hallDef, barracks.Def);
        Assert.True(barracks.IsMorphed);
        Assert.Equal(2, barracks.GetUpgradeLevel(arms));
        Assert.Equal(1, barracks.GetUpgradeLevel(morph));
        Assert.Equal(CommandResult.UpgradeNotAvailableHere, match.CanUpgrade(0, barracks.Id, morph.Id));

        var knight = NextSpawn(match, barracks);
        Assert.Equal("knight", knight.Def.Id);
        Assert.Equal(knight.Def.Attack!.Damage * (100 + 2 * arms.Effects[0].Value) / 100, knight.AttackDamage);

        // The track goes on where it was, at the price of the building as it was placed.
        var offer = match.GetUpgradeOffer(0, barracks.Id, arms);
        Assert.Equal((2, barracks.PlacedAs.GoldCost * arms.Levels[2].GoldCostPct / 100), (offer.Level, offer.GoldCost));
    }

    [Fact]
    public void CanUpgrade_says_why_an_upgrade_is_not_possible()
    {
        var match = NewMatch(TestData.WithoutCastleAttack());
        var barracks = match.Place(0, "barracks", 20, 2);
        var enemy = match.Place(1, "barracks", 20, 2);
        var market = match.Place(0, "market", 4, 2);
        var site = match.Place(0, "barracks", 20, 14, finish: false);
        const string arms = "tempered_arms";
        match.Debug.AddGold(0, -match.Players[0].Gold);

        Assert.Equal(CommandResult.InvalidPlayer, match.CanUpgrade(3, barracks.Id, arms));
        Assert.Equal(CommandResult.UnknownUpgrade, match.CanUpgrade(0, barracks.Id, "golden_spears"));
        Assert.Equal(CommandResult.UnknownBuilding, match.CanUpgrade(0, 99999, arms));
        Assert.Equal(CommandResult.NotYourBuilding, match.CanUpgrade(0, enemy.Id, arms));
        Assert.Equal(CommandResult.UpgradeNotAvailableHere, match.CanUpgrade(0, match.Players[0].Castle.Id, arms));
        Assert.Equal(CommandResult.UpgradeNotAvailableHere, match.CanUpgrade(0, market.Id, arms));
        Assert.Equal(CommandResult.UpgradeNotAvailableHere, match.CanUpgrade(0, barracks.Id, "barbed_growth")); // another race's
        Assert.Equal(CommandResult.BuildingNotComplete, match.CanUpgrade(0, site.Id, arms));
        Assert.Equal(CommandResult.NotEnoughGold, match.CanUpgrade(0, barracks.Id, arms));
        Assert.Equal(CommandResult.NotEnoughGold, match.GetUpgradeOffer(0, barracks.Id, match.Data.GetUpgrade(arms)).Result);
        Assert.Equal(CommandResult.UnknownBuilding, match.GetUpgradeOffer(0, 99999, match.Data.GetUpgrade(arms)).Result);
        match.Debug.AddGold(0, 1000);
        Assert.Equal(CommandResult.Ok, match.CanUpgrade(0, barracks.Id, arms));

        match.Enqueue(new UpgradeBuildingCommand(0, barracks.Id, arms));
        match.Step();
        Assert.Equal(CommandResult.BuildingBusy, match.CanUpgrade(0, barracks.Id, arms));
        Assert.Equal(CommandResult.BuildingBusy, match.Enqueue(new UpgradeBuildingCommand(0, barracks.Id, "drill_yard")));
    }
}
