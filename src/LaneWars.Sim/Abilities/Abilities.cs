namespace LaneWars.Sim;

/// <summary>
/// The first hit deals extra damage (Knight). The charge comes back after the unit has been out of combat
/// for a while. While it is ready and the unit runs at a target, the unit moves faster.
/// State 0: 1 while ready.
/// </summary>
public sealed class ChargeAbility : AbilityDef
{
    public int DamagePct { get; }
    /// <summary>Out-of-combat ticks until the charge is ready again. 0 = once per life.</summary>
    public int RechargeTicks { get; }
    public int SpeedPct { get; }

    internal ChargeAbility(JObj o)
    {
        DamagePct = o.Int("damagePct", 100);
        RechargeTicks = o.TicksOr("rechargeMs", 0);
        SpeedPct = o.IntOr("speedPct", 100, 100, 300);
    }

    internal override void OnSpawn(Match match, Unit unit, int slot)
    {
        unit.AbilityState[slot] = 1;
        unit.AbilityReady = true;
    }

    internal override void OnTick(Match match, Unit unit, int slot)
    {
        if (unit.AbilityState[slot] == 0)
        {
            if (RechargeTicks > 0 && match.RoundTick - unit.LastCombatTick >= RechargeTicks)
            {
                unit.AbilityState[slot] = 1;
                unit.AbilityReady = true;
            }
            return;
        }
        if (unit.TargetUnit != null || unit.TargetBuilding != null)
        {
            unit.SpeedPct = unit.SpeedPct * SpeedPct / 100;
            unit.ChargeBoost = true;
        }
    }

    internal override int ModifyAttackDamage(Match match, Unit unit, int slot, int damage, Unit? targetUnit, Building? targetBuilding, ref DamageFlags flags)
    {
        if (unit.AbilityState[slot] == 0) return damage;
        unit.AbilityState[slot] = 0;
        unit.AbilityReady = false;
        flags |= DamageFlags.Empowered;
        int tx = targetUnit?.X ?? targetBuilding?.X ?? unit.X;
        int ty = targetUnit?.Y ?? targetBuilding?.Y ?? unit.Y;
        int targetId = targetUnit?.Id ?? targetBuilding?.Id ?? 0;
        match.Events.AbilityTriggered.Add(new AbilityTriggeredEvent(unit.Id, unit.Player, unit.Def, this, unit.X, unit.Y, targetId, tx, ty));
        return IntMath.Pct(damage, DamagePct);
    }
}

/// <summary>
/// Heals wounded allies in range every few seconds, most wounded first (Monk, Bloom Oracle).
/// State 0: ticks until the next heal.
/// </summary>
public sealed class HealAbility : AbilityDef
{
    public int Amount { get; }
    public int RadiusMm { get; }
    public int CooldownTicks { get; }
    public int MaxTargets { get; }
    /// <summary>The healer's own attack is delayed by this long when it heals.</summary>
    public int CastTicks { get; }
    public bool IncludesSelf { get; }
    public IReadOnlyList<string> ExcludedTags { get; }

    internal HealAbility(JObj o)
    {
        Amount = o.Int("amount", 1);
        RadiusMm = o.Int("radiusMm", 1);
        CooldownTicks = o.Ticks("cooldownMs", 1);
        MaxTargets = o.IntOr("maxTargets", 1, 1, Match.MaxHealTargets);
        CastTicks = o.TicksOr("castMs", 0);
        IncludesSelf = o.BoolOr("includeSelf", false);
        ExcludedTags = o.Strs("excludeTags", required: false);
    }

    // The state counts down to 0 and the heal happens on the tick after, hence the "- 1": one heal every CooldownTicks.
    internal override void OnSpawn(Match match, Unit unit, int slot) => unit.AbilityState[slot] = CooldownTicks / 2;

    internal override void OnTick(Match match, Unit unit, int slot)
    {
        if (unit.AbilityState[slot] > 0)
        {
            unit.AbilityState[slot]--;
            return;
        }
        if (unit.Windup > 0) return;

        int found = match.FindMostWounded(unit, RadiusMm, MaxTargets, IncludesSelf, ExcludedTags);
        if (found == 0)
        {
            // Nobody needs healing: look again soon, but not every tick.
            unit.AbilityState[slot] = match.Data.Map.RetargetTicks;
            return;
        }

        unit.AbilityState[slot] = CooldownTicks - 1;
        if (unit.AttackCooldown < CastTicks) unit.AttackCooldown = CastTicks;
        unit.CastStartTick = match.RoundTick;
        var first = match.WoundedScratch[0];
        match.Events.AbilityTriggered.Add(new AbilityTriggeredEvent(unit.Id, unit.Player, unit.Def, this, unit.X, unit.Y, first.Id, first.X, first.Y));
        for (int i = 0; i < found; i++) match.HealUnit(unit, match.WoundedScratch[i], IntMath.Pct(Amount, unit.Mods.DamagePct));
    }
}

/// <summary>Regains health while out of combat (Mossback Treant). Stateless.</summary>
public sealed class RegenerationAbility : AbilityDef
{
    public int Amount { get; }
    public int IntervalTicks { get; }
    /// <summary>Ticks without attacking or taking damage before regeneration starts. 0 = also in combat.</summary>
    public int OutOfCombatTicks { get; }

    internal RegenerationAbility(JObj o)
    {
        Amount = o.Int("amount", 1);
        IntervalTicks = o.Ticks("intervalMs", 1);
        OutOfCombatTicks = o.TicksOr("outOfCombatMs", 0);
    }

    internal override void OnTick(Match match, Unit unit, int slot)
    {
        if (unit.Hp >= unit.MaxHp) return;
        int calm = match.RoundTick - unit.LastCombatTick - OutOfCombatTicks;
        if (OutOfCombatTicks == 0) calm = match.RoundTick - unit.SpawnTick;
        if (calm <= 0 || calm % IntervalTicks != 0) return;
        match.HealUnit(unit, unit, Amount);
    }
}

/// <summary>Returns part of the damage it takes to the attacker (Thornling). Stateless.</summary>
public sealed class ReflectAbility : AbilityDef
{
    public int Pct { get; }
    public bool MeleeOnly { get; }

    internal ReflectAbility(JObj o)
    {
        Pct = o.Int("pct", 1);
        MeleeOnly = o.BoolOr("meleeOnly", true);
    }

    internal override void OnDamaged(Match match, Unit unit, int slot, in HitInfo hit)
    {
        if ((hit.Flags & (DamageFlags.Reflected | DamageFlags.Splash | DamageFlags.Ability)) != 0) return;
        if (MeleeOnly && !hit.IsMelee) return;
        var attacker = hit.SourceUnit;
        if (attacker == null || !attacker.IsAlive) return;
        int amount = IntMath.Pct(hit.Amount, Pct);
        if (amount < 1) amount = 1;
        match.DamageUnitDirect(attacker, amount, hit.AttackType, unit, DamageFlags.Reflected);
    }
}

/// <summary>Damages enemy units around it when it dies. Stateless.</summary>
public sealed class DeathBurstAbility : AbilityDef
{
    public int Damage { get; }
    public int AttackType { get; }
    public int RadiusMm { get; }

    internal DeathBurstAbility(JObj o, CombatDef combat)
    {
        Damage = o.Int("damage", 1);
        RadiusMm = o.Int("radiusMm", 1);
        string type = o.Str("attackType");
        AttackType = combat.AttackTypeIndex(type);
        if (AttackType < 0)
        {
            o.Problem("attackType", $"unknown attack type '{type}'");
            AttackType = 0;
        }
    }

    internal override void OnDeath(Match match, Unit unit, int slot)
    {
        match.Events.AbilityTriggered.Add(new AbilityTriggeredEvent(unit.Id, unit.Player, unit.Def, this, unit.X, unit.Y, 0, unit.X, unit.Y));
        match.DamageArea(unit.X, unit.Y, RadiusMm, Damage, AttackType, unit.Player, unit, null, unit.Def, DamageFlags.Ability, except: null);
    }
}

/// <summary>
/// Tears enemy buildings out of the ground (Elder Walker): its hits on buildings deal more damage, and a
/// production building it hits stops spawning for a while. Stateless.
/// </summary>
public sealed class UprootAbility : AbilityDef
{
    /// <summary>Damage of a hit on a building in percent (200 = double), before the combat matrix.</summary>
    public int BuildingDamagePct { get; }
    /// <summary>How long a hit building stops spawning. Every hit starts the pause again. 0 = no pause.</summary>
    public int SpawnPauseTicks { get; }

    internal UprootAbility(JObj o)
    {
        BuildingDamagePct = o.Int("buildingDamagePct", 100, 1000);
        SpawnPauseTicks = o.TicksOr("spawnPauseMs", 0);
    }

    internal override int ModifyAttackDamage(Match match, Unit unit, int slot, int damage, Unit? targetUnit, Building? targetBuilding, ref DamageFlags flags)
    {
        if (targetBuilding == null) return damage;
        flags |= DamageFlags.Empowered;
        return IntMath.Pct(damage, BuildingDamagePct);
    }

    internal override void OnHitDealt(Match match, Unit unit, int slot, in HitInfo hit)
    {
        var building = hit.TargetBuilding;
        if (building == null || (hit.Flags & DamageFlags.Splash) != 0) return;
        match.Events.AbilityTriggered.Add(new AbilityTriggeredEvent(unit.Id, unit.Player, unit.Def, this, unit.X, unit.Y, building.Id, building.X, building.Y));
        if (SpawnPauseTicks > 0 && building.IsAlive && building.Def.Spawns != null) match.PauseSpawning(building, SpawnPauseTicks);
    }
}
