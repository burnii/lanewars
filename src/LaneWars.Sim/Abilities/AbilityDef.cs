namespace LaneWars.Sim;

/// <summary>What one application of damage looked like. Passed to ability hooks.</summary>
internal readonly record struct HitInfo(
    Unit? SourceUnit, Building? SourceBuilding, int SourcePlayer,
    Unit? TargetUnit, Building? TargetBuilding,
    int Amount, int AttackType, bool IsMelee, DamageFlags Flags);

/// <summary>
/// A unit ability as configured in units.json. One instance is shared by all units of a type; per-unit
/// state lives in two integers of <see cref="Unit.AbilityState"/> so it is part of the checksum.
/// A new mechanic is a subclass that overrides the hooks it needs, plus one line in <see cref="AbilityFactory"/>.
/// </summary>
public abstract class AbilityDef
{
    /// <summary>The mechanic, e.g. <c>charge</c> or <c>heal</c>.</summary>
    public string Type { get; internal set; } = "";
    /// <summary>Join key for effects and sounds. Defaults to <see cref="Type"/>.</summary>
    public string Id { get; internal set; } = "";

    /// <summary>Called when the unit spawns.</summary>
    internal virtual void OnSpawn(Match match, Unit unit, int slot) { }

    /// <summary>Called every tick while the unit lives, before it acts.</summary>
    internal virtual void OnTick(Match match, Unit unit, int slot) { }

    /// <summary>Called when the unit's attack lands or its projectile leaves. Returns the damage to use.</summary>
    internal virtual int ModifyAttackDamage(Match match, Unit unit, int slot, int damage, Unit? targetUnit, Building? targetBuilding, ref DamageFlags flags) => damage;

    /// <summary>On-hit hook: called after an attack of this unit damaged something.</summary>
    internal virtual void OnHitDealt(Match match, Unit unit, int slot, in HitInfo hit) { }

    /// <summary>Called after this unit took damage and survived or died.</summary>
    internal virtual void OnDamaged(Match match, Unit unit, int slot, in HitInfo hit) { }

    /// <summary>On-death hook.</summary>
    internal virtual void OnDeath(Match match, Unit unit, int slot) { }
}

/// <summary>Creates abilities from their JSON description.</summary>
internal static class AbilityFactory
{
    private static readonly Dictionary<string, Func<JObj, CombatDef, AbilityDef>> Creators = new(StringComparer.Ordinal)
    {
        ["charge"] = (o, _) => new ChargeAbility(o),
        ["heal"] = (o, _) => new HealAbility(o),
        ["regeneration"] = (o, _) => new RegenerationAbility(o),
        ["reflect"] = (o, _) => new ReflectAbility(o),
        ["death_burst"] = (o, c) => new DeathBurstAbility(o, c),
        ["uproot"] = (o, _) => new UprootAbility(o),
    };

    /// <summary>Adds a mechanic. Used by tests to hook probes into the damage pipeline.</summary>
    internal static void Register(string type, Func<JObj, CombatDef, AbilityDef> creator)
    {
        lock (Creators) Creators[type] = creator;
    }

    public static AbilityDef? Create(JObj o, CombatDef combat)
    {
        string type = o.Id("type");
        string id = o.StrOr("id", type);
        Func<JObj, CombatDef, AbilityDef>? creator;
        lock (Creators) Creators.TryGetValue(type, out creator);
        if (creator == null)
        {
            string known;
            lock (Creators) known = string.Join(", ", Creators.Keys.OrderBy(k => k, StringComparer.Ordinal));
            o.Problem("type", $"unknown ability type '{type}' (known: {known})");
            return null;
        }
        var ability = creator(o, combat);
        ability.Type = type;
        ability.Id = id;
        o.Done();
        return ability;
    }
}
