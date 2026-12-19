using LaneWars.Sim;
using static LaneWars.Sim.Tests.MatchExtensions;

namespace LaneWars.Sim.Tests;

public class PlacementTests
{
    [Fact]
    public void CanPlace_says_why_a_spot_does_not_work()
    {
        var match = NewMatch();
        var map = match.Data.Map;
        var free = new Cell(6, 0);
        Assert.Equal(CommandResult.Ok, match.CanPlace(0, "barracks", free));
        Assert.Equal(CommandResult.InvalidPlayer, match.CanPlace(2, "barracks", free));
        Assert.Equal(CommandResult.InvalidPlayer, match.CanPlace(-1, "barracks", free));
        Assert.Equal(CommandResult.UnknownBuildingType, match.CanPlace(0, "wizard_tower", free));
        Assert.Equal(CommandResult.NotPlaceable, match.CanPlace(0, "guild_hall", free));
        Assert.Equal(CommandResult.NotPlaceable, match.CanPlace(0, "highmark_castle", free));
        Assert.Equal(CommandResult.OutsideBuildZone, match.CanPlace(0, "barracks", new Cell(-1, 0)));
        Assert.Equal(CommandResult.OutsideBuildZone, match.CanPlace(0, "barracks", new Cell(0, -1)));
        Assert.Equal(CommandResult.OutsideBuildZone, match.CanPlace(0, "barracks", new Cell(map.ZoneCols - 1, 0))); // 2 wide, 1 fits
        Assert.Equal(CommandResult.OutsideBuildZone, match.CanPlace(0, "barracks", new Cell(0, map.ZoneRows - 1)));
        Assert.Equal(CommandResult.Ok, match.CanPlace(0, "barracks", new Cell(map.ZoneCols - 2, map.ZoneRows - 2)));
        Assert.Equal(CommandResult.CellOccupied, match.CanPlace(0, "barracks", map.CastleCell));
        Assert.Equal(CommandResult.NotEnoughGold, match.CanPlace(0, "stable", free));
    }

    [Fact]
    public void CanPlace_checks_the_spot_before_the_price()
    {
        var match = NewMatch();
        // Too poor and on top of the castle: the spot is reported, because no amount of gold would fix it.
        Assert.Equal(CommandResult.CellOccupied, match.CanPlace(0, "stable", match.Data.Map.CastleCell));
        Assert.Equal(CommandResult.NotEnoughGold, match.CanPlace(0, "siege_workshop", new Cell(6, 0)));
        match.Debug.AddGold(0, 1000);
        Assert.Equal(CommandResult.NotEnoughSpecialResource, match.CanPlace(0, "siege_workshop", new Cell(6, 0)));
    }

    [Fact]
    public void A_building_blocks_every_cell_of_its_footprint_for_its_owner_only()
    {
        var match = NewMatch();
        match.Debug.AddGold(0, 1000);
        match.Debug.AddGold(1, 1000);
        match.Place(0, "barracks", 6, 2, finish: false);
        foreach (var cell in new[] { new Cell(6, 2), new Cell(7, 3), new Cell(5, 1), new Cell(5, 3), new Cell(7, 1) })
            Assert.Equal(CommandResult.CellOccupied, match.CanPlace(0, "farm", cell));
        Assert.Equal(CommandResult.Ok, match.CanPlace(0, "farm", new Cell(8, 2)));
        Assert.Equal(CommandResult.Ok, match.CanPlace(0, "farm", new Cell(4, 2)));
        Assert.Equal(CommandResult.Ok, match.CanPlace(0, "farm", new Cell(6, 4)));
        Assert.Equal(CommandResult.Ok, match.CanPlace(1, "farm", new Cell(6, 2))); // the other side has its own grid
    }

    [Fact]
    public void A_placed_building_appears_on_the_next_tick_with_an_event()
    {
        var match = NewMatch();
        var cell = new Cell(6, 2);
        Assert.Equal(CommandResult.Ok, match.Enqueue(new PlaceBuildingCommand(0, "barracks", cell)));
        Assert.Equal(2, match.Buildings.Count); // only the castles until the tick runs
        match.Step();
        Assert.Equal(3, match.Buildings.Count);
        var e = Assert.Single(match.Events.BuildingPlaced.AsSpan().ToArray());
        var b = match.Buildings.Find(e.BuildingId)!;
        Assert.Equal("barracks", b.Def.Id);
        Assert.Equal(0, b.Player);
        Assert.Equal(cell, b.Cell);
        Assert.Equal(cell, e.Cell);
        Assert.Equal((b.X, b.Y), (e.X, e.Y));
        Assert.Equal(b.Def.BuildTicks, e.BuildTicks);
        Assert.False(b.IsComplete);
        var map = match.Data.Map;
        Assert.Equal(7 * map.CellSizeMm, b.X);
        Assert.Equal(3 * map.CellSizeMm, b.Y);
        Assert.Equal(map.CellSizeMm, b.HalfWidth);
        Assert.Equal(map.CellSizeMm, b.HalfHeight);
    }

    [Fact]
    public void Player_one_builds_mirrored_at_the_far_end_of_the_lane()
    {
        var match = NewMatch();
        var a = match.Place(0, "barracks", 6, 2, finish: false);
        var b = match.Place(1, "barracks", 6, 2, finish: false);
        Assert.Equal(match.Data.Map.LengthMm, a.X + b.X);
        Assert.Equal(a.Y, b.Y);
        Assert.Equal(a.Cell, b.Cell);
        var c0 = match.Players[0].Castle;
        var c1 = match.Players[1].Castle;
        Assert.Equal(match.Data.Map.LengthMm, c0.X + c1.X);
        Assert.Equal(c0.Y, c1.Y);
        Assert.Equal(match.Data.Map.WidthMm / 2, c0.Y); // the castle sits on the lane's centre line
    }

    [Fact]
    public void Construction_takes_the_build_time_and_health_grows_with_it()
    {
        var match = NewMatch();
        var def = match.Data.GetBuilding("barracks");
        var b = match.Place(0, "barracks", 6, 2, finish: false);
        int startHp = def.Hp * match.Data.Map.ConstructionStartHpPct / 100;
        Assert.InRange(b.Hp, startHp, startHp + def.Hp / def.BuildTicks + 1);
        Assert.Equal(def.Hp, b.MaxHp);
        Assert.Equal(def.BuildTicks, b.BuildTicks);
        Assert.Equal(1, b.BuildProgressTicks);

        int last = b.Hp;
        var log = new EventLog();
        for (int i = 1; i < def.BuildTicks - 1; i++)
        {
            log.Run(match, 1);
            Assert.False(b.IsComplete);
            Assert.True(b.Hp >= last);
            last = b.Hp;
            Assert.Equal(i + 1, b.BuildProgressTicks);
        }
        Assert.Empty(log.BuildingCompleted);
        Assert.Empty(log.UnitSpawned); // a construction site spawns nothing
        log.Run(match, 1);
        Assert.True(b.IsComplete);
        Assert.Equal(def.Hp, b.Hp);
        var done = Assert.Single(log.BuildingCompleted).E;
        Assert.Equal(b.Id, done.BuildingId);
        Assert.Equal(def, done.Type);
    }

    [Fact]
    public void Damage_taken_during_construction_is_not_repaired_by_finishing()
    {
        var match = NewMatch();
        var b = match.Place(0, "barracks", 6, 2, finish: false);
        match.Debug.Damage(b.Id, 100);
        match.Run(b.BuildTicks);
        Assert.True(b.IsComplete);
        Assert.Equal(b.MaxHp - 100, b.Hp);
    }

    [Fact]
    public void A_construction_site_can_be_destroyed_and_frees_its_cells()
    {
        var match = NewMatch();
        var b = match.Place(0, "barracks", 6, 2, finish: false);
        Assert.Equal(CommandResult.CellOccupied, match.CanPlace(0, "farm", b.Cell));
        match.Debug.Damage(b.Id, b.Hp);
        Assert.False(b.IsAlive);
        Assert.Equal(CommandResult.Ok, match.CanPlace(0, "farm", b.Cell));
        match.Step();
        Assert.Null(match.Buildings.Find(b.Id));
        Assert.Equal(1, match.Players[0].Stats.BuildingsLost);
    }

    [Fact]
    public void A_destroyed_building_raises_an_event_that_still_knows_what_it_was()
    {
        var data = TestData.WithoutCastleAttack();
        var match = NewMatch(data);
        var b = match.Place(1, "archery_range", 14, 0);
        var attacker = match.Spawn(0, "militia", b.X - b.HalfWidth - 600, b.Y);
        match.Debug.Damage(b.Id, b.Hp - 1);
        var log = new EventLog().RunUntil(match, () => !b.IsAlive, 10 * Tps);
        var e = Assert.Single(log.BuildingDestroyed).E;
        Assert.Equal(new BuildingDestroyedEvent(b.Id, 1, b.Def, b.X, b.Y, attacker.Id, 0, true), e);
        Assert.Null(match.Buildings.Find(b.Id));
    }

    [Fact]
    public void Enqueue_reports_the_reason_at_once_and_queues_nothing()
    {
        var match = NewMatch();
        Assert.Equal(CommandResult.UnknownCommand, match.Enqueue(null!));
        Assert.Equal(CommandResult.InvalidPlayer, match.Enqueue(new PlaceBuildingCommand(7, "barracks", new Cell(6, 0))));
        Assert.Equal(CommandResult.UnknownBuildingType, match.Enqueue(new PlaceBuildingCommand(0, "", new Cell(6, 0))));
        Assert.Equal(CommandResult.OutsideBuildZone, match.Enqueue(new PlaceBuildingCommand(0, "barracks", new Cell(int.MaxValue, int.MinValue))));
        Assert.Equal(CommandResult.NotEnoughGold, match.Enqueue(new PlaceBuildingCommand(0, "stable", new Cell(6, 0))));
        Assert.Equal(CommandResult.UnknownUpgrade, match.Enqueue(new UpgradeBuildingCommand(0, 1, "nonsense")));
        Assert.Equal(CommandResult.UnknownBuilding, match.Enqueue(new UpgradeBuildingCommand(0, 424242, "castle_walls")));
        Assert.Equal(CommandResult.UnknownCommand, match.Enqueue(new StrangeCommand(0)));
        match.Run(5);
        Assert.Equal(2, match.Buildings.Count);
        Assert.Equal(200, match.Players[0].Gold);
    }

    private sealed record StrangeCommand(int Player) : Command(Player);

    [Fact]
    public void A_command_applies_exactly_on_its_tick()
    {
        var match = NewMatch();
        match.Run(10);
        var command = new PlaceBuildingCommand(1, "barracks", new Cell(6, 0)) { ApplyTick = 25 };
        Assert.Equal(CommandResult.Ok, match.Enqueue(command));
        match.Run(14);
        Assert.Equal(24, match.Tick);
        Assert.Equal(2, match.Buildings.Count);
        match.Step();
        Assert.Equal(25, match.Tick);
        Assert.Equal(3, match.Buildings.Count);
        Assert.Equal(1, match.Events.BuildingPlaced.Count);
    }

    [Fact]
    public void A_scheduled_command_that_no_longer_works_is_rejected_with_an_event()
    {
        var match = NewMatch();
        // Both are fine when queued, but the gold only pays for one of them.
        var first = new PlaceBuildingCommand(0, "archery_range", new Cell(6, 0)) { ApplyTick = 5 };
        var second = new PlaceBuildingCommand(0, "archery_range", new Cell(8, 0)) { ApplyTick = 5 };
        Assert.Equal(CommandResult.Ok, match.Enqueue(first));
        Assert.Equal(CommandResult.Ok, match.Enqueue(second));
        match.Run(5);
        Assert.Equal(3, match.Buildings.Count);
        var rejected = Assert.Single(match.Events.CommandRejected.AsSpan().ToArray());
        Assert.Equal(0, rejected.Player);
        Assert.Same(second, rejected.Command);
        Assert.Equal(CommandResult.NotEnoughGold, rejected.Reason);
        Assert.Equal(90, match.Players[0].Gold);
    }

    [Fact]
    public void The_order_commands_arrive_in_does_not_change_the_result()
    {
        ulong Play(bool reversed)
        {
            var match = NewMatch(seed: 3);
            var commands = new List<Command>
            {
                new PlaceBuildingCommand(0, "barracks", new Cell(6, 0)) { ApplyTick = 4 },
                new PlaceBuildingCommand(1, "archery_range", new Cell(6, 0)) { ApplyTick = 4 },
                new PlaceBuildingCommand(1, "farm", new Cell(8, 0)) { ApplyTick = 3 },
                new PlaceBuildingCommand(0, "farm", new Cell(8, 0)) { ApplyTick = 6 },
            };
            if (reversed) commands.Reverse();
            foreach (var c in commands) Assert.Equal(CommandResult.Ok, match.Enqueue(c));
            match.Run(60 * Tps);
            return match.Checksum();
        }

        Assert.Equal(Play(false), Play(true));
    }

    [Fact]
    public void A_players_own_commands_keep_their_order_within_a_tick()
    {
        var match = NewMatch();
        // Same cell twice: the first one wins.
        var first = new PlaceBuildingCommand(0, "farm", new Cell(6, 0)) { ApplyTick = 2 };
        var second = new PlaceBuildingCommand(0, "mill", new Cell(6, 0)) { ApplyTick = 2 };
        match.Enqueue(first);
        match.Enqueue(second);
        match.Run(2);
        Assert.Equal("farm", Assert.Single(match.Events.BuildingPlaced.AsSpan().ToArray()).Type.Id);
        Assert.Equal(CommandResult.CellOccupied, Assert.Single(match.Events.CommandRejected.AsSpan().ToArray()).Reason);
    }

    [Fact]
    public void A_race_cannot_place_another_races_buildings()
    {
        var match = NewMatch(TestData.TwoRaces(), race0: "highmark", race1: "verdant");
        Assert.Equal(CommandResult.WrongRace, match.CanPlace(0, "bramble_nest", new Cell(6, 0)));
        Assert.Equal(CommandResult.WrongRace, match.CanPlace(1, "barracks", new Cell(6, 0)));
        Assert.Equal(CommandResult.Ok, match.CanPlace(1, "bramble_nest", new Cell(6, 0)));
        Assert.Equal("verdant_castle", match.Players[1].Castle.Def.Id);
        Assert.Equal("highmark_castle", match.Players[0].Castle.Def.Id);
    }
}
