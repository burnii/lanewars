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

    [Fact]
    public void Every_highmark_research_upgrade_costs_stone()
    {
        var race = TestData.Real.GetRace("highmark");
        var research = race.Upgrades.Where(u => u.Kind == UpgradeKind.Research).ToList();
        Assert.True(research.Count >= 3);
        foreach (var upgrade in research)
        {
            Assert.True(upgrade.SpecialCost > 0, upgrade.Id);
            Assert.NotEmpty(upgrade.Effects);
            Assert.Contains(upgrade, upgrade.At.Upgrades);
        }
        Assert.Contains(research, u => u.Id == "castle_walls");
        Assert.Contains(research, u => u.Id == "knight_armor");
    }

    [Fact]
    public void An_upgrade_takes_gold_stone_and_time()
    {
        var match = Rich();
        var castle = match.Players[0].Castle;
        var walls = match.Data.GetUpgrade("castle_walls");
        int gold = match.Players[0].Gold, stone = match.Players[0].Special;
        Assert.Equal(CommandResult.Ok, match.Enqueue(new UpgradeBuildingCommand(0, castle.Id, walls.Id)));
        var log = new EventLog().Run(match, 1);
        Assert.Equal(gold - walls.GoldCost, match.Players[0].Gold);
        Assert.Equal(stone - walls.SpecialCost, match.Players[0].Special);
        var started = Assert.Single(log.UpgradeStarted).E;
        Assert.Equal(new UpgradeStartedEvent(castle.Id, 0, walls, castle.X, castle.Y, walls.Ticks), started);
        Assert.Same(walls, castle.ActiveUpgrade);
        Assert.Equal(0, match.Players[0].GetUpgradeLevel(walls));

        log.Run(match, walls.Ticks - 2);
        Assert.Equal(walls.Ticks - 1, castle.UpgradeProgressTicks);
        Assert.Empty(log.UpgradeCompleted);
        log.Run(match, 1);
        var done = Assert.Single(log.UpgradeCompleted).E;
        Assert.Equal(1, done.Level);
        Assert.Equal(castle.Id, done.BuildingId);
        Assert.Same(castle.Def, done.NewType);
        Assert.Equal(1, match.Players[0].GetUpgradeLevel(walls));
        Assert.Equal(1, match.Players[0].Stats.GetUpgradesBought(walls));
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
            Assert.Equal(max - 1000, castle.Hp); // the new health is added, old wounds stay
        }
        Assert.Equal(CommandResult.UpgradeAtMaxLevel, match.CanUpgrade(0, castle.Id, walls.Id));
        Assert.Equal(baseHp, match.Players[1].Castle.MaxHp);
    }

    [Fact]
    public void Knight_armor_reduces_the_damage_knights_take_also_for_knights_already_on_the_field()
    {
        var match = Rich();
        var stable = match.Place(0, "stable", 8, 0);
        var armor = match.Data.GetUpgrade("knight_armor");
        Assert.Equal(UpgradeStat.DamageTakenPct, armor.Effects[0].Stat);
        int pct = -armor.Effects[0].Value;
        Assert.True(pct > 0);
        var (x, y) = match.LaneCentre();
        var knight = match.Spawn(0, "knight", x, y);
        var enemyKnight = match.Spawn(1, "knight", x + 30000, y + 5000);
        var attacker = match.Spawn(1, "militia", x + 1300, y);

        Research(match, 0, stable, armor.Id);
        var log = new EventLog().RunUntil(match, () => knight.Hp < knight.MaxHp, 5 * Tps);
        int baseDamage = attacker.Def.Attack!.Damage;
        Assert.Equal(baseDamage * (100 - pct) / 100, log.DamageDealt.First(d => d.E.TargetId == knight.Id).E.Amount);

        Research(match, 0, stable, armor.Id);
        var second = new EventLog();
        second.RunUntil(match, () => second.DamageDealt.Any(d => d.E.TargetId == knight.Id), 5 * Tps);
        Assert.Equal(baseDamage * (100 - 2 * pct) / 100, second.DamageDealt.First(d => d.E.TargetId == knight.Id).E.Amount);

        // The enemy's knights are not armored by our upgrade.
        match.Debug.Damage(enemyKnight.Id, 1);
        Assert.Equal(enemyKnight.MaxHp - 1, enemyKnight.Hp);
        Assert.Equal(0, match.Players[1].GetUpgradeLevel(armor));
    }

    [Theory]
    [InlineData("tempered_spears", "barracks", "militia")]
    [InlineData("bodkin_arrows", "archery_range", "longbowman")]
    public void A_weapon_upgrade_raises_the_damage_of_its_unit(string upgradeId, string buildingId, string unitId)
    {
        var match = Rich();
        var building = match.Place(0, buildingId, 8, 0);
        var upgrade = match.Data.GetUpgrade(upgradeId);
        int pct = upgrade.Effects[0].Value;
        Assert.Equal(UpgradeStat.DamagePct, upgrade.Effects[0].Stat);
        Research(match, 0, building, upgradeId);

        var (x, y) = match.LaneCentre();
        var unit = match.Spawn(0, unitId, x, y);
        var target = match.Spawn(1, "dummy_heavy", x + 1300, y);
        var log = new EventLog().RunUntil(match, () => target.Hp < target.MaxHp, 5 * Tps);
        int upgraded = unit.Def.Attack!.Damage * (100 + pct) / 100;
        int effectiveness = match.Data.Combat.DamagePct(unit.Def.Attack.AttackType, target.Def.ArmorType);
        Assert.Equal(upgraded * effectiveness / 100, log.DamageDealt.First(d => d.E.SourceId == unit.Id).E.Amount);
    }

    [Fact]
    public void Masonry_strengthens_every_building_standing_and_future()
    {
        var match = Rich();
        var quarry = match.Place(0, "quarry", 8, 0);
        var farm = match.Place(0, "farm", 10, 0);
        var masonry = match.Data.GetUpgrade("masonry");
        int pct = masonry.Effects[0].Value;
        Assert.True(masonry.Effects[0].AllBuildings);
        Research(match, 0, quarry, masonry.Id);

        Assert.Equal(farm.Def.Hp * (100 + pct) / 100, farm.MaxHp);
        Assert.Equal(farm.MaxHp, farm.Hp);
        Assert.Equal(match.Players[0].Castle.Def.Hp * (100 + pct) / 100, match.Players[0].Castle.MaxHp);
        var later = match.Place(0, "barracks", 12, 0);
        Assert.Equal(later.Def.Hp * (100 + pct) / 100, later.MaxHp);
        Assert.Equal(later.MaxHp, later.Hp);
        Assert.Equal(CommandResult.UpgradeAtMaxLevel, match.CanUpgrade(0, quarry.Id, masonry.Id));
    }

    [Fact]
    public void CanUpgrade_says_why_an_upgrade_is_not_possible()
    {
        var match = NewMatch(TestData.WithoutCastleAttack());
        var barracks = match.Place(0, "barracks", 8, 0);
        var second = match.Place(0, "barracks", 10, 0);
        var enemy = match.Place(1, "barracks", 8, 0);
        var site = match.Place(0, "barracks", 12, 0, finish: false);
        const string spears = "tempered_spears";
        match.Debug.AddGold(0, -match.Players[0].Gold);

        Assert.Equal(CommandResult.InvalidPlayer, match.CanUpgrade(3, barracks.Id, spears));
        Assert.Equal(CommandResult.UnknownUpgrade, match.CanUpgrade(0, barracks.Id, "golden_spears"));
        Assert.Equal(CommandResult.UnknownBuilding, match.CanUpgrade(0, 99999, spears));
        Assert.Equal(CommandResult.NotYourBuilding, match.CanUpgrade(0, enemy.Id, spears));
        Assert.Equal(CommandResult.UpgradeNotAvailableHere, match.CanUpgrade(0, match.Players[0].Castle.Id, spears));
        Assert.Equal(CommandResult.BuildingNotComplete, match.CanUpgrade(0, site.Id, spears));
        Assert.Equal(CommandResult.NotEnoughGold, match.CanUpgrade(0, barracks.Id, spears));
        match.Debug.AddGold(0, 1000);
        Assert.Equal(CommandResult.NotEnoughSpecialResource, match.CanUpgrade(0, barracks.Id, spears));
        match.Debug.AddSpecial(0, 10);
        Assert.Equal(CommandResult.Ok, match.CanUpgrade(0, barracks.Id, spears));

        match.Enqueue(new UpgradeBuildingCommand(0, barracks.Id, spears));
        match.Step();
        Assert.Equal(CommandResult.BuildingBusy, match.CanUpgrade(0, barracks.Id, spears));
        Assert.Equal(CommandResult.UpgradeInProgress, match.CanUpgrade(0, second.Id, spears)); // one research at a time per upgrade
        Assert.Equal(CommandResult.UpgradeInProgress, match.Enqueue(new UpgradeBuildingCommand(0, second.Id, spears)));
    }

    [Fact]
    public void An_upgrade_is_lost_with_the_building_that_works_on_it()
    {
        var match = Rich();
        var barracks = match.Place(0, "barracks", 8, 0);
        var second = match.Place(0, "barracks", 10, 0);
        var spears = match.Data.GetUpgrade("tempered_spears");
        match.Enqueue(new UpgradeBuildingCommand(0, barracks.Id, spears.Id));
        match.Step();
        match.Debug.Damage(barracks.Id, barracks.Hp);
        match.Run(spears.Ticks + 5);
        Assert.Equal(0, match.Players[0].GetUpgradeLevel(spears));
        Assert.Equal(CommandResult.Ok, match.CanUpgrade(0, second.Id, spears.Id)); // and can be bought again elsewhere
    }
}
