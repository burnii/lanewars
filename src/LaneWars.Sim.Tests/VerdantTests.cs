using LaneWars.Sim;
using static LaneWars.Sim.Tests.MatchExtensions;

namespace LaneWars.Sim.Tests;

/// <summary>The rules of Verdant Choir from GAME_DESIGN.md section 5, on the real data.</summary>
public class VerdantTests
{
    /// <summary>Verdant (player 0) against Highmark (player 1), castles that do not shoot, dummy targets available.</summary>
    private static Match Quiet() => NewMatch(TestData.WithoutCastleAttack(), race0: "verdant", race1: "highmark");

    private static T Ability<T>(Unit unit) where T : AbilityDef => Assert.IsType<T>(Assert.Single(unit.Def.Abilities));

    // ---------------------------------------------------------------- Rootgrowth

    [Fact]
    public void Rootgrowth_follows_the_design_document()
    {
        var growth = TestData.Real.GetRace("verdant").Growth!;
        Assert.Equal(3 * 60 * Tps, growth.MatureAfterTicks); // mature after 3 minutes
        Assert.Equal(140, growth.YoungIntervalPct);          // saplings: spawn interval +40%
        Assert.Equal(115, growth.MatureSpeedPct);            // mature: 15% faster than normal
        Assert.Null(TestData.Real.GetRace("highmark").Growth);
    }

    [Fact]
    public void A_sapling_reports_its_growth_and_raises_an_event_when_it_matures()
    {
        var match = Quiet();
        var growth = match.Players[0].Race.Growth!;
        var site = match.Place(0, "bramble_nest", 8, 0, finish: false);
        Assert.Equal(0, site.MaturityPermille); // growing starts when the building is complete
        Assert.Equal(growth.MatureAfterTicks, site.TicksToMature);
        match.Debug.FinishConstruction();
        match.Step();
        var nest = site;
        Assert.True(nest.IsComplete);
        Assert.False(nest.IsMature);

        match.Run(growth.MatureAfterTicks / 2 - nest.AgeTicks);
        Assert.Equal(500, nest.MaturityPermille);
        Assert.Equal(growth.MatureAfterTicks / 2, nest.TicksToMature);

        var log = new EventLog().RunUntil(match, () => nest.IsMature, growth.MatureAfterTicks);
        var matured = Assert.Single(log.BuildingMatured).E;
        Assert.Equal((nest.Id, 0, "bramble_nest", nest.X, nest.Y), (matured.BuildingId, matured.Player, matured.Type.Id, matured.X, matured.Y));
        Assert.Equal(growth.MatureAfterTicks, nest.AgeTicks);
        Assert.Equal(1000, nest.MaturityPermille);
        Assert.Equal(0, nest.TicksToMature);

        // It happens once.
        log.Run(match, 10 * Tps);
        Assert.Single(log.BuildingMatured);
    }

    [Fact]
    public void Castles_and_buildings_of_a_race_without_growth_never_count_as_saplings()
    {
        var match = Quiet();
        var growth = match.Players[0].Race.Growth!;
        var barracks = match.Place(1, "barracks", 8, 0);
        var log = new EventLog().Run(match, growth.MatureAfterTicks + 5);
        foreach (var b in new[] { match.Players[0].Castle, match.Players[1].Castle, barracks })
        {
            Assert.Equal(1000, b.MaturityPermille);
            Assert.Equal(0, b.TicksToMature);
            Assert.False(b.IsMature);
        }
        Assert.Empty(log.BuildingMatured);
        Assert.Equal(100, barracks.SpawnSpeedPct);
    }

    [Fact]
    public void Every_verdant_building_grows_also_the_sap_well()
    {
        var match = Quiet();
        var growth = match.Players[0].Race.Growth!;
        var well = match.Place(0, "sap_well", 4, 0);
        var seed = match.Place(0, "ancient_seed", 8, 0);
        match.Debug.PauseSpawning(seed.Id, int.MaxValue / 2); // no Elder Walkers: they would end the round at the enemy castle
        var log = new EventLog().Run(match, growth.MatureAfterTicks + 2);
        Assert.True(well.IsMature);
        Assert.True(seed.IsMature);
        Assert.Equal(2, log.BuildingMatured.Count);
    }

    // ---------------------------------------------------------------- Sap

    [Fact]
    public void Mature_buildings_drip_sap_and_saplings_do_not()
    {
        var match = Quiet();
        var me = match.Players[0];
        var growth = me.Race.Growth!;
        Assert.Equal("sap", me.Race.SpecialResourceId);
        var nest = match.Place(0, "bramble_nest", 8, 0);
        match.Debug.PauseSpawning(nest.Id, int.MaxValue / 2); // no Thornlings: they would end the round at the enemy castle
        var drip = nest.Def.Produces!;
        Assert.True(drip.RequiresMature);

        // A second building placed later is still a sapling when the first one drips.
        match.Run(drip.IntervalTicks);
        var late = match.Place(0, "sap_well", 4, 0);
        var log = new EventLog().RunUntil(match, () => nest.IsMature, growth.MatureAfterTicks);
        Assert.Equal(0, me.Special);
        log.Run(match, drip.IntervalTicks);
        Assert.Equal(drip.Amount, me.Special);
        var produced = Assert.Single(log.ResourceProduced).E;
        Assert.Equal((0, nest.Id, drip.Amount, me.Special), (produced.Player, produced.BuildingId, produced.Amount, produced.Total));
        Assert.False(late.IsMature);

        // Once the second one is mature too, both drip.
        log.RunUntil(match, () => late.IsMature, growth.MatureAfterTicks);
        int before = me.Special;
        log.ResourceProduced.Clear();
        log.Run(match, drip.IntervalTicks);
        Assert.Equal(before + 2 * drip.Amount, me.Special);
        Assert.Contains(log.ResourceProduced, e => e.E.BuildingId == late.Id);
        Assert.Contains(log.ResourceProduced, e => e.E.BuildingId == nest.Id);
    }

    [Fact]
    public void Every_verdant_building_except_the_castle_drips_sap()
    {
        var race = TestData.Real.GetRace("verdant");
        foreach (var b in race.Buildings)
        {
            if (b.Category == BuildingCategory.Castle) Assert.Null(b.Produces);
            else Assert.True(b.Produces is { RequiresMature: true, Amount: > 0 }, b.Id);
        }
    }

    [Fact]
    public void Sap_is_stored_per_player_up_to_the_cap_of_the_race()
    {
        var match = Quiet();
        var me = match.Players[0];
        int cap = me.Race.SpecialResourceCap;
        Assert.True(cap >= 2, "the cap must at least allow an Ancient Seed");
        match.Step();
        Assert.Equal(cap, me.SpecialCap);
        Assert.Equal(0, match.Players[1].SpecialCap); // Highmark stores Stone only with a Quarry

        var well = match.Place(0, "sap_well", 4, 0);
        match.Run(me.Race.Growth!.MatureAfterTicks + well.Def.Produces!.IntervalTicks / 2);
        match.Debug.AddSpecial(0, cap - me.Special);
        int progress = well.ProductionProgressPermille;
        Assert.InRange(progress, 400, 600);
        match.Run(2 * well.Def.Produces.IntervalTicks);
        Assert.Equal(cap, me.Special);
        Assert.Equal(progress, well.ProductionProgressPermille); // the drip waits while the store is full
        match.Debug.AddSpecial(0, -1);
        match.Run(well.Def.Produces.IntervalTicks / 2 + 2);
        Assert.Equal(cap, me.Special); // and goes on where it stopped
    }

    [Fact]
    public void A_sap_well_raises_income_and_each_further_one_costs_more()
    {
        var match = Quiet();
        var me = match.Players[0];
        var def = match.Data.GetBuilding("sap_well");
        Assert.Equal(BuildingCategory.Economy, def.Category);
        Assert.True(def.Income > match.Data.Economy.IncomeForTier(1));
        Assert.True(def.GoldCostIncreasePerOwned > 0);
        match.Step();
        int income = me.Income;
        Assert.Equal(def.GoldCost, me.GetGoldCost(def));
        match.Place(0, "sap_well", 4, 0, finish: false);
        Assert.Equal(income, me.Income); // not before it is built
        Assert.Equal(def.GoldCost + def.GoldCostIncreasePerOwned, me.GetGoldCost(def));
        match.Debug.FinishConstruction();
        match.Run(2);
        Assert.Equal(income + def.Income, me.Income);
    }

    [Fact]
    public void An_ancient_seed_needs_sap()
    {
        var match = Quiet();
        match.Debug.AddGold(0, 1000);
        var cell = new Cell(8, 0);
        Assert.Equal(CommandResult.NotEnoughSpecialResource, match.CanPlace(0, "ancient_seed", cell));
        match.Debug.AddSpecial(0, 2);
        Assert.Equal(CommandResult.Ok, match.CanPlace(0, "ancient_seed", cell));
        match.Enqueue(new PlaceBuildingCommand(0, "ancient_seed", cell));
        match.Step();
        Assert.Equal(0, match.Players[0].Special);
    }

    // ---------------------------------------------------------------- units

    [Fact]
    public void A_thornling_returns_a_tenth_of_melee_damage_and_nothing_of_ranged_damage()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var thornling = match.Spawn(0, "thornling", x, y);
        var reflect = Ability<ReflectAbility>(thornling);
        Assert.Equal(10, reflect.Pct);
        Assert.True(reflect.MeleeOnly);
        var militia = match.Spawn(1, "militia", x + 1200, y);
        var archer = match.Spawn(1, "longbowman", x + 8000, y);

        var log = new EventLog().Run(match, 8 * Tps);
        var hits = log.DamageDealt.Where(d => d.E.TargetId == thornling.Id && d.E.SourceId == militia.Id).ToList();
        var returned = log.DamageDealt.Where(d => d.E.Flags.HasFlag(DamageFlags.Reflected)).ToList();
        Assert.NotEmpty(hits);
        Assert.Equal(hits.Count, returned.Count);
        foreach (var (_, back) in returned)
        {
            Assert.Equal(hits[0].E.Amount / 10, back.Amount);
            Assert.Equal((thornling.Id, militia.Id), (back.SourceId, back.TargetId));
        }
        Assert.Contains(log.DamageDealt, d => d.E.SourceId == archer.Id && d.E.TargetId == thornling.Id);
        Assert.Equal(archer.MaxHp, archer.Hp); // arrows come back to nobody
    }

    [Fact]
    public void A_seedcaster_shoots_pods_that_splash_a_little()
    {
        var attack = TestData.Real.GetUnit("seedcaster").Attack!;
        Assert.False(attack.IsMelee);
        Assert.Equal("seed_pod", attack.Projectile!.Id);
        Assert.InRange(attack.SplashRadiusMm, 500, 2000); // "small"
        Assert.InRange(attack.SplashPct, 1, 99);

        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var caster = match.Spawn(0, "seedcaster", x, y);
        var target = match.Spawn(1, "dummy_heavy", x + 5000, y);
        var beside = match.Spawn(1, "dummy_heavy", x + 5000 + attack.SplashRadiusMm, y + 300);
        var far = match.Spawn(1, "dummy_heavy", x + 5000, y + 2 * target.Radius + 2 * attack.SplashRadiusMm + 1000);
        match.RunUntil(() => target.Hp < target.MaxHp, 5 * Tps);
        int pct = match.Data.Combat.DamagePct(attack.AttackType, target.Def.ArmorType);
        Assert.Equal(attack.Damage * pct / 100, target.MaxHp - target.Hp);
        Assert.Equal(attack.Damage * attack.SplashPct / 100 * pct / 100, beside.MaxHp - beside.Hp);
        Assert.Equal(far.MaxHp, far.Hp);
        Assert.Equal(caster.MaxHp, caster.Hp);
    }

    [Fact]
    public void A_mossback_treant_regenerates_only_out_of_combat()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var treant = match.Spawn(0, "mossback_treant", x, y);
        var regen = Ability<RegenerationAbility>(treant);
        Assert.True(regen.OutOfCombatTicks > 0);
        match.Step();
        match.Debug.Damage(treant.Id, 500);
        int wounded = treant.Hp;

        match.Run(regen.OutOfCombatTicks);
        Assert.Equal(wounded, treant.Hp); // a hit counts as combat for a while
        var log = new EventLog().Run(match, regen.IntervalTicks);
        Assert.Equal(wounded + regen.Amount, treant.Hp);
        var healed = Assert.Single(log.Healed).E;
        Assert.Equal((treant.Id, treant.Id), (healed.SourceId, healed.TargetId));

        // Fighting stops it: an enemy that keeps hitting keeps it from healing.
        var militia = match.Spawn(1, "militia", x + 1200, y);
        log = new EventLog().RunUntil(match, () => treant.Hp < wounded, 5 * Tps);
        log.Healed.Clear();
        log.Run(match, regen.OutOfCombatTicks);
        Assert.True(militia.IsAlive);
        Assert.DoesNotContain(log.Healed, h => h.E.TargetId == treant.Id);
    }

    [Fact]
    public void A_bloom_oracle_heals_the_most_wounded_ally_every_six_seconds()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var oracle = match.Spawn(0, "bloom_oracle", x, y);
        var heal = Ability<HealAbility>(oracle);
        Assert.Equal(6 * Tps, heal.CooldownTicks);
        Assert.Equal(1, heal.MaxTargets);
        var scratched = match.Spawn(0, "thornling", x + 1500, y - 1500);
        var wounded = match.Spawn(0, "thornling", x + 1500, y + 1500);
        match.Debug.Damage(scratched.Id, 100);
        match.Debug.Damage(wounded.Id, 400);
        int scratchedHp = scratched.Hp, woundedHp = wounded.Hp;

        var log = new EventLog().RunUntil(match, () => wounded.Hp > woundedHp, heal.CooldownTicks + 5);
        var first = log.Healed.Where(h => h.E.SourceId == oracle.Id).ToList();
        Assert.Equal(wounded.Id, Assert.Single(first).E.TargetId); // one ally per cast: the most wounded
        Assert.Equal(woundedHp + heal.Amount, wounded.Hp);
        Assert.Equal(scratchedHp, scratched.Hp);
        Assert.Contains(log.AbilityTriggered, a => a.E.UnitId == oracle.Id && a.E.Ability.Type == "heal" && a.E.TargetId == wounded.Id);
        Assert.Equal(match.RoundTick, oracle.CastStartTick);

        int firstTick = match.Tick;
        log.RunUntil(match, () => log.Healed.Count(h => h.E.SourceId == oracle.Id) == 2, heal.CooldownTicks + 5);
        Assert.Equal(heal.CooldownTicks, match.Tick - firstTick);
    }

    [Fact]
    public void Bloom_oracles_do_not_heal_each_other_or_themselves()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var first = match.Spawn(0, "bloom_oracle", x, y);
        var second = match.Spawn(0, "bloom_oracle", x - 1500, y);
        var heal = Ability<HealAbility>(first);
        match.Debug.Damage(first.Id, 200);
        match.Debug.Damage(second.Id, 200);
        var log = new EventLog().Run(match, 3 * heal.CooldownTicks);
        Assert.Empty(log.Healed);
        Assert.Equal(second.MaxHp - 200, second.Hp);
    }

    // ---------------------------------------------------------------- Elder Walker: uproot

    [Fact]
    public void An_elder_walker_goes_for_a_building_in_sight_before_any_unit()
    {
        var match = Quiet();
        var farm = match.Place(1, "farm", 16, 0);
        var walker = match.Spawn(0, "elder_walker", farm.X - farm.HalfWidth - 6000, farm.Y);
        Assert.True(walker.Def.Attack!.PrefersBuildings);
        Assert.True(walker.Def.Attack.IsMelee);
        var soldier = match.Spawn(1, "dummy_heavy", walker.X + 2500, walker.Y + 2500); // much closer than the farm
        match.RunUntil(() => walker.TargetId != 0, Tps);
        Assert.Equal(farm.Id, walker.TargetId);
        Assert.True(walker.TargetIsBuilding);
        match.RunUntil(() => farm.Hp < farm.MaxHp, 15 * Tps);
        Assert.Equal(soldier.MaxHp, soldier.Hp);
    }

    [Fact]
    public void An_elder_walker_fights_units_when_no_building_is_in_sight()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var walker = match.Spawn(0, "elder_walker", x, y);
        var soldier = match.Spawn(1, "dummy_light", x + 3500, y);
        var log = new EventLog().RunUntil(match, () => soldier.Hp < soldier.MaxHp, 10 * Tps);
        var hit = log.DamageDealt.Single(d => d.E.TargetId == soldier.Id).E;
        var attack = walker.Def.Attack!;
        Assert.Equal(attack.Damage * match.Data.Combat.DamagePct(attack.AttackType, soldier.Def.ArmorType) / 100, hit.Amount);
        Assert.False(hit.Flags.HasFlag(DamageFlags.Empowered)); // the bonus is for buildings only
        Assert.DoesNotContain(log.AbilityTriggered, a => a.E.UnitId == walker.Id);
    }

    [Fact]
    public void An_elder_walker_uproots_a_building_bonus_damage_and_no_spawning_while_it_is_at_it()
    {
        var match = Quiet();
        var barracks = match.Place(1, "barracks", 16, 0);
        var walker = match.Spawn(0, "elder_walker", barracks.X - barracks.HalfWidth - 3000, barracks.Y);
        var uproot = Ability<UprootAbility>(walker);
        var attack = walker.Def.Attack!;
        Assert.True(uproot.BuildingDamagePct > 100);
        // Each hit must renew the pause before it runs out, or the building would spawn between two hits.
        Assert.True(uproot.SpawnPauseTicks > attack.IntervalTicks);

        var log = new EventLog().RunUntil(match, () => barracks.Hp < barracks.MaxHp, 10 * Tps);
        var hit = log.DamageDealt.Single(d => d.E.TargetId == barracks.Id).E;
        int fortified = match.Data.Combat.DamagePct(attack.AttackType, barracks.Def.ArmorType);
        Assert.Equal(150, fortified); // Siege against Fortified
        Assert.Equal(attack.Damage * uproot.BuildingDamagePct / 100 * fortified / 100, hit.Amount);
        Assert.True(hit.Flags.HasFlag(DamageFlags.Empowered));
        var triggered = Assert.Single(log.AbilityTriggered).E;
        Assert.Equal(("uproot", walker.Id, barracks.Id), (triggered.Ability.Type, triggered.UnitId, triggered.TargetId));
        Assert.Equal(uproot.SpawnPauseTicks, barracks.SpawnPauseTicks);
        Assert.Equal(0, barracks.SpawnSpeedPct);
        Assert.True(log.BuildingStatusChanged.Last(s => s.E.BuildingId == barracks.Id).E.IsPaused);

        // Until it falls, the barracks does not send out another soldier.
        log.UnitSpawned.Clear();
        log.RunUntil(match, () => !barracks.IsAlive, 60 * Tps);
        Assert.False(barracks.IsAlive);
        Assert.DoesNotContain(log.UnitSpawned, u => u.E.BuildingId == barracks.Id);
    }

    [Fact]
    public void A_building_spawns_again_once_the_elder_walker_is_gone()
    {
        var match = Quiet();
        var barracks = match.Place(1, "barracks", 16, 0);
        var walker = match.Spawn(0, "elder_walker", barracks.X - barracks.HalfWidth - 3000, barracks.Y);
        var uproot = Ability<UprootAbility>(walker);
        match.RunUntil(() => barracks.SpawnPauseTicks > 0, 10 * Tps);
        match.Debug.Damage(walker.Id, int.MaxValue / 2);
        var log = new EventLog().Run(match, uproot.SpawnPauseTicks + 1);
        Assert.Equal(0, barracks.SpawnPauseTicks);
        Assert.Equal(100, barracks.SpawnSpeedPct);
        Assert.False(log.BuildingStatusChanged.Last(s => s.E.BuildingId == barracks.Id).E.IsPaused);
        log.RunUntil(match, () => log.UnitSpawned.Count > 0, barracks.Def.SpawnIntervalTicks + 5);
        Assert.Contains(log.UnitSpawned, u => u.E.BuildingId == barracks.Id);
    }

    [Fact]
    public void The_castle_takes_the_bonus_damage_too()
    {
        var match = Quiet();
        var castle = match.Players[1].Castle;
        var walker = match.Spawn(0, "elder_walker", castle.X - castle.HalfWidth - 3000, castle.Y);
        var uproot = Ability<UprootAbility>(walker);
        var log = new EventLog().RunUntil(match, () => castle.Hp < castle.MaxHp, 10 * Tps);
        var hit = log.DamageDealt.Single(d => d.E.TargetId == castle.Id).E;
        Assert.Equal(walker.Def.Attack!.Damage * uproot.BuildingDamagePct / 100 * 150 / 100, hit.Amount);
        Assert.Equal(0, castle.SpawnPauseTicks);
    }

    // ---------------------------------------------------------------- castle and upgrades

    [Fact]
    public void The_verdant_castle_defends_itself_with_thorns()
    {
        var match = NewMatch(TestData.TwoRaces(), race0: "verdant", race1: "highmark");
        var castle = match.Players[0].Castle;
        var attack = castle.Def.Attack!;
        Assert.Equal("thorn", attack.Projectile!.Id);
        Assert.Equal(TargetFilter.UnitsOnly, attack.Targets);
        var intruder = match.Spawn(1, "dummy_heavy", castle.X + castle.HalfWidth + 6000, castle.Y);
        var log = new EventLog().RunUntil(match, () => intruder.Hp < intruder.MaxHp, 5 * Tps);
        Assert.Contains(log.ProjectileFired, p => p.E.Type.Id == "thorn");
        Assert.Equal(attack.Damage, intruder.MaxHp - intruder.Hp); // Chaos: 100% against every armor
    }

    [Fact]
    public void Every_verdant_research_upgrade_costs_sap()
    {
        var race = TestData.Real.GetRace("verdant");
        Assert.True(race.Upgrades.Count >= 4);
        foreach (var upgrade in race.Upgrades)
        {
            Assert.Equal(UpgradeKind.Research, upgrade.Kind);
            Assert.True(upgrade.SpecialCost > 0, upgrade.Id);
            Assert.True(upgrade.SpecialCost <= race.SpecialResourceCap, $"{upgrade.Id} could never be paid");
            Assert.Equal("verdant", upgrade.At.RaceId);
        }
    }

    private static Building Research(Match match, string upgradeId)
    {
        var upgrade = match.Data.GetUpgrade(upgradeId);
        match.Debug.AddGold(0, 5000);
        match.Debug.AddSpecial(0, upgrade.SpecialCost);
        var at = upgrade.At.Category == BuildingCategory.Castle ? match.Players[0].Castle : match.Place(0, upgrade.At.Id, 8, 0);
        int sap = match.Players[0].Special;
        Assert.Equal(CommandResult.Ok, match.Enqueue(new UpgradeBuildingCommand(0, at.Id, upgradeId)));
        match.Step();
        Assert.Equal(sap - upgrade.SpecialCost, match.Players[0].Special);
        match.Debug.FinishUpgrades();
        match.Step();
        Assert.Equal(1, match.Players[0].GetUpgradeLevel(upgrade));
        return at;
    }

    [Theory]
    [InlineData("barbed_thorns", "thornling")]
    [InlineData("heavy_pods", "seedcaster")]
    public void A_verdant_weapon_upgrade_raises_the_damage_of_its_unit(string upgradeId, string unitId)
    {
        var match = Quiet();
        var effect = Assert.Single(match.Data.GetUpgrade(upgradeId).Effects);
        Assert.Equal((UpgradeStat.DamagePct, unitId), (effect.Stat, effect.Unit!.Id));
        Research(match, upgradeId);
        var (x, y) = match.LaneCentre();
        var unit = match.Spawn(0, unitId, x, y);
        var target = match.Spawn(1, "dummy_heavy", x + 1500, y);
        var log = new EventLog().RunUntil(match, () => target.Hp < target.MaxHp, 5 * Tps);
        var attack = unit.Def.Attack!;
        int upgraded = attack.Damage * (100 + effect.Value) / 100;
        Assert.Equal(upgraded * match.Data.Combat.DamagePct(attack.AttackType, target.Def.ArmorType) / 100,
            log.DamageDealt.First(d => d.E.SourceId == unit.Id && d.E.TargetId == target.Id).E.Amount);
    }

    [Fact]
    public void Ironbark_makes_treants_take_less_damage()
    {
        var match = Quiet();
        var effect = Assert.Single(match.Data.GetUpgrade("ironbark").Effects);
        Assert.Equal((UpgradeStat.DamageTakenPct, "mossback_treant"), (effect.Stat, effect.Unit!.Id));
        Assert.True(effect.Value < 0);
        Research(match, "ironbark");
        var (x, y) = match.LaneCentre();
        var treant = match.Spawn(0, "mossback_treant", x, y);
        var militia = match.Spawn(1, "militia", x + 1500, y);
        var log = new EventLog().RunUntil(match, () => treant.Hp < treant.MaxHp, 5 * Tps);
        int normal = militia.Def.Attack!.Damage * match.Data.Combat.DamagePct(militia.Def.Attack.AttackType, treant.Def.ArmorType) / 100;
        Assert.Equal(normal * (100 + effect.Value) / 100, log.DamageDealt.First(d => d.E.TargetId == treant.Id).E.Amount);
    }

    [Fact]
    public void Living_walls_and_deep_roots_add_health_to_buildings()
    {
        var match = Quiet();
        var castle = match.Players[0].Castle;
        int castleHp = castle.MaxHp;
        var walls = Assert.Single(match.Data.GetUpgrade("living_walls").Effects);
        Research(match, "living_walls");
        Assert.Equal(castleHp * (100 + walls.Value) / 100, castle.MaxHp);
        Assert.Equal(castle.MaxHp, castle.Hp);

        var roots = Assert.Single(match.Data.GetUpgrade("deep_roots").Effects);
        Assert.True(roots.AllBuildings);
        var well = Research(match, "deep_roots");
        Assert.Equal(well.Def.Hp * (100 + roots.Value) / 100, well.MaxHp);
        Assert.Equal(castleHp * (100 + walls.Value + roots.Value) / 100, castle.MaxHp);
        Assert.Equal(match.Players[1].Castle.Def.Hp, match.Players[1].Castle.MaxHp); // not the enemy's
    }
}
