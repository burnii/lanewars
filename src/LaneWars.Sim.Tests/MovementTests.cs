using LaneWars.Sim;
using static LaneWars.Sim.Tests.MatchExtensions;

namespace LaneWars.Sim.Tests;

public class MovementTests
{
    private static Match Quiet(ulong seed = 1) => NewMatch(TestData.WithoutCastleAttack(), seed);

    private static bool Inside(Building b, int x, int y) => Math.Abs(x - b.X) < b.HalfWidth && Math.Abs(y - b.Y) < b.HalfHeight;

    [Theory]
    [InlineData("militia")]
    [InlineData("knight")]
    [InlineData("trebuchet")]
    public void A_unit_walks_down_the_lane_at_its_speed(string unitId)
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var a = match.Spawn(0, unitId, x - 20000, y);
        var b = match.Spawn(1, unitId, x + 30000, y + 4000);
        match.Run(20);
        Assert.Equal(x - 20000 + 20 * a.Def.MoveSpeed, a.X);
        Assert.Equal(y, a.Y);
        Assert.Equal(x + 30000 - 20 * b.Def.MoveSpeed, b.X); // player 1 walks the other way
        Assert.Equal(UnitAction.Moving, a.Action);
        Assert.True(a.FacingX > 0 && b.FacingX < 0);
    }

    [Fact]
    public void Previous_positions_are_kept_for_interpolation()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var unit = match.Spawn(0, "knight", x, y);
        Assert.Equal((unit.X, unit.Y), (unit.PrevX, unit.PrevY)); // a new unit does not slide in from somewhere
        for (int i = 0; i < 10; i++)
        {
            int beforeX = unit.X, beforeY = unit.Y;
            match.Step();
            Assert.Equal((beforeX, beforeY), (unit.PrevX, unit.PrevY));
            Assert.NotEqual(unit.PrevX, unit.X);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_spawned_unit_leaves_its_base_crosses_the_lane_and_attacks_the_castle(int player)
    {
        var match = Quiet();
        var barracks = match.Place(player, "barracks", 6, 0);
        var castle = match.Players[1 - player].Castle;
        var map = match.Data.Map;
        match.RunUntil(() => match.Units.Count > 0, barracks.Def.SpawnIntervalTicks + 1);
        var unit = match.Units[0];

        // Generous bound: the whole way at walking speed, twice.
        int limit = 2 * map.LengthMm / unit.Def.MoveSpeed;
        match.RunUntil(() => castle.Hp < castle.MaxHp, limit, "the unit should reach the enemy castle");
        Assert.Equal(castle.Id, unit.TargetId);
        Assert.True(match.Players[player].Stats.DamageToCastle > 0);
    }

    [Fact]
    public void Units_keep_their_distance_from_each_other()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        var units = new List<Unit>();
        for (int i = 0; i < 40; i++) units.Add(match.Spawn(0, "militia", x - 30000, y)); // all on one spot
        // Allies only push each other sideways (GAME_DESIGN §9.5), so a stack fans out into a line across the lane.
        match.Run(15 * Tps);

        int radius = units[0].Def.RadiusMm;
        long tooClose = 0;
        for (int i = 0; i < units.Count; i++)
        {
            for (int j = i + 1; j < units.Count; j++)
            {
                long dx = units[i].X - units[j].X, dy = units[i].Y - units[j].Y;
                // Bodies may squeeze a little while they push; centres closer than one radius would be a pile.
                if (dx * dx + dy * dy < (long)radius * radius) tooClose++;
            }
        }
        Assert.Equal(0, tooClose);
        Assert.All(units, u => Assert.InRange(u.Y, radius, match.Data.Map.WidthMm - radius));
    }

    [Fact]
    public void Units_stay_on_the_battlefield()
    {
        var match = Quiet();
        var map = match.Data.Map;
        var corner = match.Spawn(0, "trebuchet", -5000, -5000); // clamped on spawn
        Assert.InRange(corner.X, corner.Def.RadiusMm, map.LengthMm);
        Assert.InRange(corner.Y, corner.Def.RadiusMm, map.WidthMm);
        for (int i = 0; i < 30; i++) match.Spawn(i % 2, "militia", map.LengthMm / 2, i % 2 == 0 ? 0 : map.WidthMm);
        for (int t = 0; t < 20 * Tps; t++)
        {
            match.Step();
            foreach (var u in match.Units)
            {
                Assert.InRange(u.X, u.Def.RadiusMm, map.LengthMm - u.Def.RadiusMm);
                Assert.InRange(u.Y, u.Def.RadiusMm, map.WidthMm - u.Def.RadiusMm);
            }
        }
    }

    [Fact]
    public void Units_from_the_edges_drift_to_the_middle_so_the_armies_meet()
    {
        var match = Quiet();
        var map = match.Data.Map;
        Assert.True(map.LaneHalfWidthMm > 0);
        var top = match.Spawn(0, "militia", map.ZoneDepthMm + 2000, 800);
        var bottom = match.Spawn(1, "militia", map.LengthMm - map.ZoneDepthMm - 2000, map.WidthMm - 800);
        match.RunUntil(() => top.TargetId != 0 || bottom.TargetId != 0, 60 * Tps, "the two should find each other");
        Assert.InRange(top.Y, 800, map.WidthMm / 2);
        match.RunUntil(() => top.Hp < top.MaxHp && bottom.Hp < bottom.MaxHp, 20 * Tps);
    }

    [Fact]
    public void Units_walk_around_buildings_and_never_through_them()
    {
        var match = Quiet();
        // A wall of buildings across the whole base with a single gap at the top row pair.
        var map = match.Data.Map;
        for (int row = 2; row + 2 <= map.ZoneRows; row += 2) match.Place(0, "farm", 10, row);
        var barracks = match.Place(0, "barracks", 6, 8); // behind the wall, far from the gap
        match.Debug.FinishConstruction();
        match.RunUntil(() => match.Units.Count > 0, barracks.Def.SpawnIntervalTicks + 1);
        var unit = match.Units[0];
        int wallFront = map.CellSizeMm * 12;
        for (int t = 0; t < 60 * Tps && unit.X < wallFront + 2000; t++)
        {
            match.Step();
            foreach (var b in match.Buildings)
                Assert.False(Inside(b, unit.X, unit.Y), $"unit walked into {b.Def.Id} at tick {match.Tick}");
        }
        Assert.True(unit.X >= wallFront + 2000, "the unit should have found the gap");
    }

    [Fact]
    public void A_unit_that_is_walled_in_completely_still_gets_out()
    {
        var match = Quiet();
        var map = match.Data.Map;
        for (int row = 0; row + 2 <= map.ZoneRows; row += 2) match.Place(0, "farm", 10, row); // no gap at all
        var unit = match.Spawn(0, "militia", 6 * map.CellSizeMm, 2 * map.CellSizeMm);
        match.RunUntil(() => unit.X > map.ZoneDepthMm, 120 * Tps, "a blocked unit must be let through in the end");
    }

    [Fact]
    public void Attackers_fight_the_enemy_buildings_they_meet_on_the_way_to_the_castle()
    {
        var match = Quiet();
        var map = match.Data.Map;
        // Player 1's base is closed off by a row of farms in front of the castle.
        for (int row = 0; row + 2 <= map.ZoneRows; row += 2) match.Place(1, "farm", 20, row);
        var castle = match.Players[1].Castle;
        var militia = match.Spawn(0, "militia", map.LengthMm - map.ZoneDepthMm - 1000, 3 * map.CellSizeMm);

        match.RunUntil(() => militia.TargetIsBuilding && militia.Action == UnitAction.Attacking, 60 * Tps);
        var target = match.Buildings.Find(militia.TargetId)!;
        Assert.Equal("farm", target.Def.Id);
        match.RunUntil(() => !target.IsAlive, 600 * Tps);
        match.RunUntil(() => militia.TargetId != 0, 5 * Tps, "it goes on to the next building in sight, or to the castle");
        Assert.True(militia.TargetIsBuilding);
        Assert.Equal(castle.MaxHp, castle.Hp);
    }
}
