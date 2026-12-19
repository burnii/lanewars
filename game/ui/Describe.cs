using System.Collections.Generic;
using LaneWars.Sim;

namespace LaneWars.Ui;

public enum LineKind { Normal, Dim, Good, Bad, Head }

/// <summary>
/// Turns game data into the lines shown in hover cards and the info panel. Nothing here is
/// written per unit or building: every sentence is built from the definitions and the combat
/// table, so new content describes itself.
/// </summary>
public static class Describe
{
    private const int StrongPct = 150;
    private const int WeakPct = 75;

    private static double Seconds(int ticks) => ticks / (double)SimTime.TicksPerSecond;
    private static string Metres(int mm) => (mm / 1000.0).ToString(mm % 1000 == 0 ? "0" : "0.#", System.Globalization.CultureInfo.InvariantCulture);

    public static List<(string Text, LineKind Kind)> Building(GameData data, BuildingDef def, RaceDef race, int goldCost)
    {
        var lines = new List<(string, LineKind)>();
        foreach (var line in Purpose(data, def, race, goldCost)) lines.Add((line, LineKind.Normal));
        lines.AddRange(new (string, LineKind)[]
        {
            (Loc.T("build.tier", def.Tier) + "  ·  " + Loc.Named("category", def.Category.ToString().ToLowerInvariant()) + "  ·  " + Loc.T("build.hp", def.Hp), LineKind.Dim),
            (Loc.T("build.time", Loc.Time(Seconds(def.BuildTicks))), LineKind.Dim),
        });
        if (def.GoldCostIncreasePerOwned > 0) lines.Add((Loc.T("build.price.rises", def.GoldCostIncreasePerOwned), LineKind.Dim));
        if (def.Income > 0) lines.Add((Loc.T("build.income", def.Income), LineKind.Good));
        if (def.Produces != null)
            lines.Add((Loc.T("build.produces", def.Produces.Amount, race.SpecialResourceName, Loc.Time(Seconds(def.Produces.IntervalTicks)), def.Produces.StorageCap), LineKind.Good));
        if (def.Link != null) lines.Add((Loc.T("build.link", def.Link.Requires.Name, Metres(def.Link.RangeMm)), LineKind.Normal));
        if (def.Aura != null) lines.Add((Loc.T("build.aura", Metres(def.Aura.RadiusMm), def.Aura.SpawnSpeedPct - 100), LineKind.Good));
        if (def.Spawns != null)
        {
            lines.Add((Loc.T("build.spawns", def.Spawns.Name, Loc.Time(Seconds(def.SpawnIntervalTicks))), LineKind.Head));
            Unit(data, def.Spawns, lines);
        }
        return lines;
    }

    /// <summary>
    /// What a building is <i>for</i>, in one or two plain sentences, before any numbers. Written
    /// from the definition (what it trains, earns, makes, links to, speeds up or shoots), so a
    /// new building explains itself; a line "purpose.&lt;building id&gt;" in config/text.json
    /// replaces the generated text where a hand-written one is better.
    /// </summary>
    public static List<string> Purpose(GameData data, BuildingDef def, RaceDef race, int goldCost)
    {
        var lines = new List<string>();
        if (Loc.Has("purpose." + def.Id))
        {
            lines.Add(Loc.T("purpose." + def.Id));
            return lines;
        }
        if (def.Category == BuildingCategory.Castle)
            lines.Add(def.Attack != null ? Loc.T("purpose.castle.shoots", Metres(def.Attack.RangeMm)) : Loc.T("purpose.castle"));
        if (def.Spawns != null) lines.Add(Loc.T("purpose.spawns", def.Spawns.Name, Loc.T("role." + Role(def.Spawns))));
        // Every building pays a little by its tier; only for an economy building is that the point.
        if (def.Income > 0 && goldCost > 0 && def.Category == BuildingCategory.Economy)
        {
            var payback = Seconds((goldCost + def.Income - 1) / def.Income * data.Economy.GoldTickInterval);
            lines.Add(Loc.T("purpose.income", def.Income, Loc.Time(payback)));
        }
        if (def.Produces != null)
        {
            var uses = SpecialUses(data, race);
            lines.Add(uses.Length > 0 ? Loc.T("purpose.produces", race.SpecialResourceName, uses) : Loc.T("purpose.produces.plain", race.SpecialResourceName));
        }
        var chain = Chain(data, def);
        if (chain.Count > 1)
        {
            var end = chain[^1];
            var names = ChainNames(chain);
            var range = Metres((def.Link ?? chain[1].Link!).RangeMm);
            if (end.Aura != null)
            {
                var gain = end.Aura.SpawnSpeedPct - 100;
                var radius = Metres(end.Aura.RadiusMm);
                var who = Loc.T(end.Aura.Affects == AuraTargets.All ? "purpose.chain.all" : "purpose.chain.military");
                if (def == chain[0]) lines.Add(Loc.T("purpose.chain.first", names, chain[1].Name, range, who, radius, end.Name, gain));
                else if (def == end) lines.Add(Loc.T("purpose.chain.last", names, def.Link!.Requires.Name, range, who, radius, gain));
                else lines.Add(Loc.T("purpose.chain.middle", names, def.Link!.Requires.Name, range, who, radius, end.Name, gain));
            }
            else lines.Add(Loc.T("purpose.chain.plain", names, range));
            lines.Add(Loc.T("purpose.chain.breaks"));
        }
        else if (def.Aura != null)
            lines.Add(Loc.T("purpose.aura", Loc.T(def.Aura.Affects == AuraTargets.All ? "purpose.chain.all" : "purpose.chain.military"), Metres(def.Aura.RadiusMm), def.Aura.SpawnSpeedPct - 100));
        if (def.Attack != null && def.Category != BuildingCategory.Castle && def.Spawns == null)
            lines.Add(def.Attack.MinRangeMm > 0
                ? Loc.T("purpose.attack.min", Metres(def.Attack.MinRangeMm), Metres(def.Attack.RangeMm))
                : Loc.T("purpose.attack", Metres(def.Attack.RangeMm)));
        return lines;
    }

    /// <summary>The supply chain a building belongs to, from its first building to its last (Farm, Mill, Bakery); one entry if it has none.</summary>
    public static List<BuildingDef> Chain(GameData data, BuildingDef def)
    {
        var chain = new List<BuildingDef> { def };
        // Up to the building that needs nothing...
        for (var guard = 0; chain[0].Link != null && guard < 8; guard++) chain.Insert(0, chain[0].Link!.Requires);
        // ...and down along whatever draws from the last one.
        for (var guard = 0; guard < 8; guard++)
        {
            BuildingDef? next = null;
            foreach (var other in data.Buildings)
                if (other.Link?.Requires == chain[^1] && !chain.Contains(other)) { next = other; break; }
            if (next == null) break;
            chain.Add(next);
        }
        return chain;
    }

    public static string ChainNames(List<BuildingDef> chain)
    {
        var names = new List<string>();
        foreach (var link in chain) names.Add(link.Name);
        return string.Join(Loc.T("purpose.chain.arrow"), names);
    }

    /// <summary>What a unit is on the field, as a key of "role.*" in text.json.</summary>
    private static string Role(UnitDef unit)
    {
        foreach (var ability in unit.Abilities)
            if (ability is HealAbility) return "healer";
        if (unit.Attack == null) return "support";
        if (unit.Attack.PrefersBuildings) return "siege";
        return unit.Attack.IsMelee ? "melee" : "ranged";
    }

    /// <summary>The names of what the race's special resource pays for.</summary>
    private static string SpecialUses(GameData data, RaceDef race)
    {
        var names = new List<string>();
        foreach (var b in data.Buildings)
        {
            if (b.RaceId != race.Id) continue;
            if (b.SpecialCost > 0 && b.Placeable) names.Add(b.Name);
            foreach (var u in b.Upgrades)
                if (u.SpecialCost > 0 && !names.Contains(u.Name)) names.Add(u.Name);
        }
        return string.Join(", ", names);
    }

    public static void Unit(GameData data, UnitDef unit, List<(string, LineKind)> lines)
    {
        lines.Add((Loc.T("unit.line", unit.Name, unit.Hp, Loc.Named("armor", unit.ArmorTypeId)), LineKind.Normal));
        var attack = unit.Attack;
        if (attack != null)
        {
            var every = Loc.Time(Seconds(attack.IntervalTicks));
            var type = Loc.Named("attack", attack.AttackTypeId);
            var text = attack.IsMelee
                ? Loc.T("unit.attack.melee", attack.Damage, type, every)
                : Loc.T("unit.attack", attack.Damage, type, every, Metres(attack.RangeMm));
            if (attack.HasSplash) text += ", " + Loc.T("unit.splash", Metres(attack.SplashRadiusMm));
            lines.Add((text, LineKind.Normal));
            if (attack.PrefersBuildings) lines.Add((Loc.T("unit.prefers.buildings"), LineKind.Dim));
            var strong = ArmorsWhere(data, attack.AttackType, pct => pct >= StrongPct);
            var weak = ArmorsWhere(data, attack.AttackType, pct => pct <= WeakPct);
            if (strong.Length > 0) lines.Add((Loc.T("unit.strong", strong), LineKind.Good));
            if (weak.Length > 0) lines.Add((Loc.T("unit.weak", weak), LineKind.Bad));
        }
        var hurts = AttacksWhere(data, unit.ArmorType, pct => pct >= StrongPct);
        var resists = AttacksWhere(data, unit.ArmorType, pct => pct <= WeakPct);
        if (hurts.Length > 0) lines.Add((Loc.T("unit.takes.more", hurts), LineKind.Bad));
        if (resists.Length > 0) lines.Add((Loc.T("unit.takes.less", resists), LineKind.Good));
        foreach (var ability in unit.Abilities)
        {
            var text = ability switch
            {
                ChargeAbility c => Loc.T("unit.ability.charge", c.DamagePct),
                HealAbility h => Loc.T("unit.ability.heal", h.Amount, h.MaxTargets),
                RegenerationAbility r => Loc.T("unit.ability.regeneration", r.Amount),
                ReflectAbility r => Loc.T("unit.ability.reflect", r.Pct),
                DeathBurstAbility d => Loc.T("unit.ability.death_burst", d.Damage),
                // An ability the client has no sentence for still shows its name.
                _ => Loc.Has($"unit.ability.{ability.Type}") ? Loc.T($"unit.ability.{ability.Type}") : Loc.Named("ability", ability.Id),
            };
            lines.Add((text, LineKind.Normal));
        }
    }

    private static string ArmorsWhere(GameData data, int attackType, System.Func<int, bool> test)
    {
        var parts = new List<string>();
        if (attackType < 0) return "";
        for (var armor = 0; armor < data.Combat.ArmorTypes.Count; armor++)
        {
            var pct = data.Combat.DamagePct(attackType, armor);
            if (test(pct)) parts.Add(Loc.T("pct", Loc.Named("armor", data.Combat.ArmorTypes[armor]), pct));
        }
        return string.Join(", ", parts);
    }

    private static string AttacksWhere(GameData data, int armorType, System.Func<int, bool> test)
    {
        var parts = new List<string>();
        if (armorType < 0) return "";
        for (var attack = 0; attack < data.Combat.AttackTypes.Count; attack++)
        {
            var pct = data.Combat.DamagePct(attack, armorType);
            if (test(pct)) parts.Add(Loc.T("pct", Loc.Named("attack", data.Combat.AttackTypes[attack]), pct));
        }
        return string.Join(", ", parts);
    }

    public static List<(string Text, LineKind Kind)> Upgrade(UpgradeDef upgrade)
    {
        var lines = new List<(string, LineKind)>();
        if (upgrade.Kind == UpgradeKind.Morph && upgrade.MorphTo != null)
        {
            lines.Add((Loc.T("upgrade.morph", upgrade.At.Name, upgrade.MorphTo.Name), LineKind.Normal));
            if (upgrade.MorphTo.Income > 0) lines.Add((Loc.T("build.income", upgrade.MorphTo.Income), LineKind.Good));
        }
        foreach (var effect in upgrade.Effects)
        {
            // The data gives the change in percent per level (+20, -12).
            var delta = effect.Value;
            var amount = (delta >= 0 ? "+" : "") + delta + "%";
            var stat = Loc.Named("stat", effect.Stat.ToString());
            var text = effect.Unit != null ? Loc.T("upgrade.effect.unit", effect.Unit.Name, amount, stat)
                : effect.Building != null ? Loc.T("upgrade.effect.building", effect.Building.Name, amount, stat)
                : Loc.T("upgrade.effect.all_buildings", amount, stat);
            lines.Add((text, LineKind.Good));
        }
        lines.Add((Loc.T("upgrade.time", Loc.Time(Seconds(upgrade.Ticks))), LineKind.Dim));
        return lines;
    }
}
