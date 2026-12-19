using System.Text.Json.Nodes;
using LaneWars.Sim;
using static LaneWars.Sim.Tests.MatchExtensions;

namespace LaneWars.Sim.Tests;

public class AbilityTests
{
    private static Match Quiet() => NewMatch(TestData.WithoutCastleAttack());

    private static GameData With(Action<Dictionary<string, JsonObject>> change) => TestData.Patched(r =>
    {
        r.Building("highmark_castle").Remove("attack");
        TestData.AddDummies(r);
        change(r);
    });

    // ---------------------------------------------------------------- Knight: charge

    [Fact]
    public void A_knights_first_hit_is_a_charge_for_double_damage()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var knight = match.Spawn(0, "knight", x, y);
        var target = match.Spawn(1, "dummy_heavy", x + 1500, y);
        var charge = Assert.IsType<ChargeAbility>(Assert.Single(knight.Def.Abilities));
        Assert.Equal(200, charge.DamagePct);
        Assert.True(knight.AbilityReady);

        var log = new EventLog().RunUntil(match, () => target.Hp < target.MaxHp, 5 * Tps);
        int normal = knight.Def.Attack!.Damage;
        var first = log.DamageDealt[0].E;
        Assert.Equal(2 * normal, first.Amount);
        Assert.True(first.Flags.HasFlag(DamageFlags.Empowered));
        Assert.False(knight.AbilityReady);
        var triggered = Assert.Single(log.AbilityTriggered).E;
        Assert.Equal(knight.Id, triggered.UnitId);
        Assert.Same(charge, triggered.Ability);
        Assert.Equal("charge", triggered.Ability.Id);
        Assert.Equal(target.Id, triggered.TargetId);

        log.RunUntil(match, () => log.DamageDealt.Count >= 3, 10 * Tps);
        Assert.Equal(normal, log.DamageDealt[1].E.Amount);
        Assert.Equal(normal, log.DamageDealt[2].E.Amount);
        Assert.False(log.DamageDealt[1].E.Flags.HasFlag(DamageFlags.Empowered));
        Assert.Single(log.AbilityTriggered);
    }

    [Fact]
    public void A_knight_charges_again_after_a_while_out_of_combat()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var knight = match.Spawn(0, "knight", x, y);
        var first = match.Spawn(1, "dummy_light", x + 1500, y);
        var charge = (ChargeAbility)knight.Def.Abilities[0];
        match.RunUntil(() => first.Hp < first.MaxHp, 5 * Tps);
        Assert.False(knight.AbilityReady);
        match.Debug.Damage(first.Id, first.Hp);

        // Nothing to fight: the charge comes back once the last attack is the recharge time ago.
        match.Run(charge.RechargeTicks - knight.Def.Attack!.WindupTicks - 3);
        Assert.False(knight.AbilityReady);
        match.Run(6);
        Assert.True(knight.AbilityReady);

        var second = match.Spawn(1, "dummy_heavy", knight.X + 1500, knight.Y);
        var log = new EventLog().RunUntil(match, () => second.Hp < second.MaxHp, 5 * Tps);
        Assert.Equal(2 * knight.Def.Attack.Damage, log.DamageDealt[0].E.Amount);
    }

    [Fact]
    public void A_knight_with_a_charge_ready_runs_faster_at_its_target()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var knight = match.Spawn(0, "knight", x, y);
        var charge = (ChargeAbility)knight.Def.Abilities[0];
        match.Run(3);
        Assert.Equal(knight.Def.MoveSpeed, knight.X - knight.PrevX); // no target: normal pace
        Assert.False(knight.IsCharging);

        match.Spawn(1, "dummy_heavy", knight.X + 8000, y);
        match.RunUntil(() => knight.TargetId != 0, Tps);
        match.Step();
        Assert.True(knight.IsCharging);
        Assert.Equal(knight.Def.MoveSpeed * charge.SpeedPct / 100, knight.X - knight.PrevX);
        match.RunUntil(() => knight.Action == UnitAction.Attacking, 5 * Tps);
        Assert.False(knight.IsCharging);
    }

    // ---------------------------------------------------------------- Monk: heal

    [Fact]
    public void A_monk_heals_wounded_soldiers_nearby()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var monk = match.Spawn(0, "monk", x, y);
        var heal = Assert.IsType<HealAbility>(Assert.Single(monk.Def.Abilities));
        var soldier = match.Spawn(0, "militia", x + 2000, y);
        match.Debug.Damage(soldier.Id, 200);
        int wounded = soldier.Hp;

        var log = new EventLog().RunUntil(match, () => soldier.Hp > wounded, heal.CooldownTicks + 5);
        Assert.Equal(wounded + heal.Amount, soldier.Hp);
        var healed = Assert.Single(log.Healed).E;
        Assert.Equal((monk.Id, soldier.Id, 0, heal.Amount, soldier.Hp), (healed.SourceId, healed.TargetId, healed.Player, healed.Amount, healed.NewHp));
        Assert.Equal((soldier.PrevX, soldier.PrevY), (healed.X, healed.Y)); // where the soldier stood when the heal landed
        var cast = Assert.Single(log.AbilityTriggered).E;
        Assert.Equal("heal", cast.Ability.Id);
        Assert.Equal(monk.Id, cast.UnitId);
        Assert.Equal(soldier.Id, cast.TargetId);
        Assert.Equal(match.RoundTick, monk.CastStartTick);
        Assert.Equal(heal.Amount, match.Players[0].Stats.HealingDone);
        Assert.Equal(heal.Amount, match.Players[0].Stats.GetHealing(monk.Def));

        // And again one cooldown later.
        int firstTick = match.Tick;
        log.RunUntil(match, () => log.Healed.Count == 2, heal.CooldownTicks + 5);
        Assert.Equal(heal.CooldownTicks, match.Tick - firstTick);
    }

    [Fact]
    public void A_monk_never_heals_above_full_health()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var monk = match.Spawn(0, "monk", x, y);
        var heal = (HealAbility)monk.Def.Abilities[0];
        var soldier = match.Spawn(0, "militia", x + 2000, y);
        match.Debug.Damage(soldier.Id, 5);
        var log = new EventLog().Run(match, 3 * heal.CooldownTicks);
        Assert.Equal(soldier.MaxHp, soldier.Hp);
        Assert.Equal(5, Assert.Single(log.Healed).E.Amount);
    }

    [Fact]
    public void A_monk_heals_the_most_wounded_first_and_only_so_many_at_once()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var monk = match.Spawn(0, "monk", x, y);
        var heal = (HealAbility)monk.Def.Abilities[0];
        var soldiers = new List<Unit>();
        for (int i = 0; i < heal.MaxTargets + 2; i++)
        {
            var s = match.Spawn(0, "militia", x + 1500 + 1000 * (i % 3), y - 2000 + 1000 * i);
            match.Debug.Damage(s.Id, 50 + 40 * i); // the later, the more wounded
            soldiers.Add(s);
        }
        var log = new EventLog().RunUntil(match, () => match.Events.Healed.Count > 0, heal.CooldownTicks + 5);
        Assert.Equal(heal.MaxTargets, log.Healed.Count);
        var healedIds = log.Healed.Select(h => h.E.TargetId).ToList();
        var expected = soldiers.AsEnumerable().Reverse().Take(heal.MaxTargets).Select(s => s.Id).ToList();
        Assert.Equal(expected, healedIds);
    }

    [Fact]
    public void A_monk_does_not_heal_siege_engines_other_monks_enemies_or_anyone_out_of_range()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var monk = match.Spawn(0, "monk", x, y);
        var heal = (HealAbility)monk.Def.Abilities[0];
        var trebuchet = match.Spawn(0, "trebuchet", x - 2500, y);
        var otherMonk = match.Spawn(0, "monk", x, y + 2000);
        var enemy = match.Spawn(1, "dummy_heavy", x + 6000, y);
        var farAway = match.Spawn(0, "dummy_medium", x - heal.RadiusMm - 3000, y - 4000);
        foreach (var u in new[] { monk, trebuchet, otherMonk, enemy, farAway }) match.Debug.Damage(u.Id, 100);
        var log = new EventLog().Run(match, 2 * heal.CooldownTicks);
        Assert.DoesNotContain(log.Healed, h => h.E.TargetId == trebuchet.Id);
        Assert.DoesNotContain(log.Healed, h => h.E.TargetId == otherMonk.Id);
        Assert.DoesNotContain(log.Healed, h => h.E.TargetId == monk.Id);
        Assert.DoesNotContain(log.Healed, h => h.E.TargetId == enemy.Id);
        Assert.DoesNotContain(log.Healed, h => h.E.TargetId == farAway.Id);
    }

    // ---------------------------------------------------------------- Trebuchet

    [Fact]
    public void A_trebuchet_cannot_hit_units_that_are_close()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var treb = match.Spawn(0, "trebuchet", x, y);
        var attack = treb.Def.Attack!;
        Assert.True(attack.MinRangeMm > 0);
        var close = match.Spawn(1, "dummy_heavy", x + attack.MinRangeMm - 2500, y + 3000);
        var log = new EventLog().Run(match, 2 * Tps); // long enough to see it, short enough that it has not rolled far past
        Assert.Empty(log.AttackStarted);
        Assert.Equal(close.MaxHp, close.Hp);
        Assert.Equal(0, treb.TargetId);
        Assert.Equal(UnitAction.Moving, treb.Action); // it rolls on toward the enemy castle
    }

    [Fact]
    public void A_trebuchet_hits_units_beyond_its_minimum_range()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var treb = match.Spawn(0, "trebuchet", x, y);
        var attack = treb.Def.Attack!;
        var target = match.Spawn(1, "dummy_heavy", x + attack.MinRangeMm + 4000, y);
        var log = new EventLog().RunUntil(match, () => target.Hp < target.MaxHp, attack.IntervalTicks + 3 * Tps);
        Assert.Equal("boulder", log.ProjectileFired[0].E.Type.Id);
        Assert.Equal(attack.Damage, log.DamageDealt[0].E.Amount);
    }

    [Fact]
    public void A_trebuchet_out_ranges_everything_against_buildings()
    {
        var match = Quiet();
        var treb0 = match.Data.GetUnit("trebuchet").Attack!;
        Assert.True(treb0.RangeVsBuildingsMm > treb0.RangeMm);
        foreach (var unit in match.Data.Units)
            if (unit.Attack != null) Assert.True(treb0.RangeVsBuildingsMm >= unit.Attack.RangeVsBuildingsMm);
        Assert.True(treb0.RangeVsBuildingsMm > TestData.Real.GetBuilding("highmark_castle").Attack!.RangeMm); // also the castle's arrows

        var castle = match.Players[1].Castle;
        int distance = treb0.RangeVsBuildingsMm - 1000;
        var treb = match.Spawn(0, "trebuchet", castle.X - castle.HalfWidth - distance, castle.Y);
        int startX = treb.X;
        var log = new EventLog().RunUntil(match, () => castle.Hp < castle.MaxHp, treb0.IntervalTicks + 5 * Tps);
        Assert.Equal(startX, treb.X); // it never had to move closer
        Assert.Equal(treb0.Damage * 150 / 100, log.DamageDealt[0].E.Amount);
        Assert.True(log.ProjectileHit[0].E.TargetIsBuilding);
    }

    [Fact]
    public void A_trebuchet_prefers_a_building_over_a_unit()
    {
        var match = Quiet();
        var farm = match.Place(1, "farm", 16, 0);
        var treb = match.Spawn(0, "trebuchet", farm.X - farm.HalfWidth - 12000, farm.Y);
        var soldier = match.Spawn(1, "dummy_heavy", treb.X + 8000, treb.Y + 3000); // closer than the farm, and in range
        match.RunUntil(() => treb.TargetId != 0, Tps);
        Assert.Equal(farm.Id, treb.TargetId);
        Assert.True(treb.TargetIsBuilding);
        match.RunUntil(() => farm.Hp < farm.MaxHp, 10 * Tps);
        Assert.Equal(soldier.MaxHp, soldier.Hp);
    }

    [Fact]
    public void A_boulder_lands_where_it_was_aimed_and_splashes_half_damage_around()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var treb = match.Spawn(0, "trebuchet", x, y);
        var attack = treb.Def.Attack!;
        Assert.False(attack.Projectile!.Homing);
        var target = match.Spawn(1, "dummy_heavy", x + 10000, y);
        var beside = match.Spawn(1, "dummy_heavy", x + 12200, y + 1500);   // further away, inside the splash
        var outside = match.Spawn(1, "dummy_heavy", x + 14000, y + 5000);
        var friend = match.Spawn(0, "dummy_light", x + 10000, y - 1100);    // own units are never hurt
        match.Debug.Damage(friend.Id, 1);
        var log = new EventLog().RunUntil(match, () => target.Hp < target.MaxHp, attack.IntervalTicks + 3 * Tps);

        var fired = log.ProjectileFired[0].E;
        var hit = log.ProjectileHit[0].E;
        Assert.Equal((fired.TargetX, fired.TargetY), (hit.X, hit.Y));
        Assert.Equal(attack.SplashRadiusMm, hit.SplashRadiusMm);
        Assert.Equal(attack.Damage, target.MaxHp - target.Hp);
        Assert.Equal(attack.Damage * attack.SplashPct / 100, beside.MaxHp - beside.Hp);
        Assert.Equal(outside.MaxHp, outside.Hp);
        Assert.Equal(friend.MaxHp - 1, friend.Hp);
        var splash = log.DamageDealt.Single(d => d.E.TargetId == beside.Id).E;
        Assert.True(splash.Flags.HasFlag(DamageFlags.Splash));
        Assert.False(log.DamageDealt.Single(d => d.E.TargetId == target.Id).E.Flags.HasFlag(DamageFlags.Splash));
    }

    // ---------------------------------------------------------------- generic mechanics for the next races

    [Fact]
    public void Regeneration_restores_health_only_out_of_combat()
    {
        var data = With(r => r.Unit("militia")["abilities"] = TestData.Abilities(
            new JsonObject { ["type"] = "regeneration", ["amount"] = 10, ["intervalMs"] = 1000, ["outOfCombatMs"] = 4000 }));
        var match = NewMatch(data);
        var (x, y) = match.LaneCentre();
        var unit = match.Spawn(0, "militia", x, y);
        match.Run(1);
        match.Debug.Damage(unit.Id, 100);
        int wounded = unit.Hp;

        var log = new EventLog().Run(match, 4 * Tps);
        Assert.Equal(wounded, unit.Hp); // still "in combat" for four seconds after the hit
        log.Run(match, Tps);
        Assert.Equal(wounded + 10, unit.Hp);
        var healed = Assert.Single(log.Healed).E;
        Assert.Equal(unit.Id, healed.SourceId);
        Assert.Equal(unit.Id, healed.TargetId);
        log.Run(match, 3 * Tps);
        Assert.Equal(wounded + 40, unit.Hp);

        match.Debug.Damage(unit.Id, 1); // hit again: the clock starts over
        int after = unit.Hp;
        match.Run(4 * Tps);
        Assert.Equal(after, unit.Hp);
        match.Run(20 * Tps);
        Assert.Equal(unit.MaxHp, unit.Hp);
    }

    [Fact]
    public void Reflection_returns_part_of_melee_damage_to_the_attacker()
    {
        var data = With(r => r.Unit("dummy_medium")["abilities"] = TestData.Abilities(
            new JsonObject { ["type"] = "reflect", ["pct"] = 10, ["meleeOnly"] = true }));
        var match = NewMatch(data);
        var (x, y) = match.LaneCentre();
        var militia = match.Spawn(0, "militia", x, y);
        var archer = match.Spawn(0, "longbowman", x - 6000, y);
        var thorny = match.Spawn(1, "dummy_medium", x + 1200, y);

        var log = new EventLog().RunUntil(match, () => militia.Hp < militia.MaxHp, 5 * Tps);
        var hit = log.DamageDealt.First(d => d.E.TargetId == thorny.Id && d.E.SourceId == militia.Id).E;
        var back = log.DamageDealt.Single(d => d.E.TargetId == militia.Id).E;
        Assert.Equal(hit.Amount / 10, back.Amount);
        Assert.True(back.Flags.HasFlag(DamageFlags.Reflected));
        Assert.Equal(thorny.Id, back.SourceId);
        Assert.Equal(militia.MaxHp - back.Amount, militia.Hp);

        log.RunUntil(match, () => log.DamageDealt.Any(d => d.E.SourceId == archer.Id), 5 * Tps);
        log.Run(match, 5 * Tps);
        Assert.Equal(archer.MaxHp, archer.Hp); // arrows are not reflected
    }

    [Fact]
    public void A_death_burst_damages_enemies_around_the_dying_unit()
    {
        var data = With(r => r.Unit("dummy_light")["abilities"] = TestData.Abilities(
            new JsonObject { ["type"] = "death_burst", ["id"] = "burning_slag", ["damage"] = 60, ["radiusMm"] = 2500, ["attackType"] = "chaos" }));
        var match = NewMatch(data);
        var (x, y) = match.LaneCentre();
        var brute = match.Spawn(1, "dummy_light", x, y);
        var near = match.Spawn(0, "dummy_heavy", x - 2000, y);
        var far = match.Spawn(0, "dummy_heavy", x - 6000, y);
        var ally = match.Spawn(1, "dummy_heavy", x + 1500, y);
        match.Step();
        match.Debug.Damage(brute.Id, brute.Hp);
        Assert.Equal(near.MaxHp - 60, near.Hp);
        Assert.Equal(far.MaxHp, far.Hp);
        Assert.Equal(ally.MaxHp, ally.Hp);
        var burst = match.Events.DamageDealt.AsSpan().ToArray().Single(d => d.TargetId == near.Id);
        Assert.True(burst.Flags.HasFlag(DamageFlags.Ability));
        Assert.Equal("burning_slag", match.Events.AbilityTriggered[0].Ability.Id);
        Assert.Equal("death_burst", match.Events.AbilityTriggered[0].Ability.Type);
    }

    [Fact]
    public void Splash_from_a_homing_shot_hits_the_units_around_the_target()
    {
        var match = NewMatch(TestData.TwoRaces(), race0: "verdant", race1: "highmark");
        var (x, y) = match.LaneCentre();
        var caster = match.Spawn(0, "seedcaster", x, y);
        var attack = caster.Def.Attack!;
        var target = match.Spawn(1, "dummy_fortified", x + 5000, y);
        var beside = match.Spawn(1, "dummy_fortified", x + 6400, y + 400);
        match.RunUntil(() => target.Hp < target.MaxHp, 5 * Tps);
        int direct = attack.Damage * 35 / 100;
        int splash = attack.Damage * attack.SplashPct / 100 * 35 / 100;
        Assert.Equal(direct, target.MaxHp - target.Hp);
        Assert.Equal(splash, beside.MaxHp - beside.Hp);
    }

    /// <summary>Counts hook calls, so the test sees that every hook an ability can use is really called.</summary>
    private sealed class ProbeAbility : AbilityDef
    {
        public int Spawned, Ticks, HitsDealt, Damaged, Deaths, Modified;
        public int LastHitAmount;

        internal override void OnSpawn(Match match, Unit unit, int slot) => Spawned++;
        internal override void OnTick(Match match, Unit unit, int slot) => Ticks++;
        internal override int ModifyAttackDamage(Match match, Unit unit, int slot, int damage, Unit? targetUnit, Building? targetBuilding, ref DamageFlags flags)
        {
            Modified++;
            return damage + 7;
        }
        internal override void OnHitDealt(Match match, Unit unit, int slot, in HitInfo hit)
        {
            HitsDealt++;
            LastHitAmount = hit.Amount;
        }
        internal override void OnDamaged(Match match, Unit unit, int slot, in HitInfo hit) => Damaged++;
        internal override void OnDeath(Match match, Unit unit, int slot) => Deaths++;
    }

    [Fact]
    public void A_new_mechanic_only_needs_a_class_with_the_hooks_it_uses()
    {
        ProbeAbility? probe = null;
        AbilityFactory.Register("test_probe", (_, _) => probe = new ProbeAbility());
        var data = With(r => r.Unit("militia")["abilities"] = TestData.Abilities(new JsonObject { ["type"] = "test_probe" }));
        Assert.NotNull(probe);
        var match = NewMatch(data);
        var (x, y) = match.LaneCentre();
        var unit = match.Spawn(0, "militia", x, y);
        var target = match.Spawn(1, "dummy_heavy", x + 1200, y);
        Assert.Equal(1, probe!.Spawned);

        match.RunUntil(() => target.Hp < target.MaxHp, 5 * Tps);
        Assert.Equal(match.Tick, probe.Ticks);
        Assert.Equal(1, probe.Modified);
        Assert.Equal(1, probe.HitsDealt);
        Assert.Equal(unit.Def.Attack!.Damage + 7, probe.LastHitAmount); // on-hit sees the modified damage
        Assert.Equal(0, probe.Damaged);

        match.Debug.Damage(unit.Id, 10);
        Assert.Equal(1, probe.Damaged);
        Assert.Equal(0, probe.Deaths);
        match.Debug.Damage(unit.Id, unit.Hp);
        Assert.Equal(2, probe.Damaged);
        Assert.Equal(1, probe.Deaths);
    }
}
