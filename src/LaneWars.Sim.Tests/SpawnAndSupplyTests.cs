using System.Text.Json.Nodes;
using LaneWars.Sim;
using static LaneWars.Sim.Tests.MatchExtensions;

namespace LaneWars.Sim.Tests;

public class SpawnAndSupplyTests
{
    private static Match Quiet() => NewMatch(TestData.WithoutCastleAttack());

    /// <summary>Ticks from now until the building's next spawn.</summary>
    private static int TicksToSpawn(Match match, Building building, int limit = 2000)
    {
        for (int i = 1; i <= limit; i++)
        {
            match.Step();
            if (match.Events.UnitSpawned.Any(e => e.BuildingId == building.Id)) return i;
        }
        Assert.Fail($"{building.Def.Id} did not spawn within {limit} ticks.");
        return -1;
    }

    /// <summary>Farm, Mill and Bakery side by side in the back row; a Barracks next to the Bakery.</summary>
    private static (Building Farm, Building Mill, Building Bakery) BreadChain(Match match, int player = 0)
    {
        var farm = match.Place(player, "farm", 6, 0);
        var mill = match.Place(player, "mill", 8, 0);
        var bakery = match.Place(player, "bakery", 10, 0);
        return (farm, mill, bakery);
    }

    // ---------------------------------------------------------------- spawning

    [Theory]
    [InlineData("barracks", "militia")]
    [InlineData("archery_range", "longbowman")]
    [InlineData("stable", "knight")]
    [InlineData("monastery", "monk")]
    [InlineData("siege_workshop", "trebuchet")]
    public void A_military_building_spawns_its_unit_on_a_timer(string buildingId, string unitId)
    {
        var match = Quiet();
        var b = match.Place(0, buildingId, 8, 0);
        int interval = b.Def.SpawnIntervalTicks;
        Assert.True(interval > 0);
        Assert.Equal(interval, b.TicksToNextSpawn);
        Assert.Equal(100, b.SpawnSpeedPct);

        Assert.Equal(interval, TicksToSpawn(match, b));
        var e = Assert.Single(match.Events.UnitSpawned.AsSpan().ToArray());
        var unit = match.Units.Find(e.UnitId)!;
        Assert.Equal(unitId, unit.Def.Id);
        Assert.Equal(0, unit.Player);
        Assert.Equal(b.Id, e.BuildingId);
        Assert.Equal(unit.MaxHp, unit.Hp);
        Assert.Equal(match.RoundTick, unit.SpawnTick);
        Assert.Equal(1, match.Players[0].Stats.UnitsSpawned);
        Assert.Equal(1, match.Players[0].Stats.GetSpawned(unit.Def));

        Assert.Equal(interval, TicksToSpawn(match, b)); // and again, one interval later
        Assert.Equal(2, match.Units.Count(0, unitId));
    }

    [Fact]
    public void Spawn_progress_is_visible_while_it_runs()
    {
        var match = Quiet();
        var b = match.Place(0, "barracks", 8, 0);
        int interval = b.Def.SpawnIntervalTicks;
        Assert.Equal(0, b.SpawnProgressPermille);
        match.Run(interval / 2);
        Assert.Equal(500, b.SpawnProgressPermille);
        Assert.Equal(interval - interval / 2, b.TicksToNextSpawn);
        match.Run(interval / 2 - 1);
        Assert.Equal(1, b.TicksToNextSpawn);
        Assert.InRange(b.SpawnProgressPermille, 990, 999);
    }

    [Fact]
    public void Units_appear_in_front_of_their_building_on_the_enemy_side()
    {
        var match = Quiet();
        var mine = match.Place(0, "barracks", 8, 0);
        var theirs = match.Place(1, "barracks", 8, 0);
        var log = new EventLog().Run(match, mine.Def.SpawnIntervalTicks + 2);
        var a = log.UnitSpawned.Single(e => e.E.Player == 0).E;
        var b = log.UnitSpawned.Single(e => e.E.Player == 1).E;
        int reach = mine.HalfWidth + match.Data.Map.CellSizeMm;
        Assert.InRange(a.X, mine.X + mine.HalfWidth, mine.X + reach);
        Assert.InRange(b.X, theirs.X - reach, theirs.X - theirs.HalfWidth);
        Assert.InRange(a.Y, mine.Y - mine.HalfHeight, mine.Y + mine.HalfHeight);
        Assert.Equal(match.Data.Map.LengthMm, a.X + b.X); // mirrored, give or take the random sideways offset
    }

    [Fact]
    public void A_blocked_front_makes_units_appear_beside_the_building_instead()
    {
        var match = Quiet();
        var barracks = match.Place(0, "barracks", 8, 2);
        match.Place(0, "farm", 10, 2); // right in front
        TicksToSpawn(match, barracks);
        var e = match.Events.UnitSpawned[0];
        Assert.True(Math.Abs(e.Y - barracks.Y) > barracks.HalfHeight, "expected the unit beside the building");
        foreach (var b in match.Buildings)
            Assert.False(Math.Abs(e.X - b.X) < b.HalfWidth && Math.Abs(e.Y - b.Y) < b.HalfHeight, $"spawned inside {b.Def.Id}");
    }

    [Fact]
    public void A_spawn_pause_stops_the_timer_and_it_continues_afterwards()
    {
        var match = Quiet();
        var b = match.Place(0, "barracks", 8, 0);
        int interval = b.Def.SpawnIntervalTicks;
        match.Run(100);
        Assert.True(match.Debug.PauseSpawning(b.Id, 60));
        Assert.Equal(60, b.SpawnPauseTicks);
        Assert.Equal(0, b.SpawnSpeedPct);
        Assert.Equal(-1, b.TicksToNextSpawn);
        int progress = b.SpawnProgressPermille;

        var log = new EventLog().Run(match, 60);
        Assert.Equal(progress, b.SpawnProgressPermille);
        Assert.Equal(0, b.SpawnPauseTicks);
        var resumed = Assert.Single(log.BuildingStatusChanged).E;
        Assert.False(resumed.IsPaused);
        Assert.Equal(100, resumed.SpawnSpeedPct);
        Assert.Equal(interval - 100, TicksToSpawn(match, b)); // 60 ticks later than without the pause
    }

    // ---------------------------------------------------------------- Bread

    [Fact]
    public void A_connected_bakery_makes_military_buildings_in_range_spawn_20_percent_faster()
    {
        var match = Quiet();
        var (farm, mill, bakery) = BreadChain(match);
        Assert.True(farm.IsLinked && mill.IsLinked && bakery.IsLinked);
        Assert.True(bakery.IsWorking);
        Assert.Equal(120, bakery.Def.Aura!.SpawnSpeedPct);

        var barracks = match.Place(0, "barracks", 12, 0);
        Assert.True(barracks.IsBoosted);
        Assert.Equal(120, barracks.SpawnSpeedPct);
        int interval = barracks.Def.SpawnIntervalTicks;
        Assert.Equal(interval * 100 / 120, TicksToSpawn(match, barracks)); // 20% more units per minute
        Assert.Equal(interval * 100 / 120, TicksToSpawn(match, barracks));
    }

    [Fact]
    public void A_barracks_outside_the_bakery_range_gets_nothing()
    {
        var match = Quiet();
        var (_, _, bakery) = BreadChain(match);
        var far = match.Place(0, "barracks", 0, 10);
        long dx = far.X - bakery.X, dy = far.Y - bakery.Y;
        Assert.True(dx * dx + dy * dy > (long)bakery.Def.Aura!.RadiusMm * bakery.Def.Aura.RadiusMm);
        Assert.False(far.IsBoosted);
        Assert.Equal(100, far.SpawnSpeedPct);
        Assert.Equal(far.Def.SpawnIntervalTicks, TicksToSpawn(match, far));
    }

    [Fact]
    public void The_bonus_only_reaches_the_owners_own_buildings()
    {
        var match = Quiet();
        BreadChain(match, player: 0);
        var enemy = match.Place(1, "barracks", 12, 0); // same cells on the other side
        Assert.False(enemy.IsBoosted);
    }

    [Fact]
    public void A_mill_without_a_farm_and_a_bakery_without_a_mill_do_not_work()
    {
        var match = Quiet();
        var mill = match.Place(0, "mill", 8, 0);
        var bakery = match.Place(0, "bakery", 10, 0);
        var barracks = match.Place(0, "barracks", 12, 0);
        Assert.False(mill.IsLinked);
        Assert.False(bakery.IsLinked);
        Assert.False(bakery.IsWorking);
        Assert.False(barracks.IsBoosted);

        var farm = match.Place(0, "farm", 6, 0); // the missing first link
        Assert.True(mill.IsLinked);
        Assert.True(bakery.IsLinked);
        Assert.True(barracks.IsBoosted);
        Assert.Equal(farm.Id, mill.SupplierId);
        Assert.Equal(mill.Id, bakery.SupplierId);
        Assert.Equal(0, farm.SupplierId);
    }

    [Fact]
    public void The_three_must_stand_near_each_other_to_connect()
    {
        var match = Quiet();
        var farm = match.Place(0, "farm", 6, 0);
        var mill = match.Place(0, "mill", 12, 0); // two buildings away from the farm
        var bakery = match.Place(0, "bakery", 14, 0);
        Assert.True(Math.Abs(mill.X - farm.X) > mill.Def.Link!.RangeMm);
        Assert.False(mill.IsLinked);
        Assert.False(bakery.IsLinked);

        var closer = match.Place(0, "farm", 10, 0);
        Assert.True(mill.IsLinked);
        Assert.Equal(closer.Id, mill.SupplierId);
        Assert.True(bakery.IsLinked);
    }

    [Fact]
    public void A_chain_under_construction_gives_no_bonus_yet()
    {
        var match = Quiet();
        match.Place(0, "farm", 6, 0);
        match.Place(0, "mill", 8, 0);
        var barracks = match.Place(0, "barracks", 12, 0);
        var bakery = match.Place(0, "bakery", 10, 0, finish: false);
        match.Run(bakery.BuildTicks - 5);
        Assert.False(bakery.IsComplete);
        Assert.False(barracks.IsBoosted);
        match.Run(5);
        Assert.True(bakery.IsComplete);
        Assert.True(barracks.IsBoosted);
    }

    [Theory]
    [InlineData("farm")]
    [InlineData("mill")]
    [InlineData("bakery")]
    public void If_any_link_is_destroyed_the_bonus_stops_until_it_is_rebuilt(string lost)
    {
        var match = Quiet();
        var (farm, mill, bakery) = BreadChain(match);
        var barracks = match.Place(0, "barracks", 12, 0);
        Assert.True(barracks.IsBoosted);

        var victim = lost == "farm" ? farm : lost == "mill" ? mill : bakery;
        var cell = victim.Cell;
        match.Debug.Damage(victim.Id, victim.Hp);
        var log = new EventLog().Run(match, 1);
        Assert.False(barracks.IsBoosted);
        Assert.Equal(100, barracks.SpawnSpeedPct);
        if (lost != "bakery") Assert.False(bakery.IsLinked);
        if (lost == "farm") Assert.False(mill.IsLinked);
        var status = log.BuildingStatusChanged.Single(s => s.E.BuildingId == barracks.Id).E;
        Assert.False(status.IsBoosted);
        Assert.Equal(100, status.SpawnSpeedPct);
        TicksToSpawn(match, barracks); // finishes the interval that was already running
        Assert.Equal(barracks.Def.SpawnIntervalTicks, TicksToSpawn(match, barracks));

        log = new EventLog();
        match.Place(0, lost, cell.X, cell.Y, finish: false);
        match.Debug.FinishConstruction();
        log.Run(match, 1);
        Assert.True(barracks.IsBoosted);
        Assert.Equal(120, barracks.SpawnSpeedPct);
        Assert.True(log.BuildingStatusChanged.Single(s => s.E.BuildingId == barracks.Id).E.IsBoosted);
    }

    [Fact]
    public void Two_bakeries_do_not_stack()
    {
        var match = Quiet();
        BreadChain(match);
        match.Place(0, "bakery", 8, 2); // next to the same mill
        var barracks = match.Place(0, "barracks", 12, 0);
        Assert.Equal(120, barracks.SpawnSpeedPct);
    }

    [Fact]
    public void Bread_does_nothing_for_buildings_that_spawn_no_units()
    {
        var match = Quiet();
        BreadChain(match);
        var market = match.Place(0, "market", 12, 0);
        var quarry = match.Place(0, "quarry", 12, 2);
        Assert.False(market.IsBoosted);
        Assert.False(quarry.IsBoosted);
        match.Run(45 * Tps - 2);
        Assert.Equal(0, match.Players[0].Special); // the quarry is not faster either
    }

    [Fact]
    public void Auras_of_different_building_types_multiply()
    {
        var data = TestData.Patched(r =>
        {
            var furnace = r.Building("farm").Clone(("id", "furnace"), ("name", "Furnace"));
            furnace["aura"] = new JsonObject { ["radiusMm"] = 9000, ["spawnSpeedPct"] = 125 };
            r["buildings.json"]["buildings"]!.AsArray().Add(furnace);
        });
        var match = NewMatch(data);
        BreadChain(match);
        var barracks = match.Place(0, "barracks", 12, 0);
        match.Place(0, "furnace", 12, 2);
        match.Place(0, "furnace", 10, 2);
        Assert.Equal(150, barracks.SpawnSpeedPct); // 120% × 125%, the second furnace adds nothing
    }

    // ---------------------------------------------------------------- growth (next race)

    [Fact]
    public void Young_buildings_spawn_slower_and_mature_ones_faster()
    {
        var data = TestData.TwoRaces();
        var match = NewMatch(data, race0: "verdant", race1: "highmark");
        var growth = data.GetRace("verdant").Growth!;
        Assert.Equal(180 * Tps, growth.MatureAfterTicks);
        var nest = match.Place(0, "bramble_nest", 8, 0);
        int interval = nest.Def.SpawnIntervalTicks;
        Assert.False(nest.IsMature);
        Assert.InRange(TicksToSpawn(match, nest), interval * 140 / 100, interval * 140 / 100 + 2); // +40% interval

        var log = new EventLog().RunUntil(match, () => nest.IsMature, growth.MatureAfterTicks);
        Assert.Equal(growth.MatureAfterTicks, nest.AgeTicks);
        Assert.Equal(115, nest.SpawnSpeedPct);
        var status = log.BuildingStatusChanged.Last(s => s.E.BuildingId == nest.Id).E;
        Assert.True(status.IsMature);
        TicksToSpawn(match, nest);
        Assert.InRange(TicksToSpawn(match, nest), interval * 100 / 115, interval * 100 / 115 + 1); // 15% faster

        // The other race has no growth: its buildings are never young or mature.
        var barracks = match.Place(1, "barracks", 8, 0);
        Assert.Equal(100, barracks.SpawnSpeedPct);
        match.Run(10);
        Assert.False(barracks.IsMature);
    }

    [Fact]
    public void Only_mature_buildings_drip_the_special_resource_when_the_data_says_so()
    {
        var data = TestData.TwoRaces();
        var match = NewMatch(data, race0: "verdant", race1: "highmark");
        var growth = data.GetRace("verdant").Growth!;
        var nest = match.Place(0, "bramble_nest", 8, 0);
        var production = nest.Def.Produces!;
        Assert.True(production.RequiresMature);
        match.Run(growth.MatureAfterTicks - 2);
        Assert.Equal(0, match.Players[0].Special);
        Assert.Equal(0, nest.ProductionProgressPermille);
        match.Run(2 + production.IntervalTicks / 2);
        Assert.InRange(nest.ProductionProgressPermille, 480, 520);
        match.Run(production.IntervalTicks / 2 + 1);
        Assert.Equal(production.Amount, match.Players[0].Special);
        Assert.Equal("sap", match.Players[0].Race.SpecialResourceId);
    }
}
