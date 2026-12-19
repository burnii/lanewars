using LaneWars.Sim;
using static LaneWars.Sim.Tests.MatchExtensions;

namespace LaneWars.Sim.Tests;

public class CombatTests
{
    private static Match Quiet(ulong seed = 1) => NewMatch(TestData.WithoutCastleAttack(), seed);

    /// <summary>Two units facing each other in the open lane, close enough to fight at once.</summary>
    private static (Unit Attacker, Unit Target) Duel(Match match, string attacker, string target, int gapMm = 300)
    {
        var (x, y) = match.LaneCentre();
        var a = match.Spawn(0, attacker, x, y);
        var t = match.Spawn(1, target, x + a.Def.RadiusMm + match.Data.GetUnit(target).RadiusMm + gapMm, y);
        return (a, t);
    }

    [Theory]
    [InlineData("militia", "light", 100)]
    [InlineData("militia", "medium", 150)]
    [InlineData("militia", "heavy", 100)]
    [InlineData("militia", "fortified", 70)]
    [InlineData("longbowman", "light", 200)]
    [InlineData("longbowman", "medium", 75)]
    [InlineData("longbowman", "heavy", 90)]
    [InlineData("longbowman", "fortified", 35)]
    [InlineData("monk", "light", 125)]
    [InlineData("monk", "medium", 75)]
    [InlineData("monk", "heavy", 200)]
    [InlineData("monk", "fortified", 35)]
    [InlineData("trebuchet", "light", 100)]
    [InlineData("trebuchet", "medium", 50)]
    [InlineData("trebuchet", "heavy", 100)]
    [InlineData("trebuchet", "fortified", 150)]
    public void An_attack_deals_its_damage_times_the_matrix_entry(string attackerId, string armor, int pct)
    {
        var match = Quiet();
        int gap = match.Data.GetUnit(attackerId).Attack!.MinRangeMm + 300;
        var (attacker, target) = Duel(match, attackerId, "dummy_" + armor, gap);
        int hpBefore = target.Hp;
        var log = new EventLog().RunUntil(match, () => target.Hp < hpBefore, 5 * Tps);
        var hit = log.DamageDealt.First(d => d.E.TargetId == target.Id).E;
        int expected = attacker.Def.Attack!.Damage * pct / 100;
        Assert.Equal(pct, hit.EffectivenessPct);
        Assert.Equal(expected, hit.Amount);
        Assert.Equal(hpBefore - expected, hit.RemainingHp);
        Assert.Equal(attacker.Id, hit.SourceId);
        Assert.Equal(0, hit.SourcePlayer);
        Assert.Equal(1, hit.TargetPlayer);
        Assert.False(hit.TargetIsBuilding);
        Assert.Equal(attacker.Def.Attack.AttackType, hit.AttackType);
        Assert.Equal(target.Def.ArmorType, hit.ArmorType);
    }

    [Theory]
    [InlineData("militia", 70)]
    [InlineData("longbowman", 35)]
    [InlineData("monk", 35)]
    [InlineData("trebuchet", 150)]
    public void Buildings_take_damage_as_fortified_armor(string attackerId, int pct)
    {
        var match = Quiet();
        var building = match.Place(1, "farm", 16, 0);
        var def = match.Data.GetUnit(attackerId);
        int distance = def.Attack!.MinRangeMm > 0 ? def.Attack.MinRangeMm + 4000 : def.RadiusMm + 200;
        var attacker = match.Spawn(0, attackerId, building.X - building.HalfWidth - distance, building.Y);
        var log = new EventLog().RunUntil(match, () => building.Hp < building.MaxHp, 10 * Tps);
        var hit = log.DamageDealt.First(d => d.E.TargetId == building.Id).E;
        Assert.True(hit.TargetIsBuilding);
        Assert.Equal(pct, hit.EffectivenessPct);
        Assert.Equal(def.Attack.Damage * pct / 100, hit.Amount);
        Assert.Equal(attacker.Id, hit.SourceId);
        Assert.Equal(building.MaxHp - hit.Amount, building.Hp);
    }

    [Fact]
    public void Damage_never_drops_below_the_minimum()
    {
        var data = TestData.Patched(r =>
        {
            r.Building("highmark_castle").Remove("attack");
            r["combat.json"]["matrix"]!["normal"]!["medium"] = 0;
        });
        var match = NewMatch(data);
        var (_, target) = Duel(match, "militia", "militia");
        var log = new EventLog().RunUntil(match, () => target.Hp < target.MaxHp, 5 * Tps);
        Assert.Equal(data.Combat.MinimumDamage, log.DamageDealt[0].E.Amount);
        Assert.Equal(1, data.Combat.MinimumDamage);
    }

    [Fact]
    public void A_melee_attack_lands_after_its_windup_and_repeats_at_its_interval()
    {
        var match = Quiet();
        var (attacker, target) = Duel(match, "knight", "dummy_heavy");
        var attack = attacker.Def.Attack!;
        var log = new EventLog().Run(match, 3 * attack.IntervalTicks + attack.WindupTicks + 5);
        var starts = log.AttackStarted.Where(a => a.E.AttackerId == attacker.Id).ToList();
        var hits = log.DamageDealt.Where(d => d.E.SourceId == attacker.Id).ToList();
        Assert.True(starts.Count >= 3);
        Assert.Equal(attack.WindupTicks, hits[0].Tick - starts[0].Tick);
        Assert.Equal(attack.IntervalTicks, starts[1].Tick - starts[0].Tick);
        Assert.Equal(attack.IntervalTicks, starts[2].Tick - starts[1].Tick);
        var first = starts[0].E;
        Assert.False(first.AttackerIsBuilding);
        Assert.False(first.IsRanged);
        Assert.Equal(target.Id, first.TargetId);
        Assert.Equal(attack.WindupTicks, first.WindupTicks);
        Assert.Empty(log.ProjectileFired.Where(p => p.E.SourceId == attacker.Id));
    }

    [Fact]
    public void A_unit_reports_what_it_is_doing_for_its_animation()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var attacker = match.Spawn(0, "militia", x - 4000, y);
        var target = match.Spawn(1, "dummy_heavy", x, y);
        Assert.Equal(-1, attacker.AttackStartTick);
        match.Step();
        Assert.Equal(UnitAction.Moving, attacker.Action);
        Assert.Equal(target.Id, attacker.TargetId);
        Assert.False(attacker.TargetIsBuilding);
        Assert.True(attacker.FacingX > 0);

        match.RunUntil(() => attacker.Action == UnitAction.Attacking, 5 * Tps);
        Assert.Equal(match.RoundTick, attacker.AttackStartTick);
        int started = attacker.AttackStartTick;
        match.Run(attacker.Def.Attack!.WindupTicks);
        Assert.Equal(UnitAction.Idle, attacker.Action); // swing done, waiting for the next one
        Assert.Equal(started, attacker.AttackStartTick);
        match.RunUntil(() => attacker.Action == UnitAction.Attacking, 5 * Tps);
        Assert.Equal(started + attacker.Def.Attack.IntervalTicks, attacker.AttackStartTick);
    }

    [Fact]
    public void A_ranged_attack_fires_a_projectile_that_deals_the_damage_on_arrival()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var archer = match.Spawn(0, "longbowman", x, y);
        var target = match.Spawn(1, "dummy_heavy", x + 9000, y);
        var attack = archer.Def.Attack!;
        var log = new EventLog().RunUntil(match, () => target.Hp < target.MaxHp, 5 * Tps);

        var start = log.AttackStarted.First(a => a.E.AttackerId == archer.Id);
        Assert.True(start.E.IsRanged);
        var fired = Assert.Single(log.ProjectileFired);
        Assert.Equal(attack.WindupTicks, fired.Tick - start.Tick);
        Assert.Equal("arrow", fired.E.Type.Id);
        Assert.Equal(archer.Id, fired.E.SourceId);
        Assert.False(fired.E.SourceIsBuilding);
        Assert.Equal(target.Id, fired.E.TargetId);
        Assert.Equal((archer.X, archer.Y), (fired.E.X, fired.E.Y));

        var hit = Assert.Single(log.ProjectileHit);
        Assert.Equal(fired.E.ProjectileId, hit.E.ProjectileId);
        Assert.Equal(target.Id, hit.E.TargetId);
        Assert.Equal(fired.E.FlightTicks, hit.Tick - fired.Tick);
        Assert.True(hit.Tick > fired.Tick); // the arrow needs time to fly
        var damage = Assert.Single(log.DamageDealt);
        Assert.Equal(hit.Tick, damage.Tick);
        Assert.Equal(archer.Id, damage.E.SourceId);
    }

    [Fact]
    public void A_projectile_in_flight_is_part_of_the_state()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var archer = match.Spawn(0, "longbowman", x, y);
        var target = match.Spawn(1, "dummy_heavy", x + 9000, y);
        match.RunUntil(() => match.Projectiles.Count > 0, 5 * Tps);
        var p = match.Projectiles[0];
        Assert.Equal(archer.Id, p.SourceId);
        Assert.Equal(target.Id, p.TargetId);
        Assert.Equal((archer.X, archer.Y), (p.StartX, p.StartY));
        Assert.Equal(0, p.Player);
        int lastX = p.X;
        match.Step();
        Assert.Equal(lastX, p.PrevX);
        Assert.True(p.X > lastX);
        Assert.Equal(p.Def.Speed, p.X - p.PrevX);
        match.RunUntil(() => match.Projectiles.Count == 0, 5 * Tps);
        Assert.False(p.IsAlive);
    }

    [Fact]
    public void An_arrow_whose_target_died_lands_without_hurting_anyone()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        match.Spawn(0, "longbowman", x, y);
        var target = match.Spawn(1, "dummy_heavy", x + 9000, y);
        var log = new EventLog().RunUntil(match, () => match.Projectiles.Count > 0, 5 * Tps);
        match.Debug.Damage(target.Id, target.Hp);
        log.RunUntil(match, () => log.ProjectileHit.Count > 0, 5 * Tps);
        Assert.Equal(0, log.ProjectileHit[0].E.TargetId);
        Assert.DoesNotContain(log.DamageDealt, d => d.E.SourceId != 0);
    }

    [Fact]
    public void A_unit_attacks_the_nearest_enemy()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var archer = match.Spawn(0, "longbowman", x, y);
        var far = match.Spawn(1, "dummy_heavy", x + 9000, y);
        var near = match.Spawn(1, "dummy_heavy", x + 5000, y + 2500);
        match.RunUntil(() => archer.TargetId != 0, Tps);
        Assert.Equal(near.Id, archer.TargetId);
        match.RunUntil(() => near.Hp < near.MaxHp, 5 * Tps);
        Assert.Equal(far.MaxHp, far.Hp);
    }

    [Fact]
    public void A_unit_ignores_enemies_beyond_its_acquisition_range_and_walks_on()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var militia = match.Spawn(0, "militia", x - 20000, y);
        var enemy = match.Spawn(1, "dummy_heavy", x + 20000, y); // 40 m away
        match.Step();
        Assert.Equal(0, militia.TargetId);
        Assert.Equal(UnitAction.Moving, militia.Action);
        match.RunUntil(() => militia.TargetId == enemy.Id, 20 * Tps);
        int gap = Math.Abs(enemy.X - militia.X) - militia.Def.RadiusMm - enemy.Def.RadiusMm;
        Assert.InRange(gap, militia.Def.AcquisitionRangeMm - 2000, militia.Def.AcquisitionRangeMm);
    }

    [Fact]
    public void A_unit_with_no_health_left_dies_and_leaves_the_state()
    {
        var match = Quiet();
        var (attacker, target) = Duel(match, "knight", "longbowman");
        int id = target.Id;
        var log = new EventLog().RunUntil(match, () => !target.IsAlive, 30 * Tps);
        Assert.Equal(0, target.Hp);
        Assert.Null(match.Units.Find(id));
        var died = Assert.Single(log.UnitDied).E;
        Assert.Equal(id, died.UnitId);
        Assert.Equal(1, died.Player);
        Assert.Equal("longbowman", died.Type.Id);
        Assert.Equal(attacker.Id, died.KillerId);
        Assert.Equal(0, died.KillerPlayer);
        Assert.Equal(attacker.Def.Attack!.AttackType, died.AttackType);
        Assert.Equal((target.X, target.Y), (died.X, died.Y));
        var last = log.DamageDealt.Last(d => d.E.TargetId == id).E;
        Assert.True(last.Flags.HasFlag(DamageFlags.Killed));
        Assert.Equal(0, last.RemainingHp);
        Assert.Equal(0, attacker.TargetId); // and its killer looks for something else
    }

    [Fact]
    public void Units_never_attack_their_own_side()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var a = match.Spawn(0, "militia", x, y);
        var b = match.Spawn(0, "longbowman", x + 1200, y);
        var log = new EventLog().Run(match, 5 * Tps);
        Assert.Empty(log.AttackStarted);
        Assert.Equal(a.MaxHp, a.Hp);
        Assert.Equal(b.MaxHp, b.Hp);
    }

    [Fact]
    public void Units_attack_the_enemy_castle_when_they_reach_it()
    {
        var match = Quiet();
        var castle = match.Players[1].Castle;
        var militia = match.Spawn(0, "militia", castle.X - castle.HalfWidth - 3000, castle.Y);
        var log = new EventLog().RunUntil(match, () => castle.Hp < castle.MaxHp, 10 * Tps);
        Assert.Equal(castle.Id, militia.TargetId);
        Assert.True(militia.TargetIsBuilding);
        var hit = log.DamageDealt[0].E;
        Assert.Equal(militia.Def.Attack!.Damage * 70 / 100, hit.Amount);
        Assert.Equal(hit.Amount, match.Players[0].Stats.DamageToCastle);
        var start = log.AttackStarted[0].E;
        Assert.True(start.TargetIsBuilding);
        Assert.Equal(castle.Id, start.TargetId);
    }

    [Fact]
    public void A_unit_fights_enemy_units_before_it_turns_on_buildings()
    {
        var match = Quiet();
        var farm = match.Place(1, "farm", 16, 0);
        var militia = match.Spawn(0, "militia", farm.X - farm.HalfWidth - 600, farm.Y);
        var guard = match.Spawn(1, "dummy_light", farm.X - farm.HalfWidth - 600, farm.Y + 3000);
        match.RunUntil(() => militia.TargetId != 0, Tps);
        Assert.Equal(guard.Id, militia.TargetId);
        match.Debug.Damage(guard.Id, guard.Hp - 60);
        match.RunUntil(() => !guard.IsAlive, 20 * Tps);
        Assert.Equal(farm.MaxHp, farm.Hp);
        match.RunUntil(() => farm.Hp < farm.MaxHp, 10 * Tps);
    }

    [Fact]
    public void The_castle_shoots_enemy_units_in_range()
    {
        var match = NewMatch();
        var castle = match.Players[0].Castle;
        var attack = castle.Def.Attack!;
        var enemy = match.Spawn(1, "trebuchet", castle.X + castle.HalfWidth + attack.RangeMm - 1000, castle.Y);
        var log = new EventLog().RunUntil(match, () => enemy.Hp < enemy.MaxHp, 5 * Tps);
        var start = log.AttackStarted.First(a => a.E.AttackerIsBuilding).E;
        Assert.Equal(castle.Id, start.AttackerId);
        Assert.Equal(enemy.Id, start.TargetId);
        Assert.True(start.IsRanged);
        var fired = log.ProjectileFired.First(p => p.E.SourceIsBuilding).E;
        Assert.Equal(castle.Id, fired.SourceId);
        var hit = log.DamageDealt.First(d => d.E.TargetId == enemy.Id).E;
        Assert.Equal(castle.Id, hit.SourceId);
        int pct = match.Data.Combat.DamagePct(attack.AttackType, enemy.Def.ArmorType);
        Assert.Equal(attack.Damage * pct / 100, hit.Amount);
        Assert.Equal(enemy.Id, castle.TargetId);
    }

    [Fact]
    public void The_castle_leaves_units_out_of_range_alone()
    {
        var match = NewMatch();
        var castle = match.Players[0].Castle;
        int range = castle.Def.Attack!.RangeMm;
        // A Trebuchet out-ranges the castle against buildings: it stands still out there and bombards it.
        var treb = match.Spawn(1, "trebuchet", castle.X + castle.HalfWidth + range + 6000, castle.Y);
        var log = new EventLog().Run(match, 20 * Tps);
        Assert.Equal(treb.MaxHp, treb.Hp);
        Assert.DoesNotContain(log.AttackStarted, a => a.E.AttackerIsBuilding);
        Assert.True(castle.Hp < castle.MaxHp);
    }

    [Fact]
    public void Damage_statistics_are_counted_per_unit_type()
    {
        var match = Quiet();
        var (attacker, target) = Duel(match, "militia", "dummy_heavy");
        match.RunUntil(() => target.Hp < target.MaxHp, 5 * Tps);
        int dealt = target.MaxHp - target.Hp;
        var stats = match.Players[0].Stats;
        Assert.Equal(dealt, stats.DamageDealt);
        Assert.Equal(dealt, stats.GetDamage(attacker.Def));
        Assert.Equal(0, stats.GetBuildingDamage(attacker.Def));
        Assert.Equal(0, match.Players[1].Stats.DamageDealt);
    }
}
