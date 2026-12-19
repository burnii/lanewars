using LaneWars.Sim;
using Xunit.Abstractions;
using static LaneWars.Sim.Tests.MatchExtensions;

namespace LaneWars.Sim.Tests;

/// <summary>
/// GAME_DESIGN §9.5: units of one side never block each other. Every test here jams a crowd somewhere and
/// measures how long a unit "walks on the spot": its action is <see cref="UnitAction.Moving"/> (it has
/// somewhere to go and nothing to hit) but it does not get anywhere.
/// </summary>
public class CrowdTests
{
    /// <summary>No unit may walk on the spot for longer than this.</summary>
    private const int MaxStandSeconds = 2;

    private readonly ITestOutputHelper _output;

    public CrowdTests(ITestOutputHelper output) => _output = output;

    private static Match Quiet(ulong seed = 1) => NewMatch(TestData.WithoutCastleAttack(), seed);

    /// <summary>Follows every unit and remembers the longest time one of them walked without getting anywhere.</summary>
    private sealed class StandWatch
    {
        private const int SpotMm = 600;
        private readonly Dictionary<int, (int X, int Y, int Since)> _spots = new();

        public int LongestTicks { get; private set; }
        public int LongestUnit { get; private set; }
        public int LongestAtTick { get; private set; }

        public void Observe(Match match)
        {
            foreach (var u in match.Units)
            {
                if (u.Def.MoveSpeed == 0) continue; // test dummies
                bool known = _spots.TryGetValue(u.Id, out var spot);
                bool left = !known || Math.Abs(u.X - spot.X) > SpotMm || Math.Abs(u.Y - spot.Y) > SpotMm;
                if (left || u.Action != UnitAction.Moving)
                {
                    _spots[u.Id] = (u.X, u.Y, match.Tick);
                    continue;
                }
                int stood = match.Tick - spot.Since;
                if (stood <= LongestTicks) continue;
                LongestTicks = stood;
                LongestUnit = u.Id;
                LongestAtTick = match.Tick;
            }
        }
    }

    private void Report(string what, StandWatch watch, string extra = "")
        => _output.WriteLine($"{what}: longest walk on the spot {watch.LongestTicks / (double)Tps:0.00} s (unit {watch.LongestUnit}, tick {watch.LongestAtTick}) {extra}");

    private static void AssertNobodyStood(StandWatch watch)
        => Assert.True(watch.LongestTicks <= MaxStandSeconds * Tps,
            $"unit {watch.LongestUnit} walked on the spot for {watch.LongestTicks / (double)Tps:0.0} s (until tick {watch.LongestAtTick})");

    /// <summary>Spawns a block of units of one player, filling cells column by column.</summary>
    private static List<Unit> SpawnBlock(Match match, int player, string unitId, int count, int localX0, int y0, int y1, int spacing)
    {
        var map = match.Data.Map;
        var units = new List<Unit>();
        int x = localX0, y = y0;
        for (int i = 0; i < count; i++)
        {
            units.Add(match.Spawn(player, unitId, map.MirrorX(player, x), y));
            y += spacing;
            if (y > y1)
            {
                y = y0;
                x += spacing;
            }
        }
        return units;
    }

    /// <summary>Closes the zone of a player with a wall of farms at a column pair, leaving exactly one free cell.</summary>
    private static void WallWithOneGap(Match match, int player, int column, int gapRow)
    {
        var map = match.Data.Map;
        int row = 0;
        while (row < map.ZoneRows)
        {
            if (row == gapRow)
            {
                row++;
                continue;
            }
            if (row + 1 < map.ZoneRows && row + 1 != gapRow)
            {
                match.Place(player, "farm", column, row);
                row += 2;
                continue;
            }
            // A single row is left over next to the gap or at the edge: close it one column further on.
            match.Place(player, "farm", column + 2, row - 1);
            row++;
        }
    }

    [Theory]
    [InlineData(0, "militia", 300)]
    [InlineData(1, "militia", 300)]
    [InlineData(0, "knight", 150)]
    public void A_crowd_passes_a_gap_of_one_cell_without_anybody_standing(int player, string unitId, int count)
    {
        var match = Quiet();
        var map = match.Data.Map;
        WallWithOneGap(match, player, 18, 6);
        var units = SpawnBlock(match, player, unitId, count, 1000, 1000, map.WidthMm - 1000, 1100);
        var watch = new StandWatch();
        var inside = new HashSet<int>();
        int done = -1;
        for (int t = 0; t < 180 * Tps && done < 0; t++)
        {
            match.Step();
            watch.Observe(match);
            foreach (var b in match.Buildings)
                foreach (var u in units)
                    if (Math.Abs(u.X - b.X) < b.HalfWidth - u.Radius && Math.Abs(u.Y - b.Y) < b.HalfHeight - u.Radius) inside.Add(u.Id);
            if (units.TrueForAll(u => map.MirrorX(player, u.X) > map.ZoneDepthMm)) done = t;
        }
        Report($"gap, {count} {unitId}, player {player}", watch, (done < 0 ? "- NOT all out after 180 s" : $"- all out after {done / (double)Tps:0.0} s") + $", {inside.Count} walked through a building");
        Assert.True(done >= 0, "every unit should have left the base through the gap");
        Assert.True(inside.Count == 0, $"{inside.Count} units walked through a building instead of through the gap");
        AssertNobodyStood(watch);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_crowd_behind_the_castle_flows_around_it(int player)
    {
        var match = Quiet();
        var map = match.Data.Map;
        var castle = match.Players[player].Castle;
        // Directly behind the castle, as wide as the castle: the straight way out is closed.
        var units = SpawnBlock(match, player, "militia", 300, 1000, castle.Y - castle.HalfHeight, castle.Y + castle.HalfHeight, 900);
        var watch = new StandWatch();
        int done = -1;
        for (int t = 0; t < 120 * Tps && done < 0; t++)
        {
            match.Step();
            watch.Observe(match);
            if (units.TrueForAll(u => map.MirrorX(player, u.X) > map.ZoneDepthMm)) done = t;
        }
        Report($"around the castle, player {player}", watch, done < 0 ? "- NOT all out after 120 s" : $"- all out after {done / (double)Tps:0.0} s");
        Assert.True(done >= 0, "every unit should have walked around the castle into the lane");
        AssertNobodyStood(watch);
    }

    [Fact]
    public void A_second_wave_walks_into_a_fighting_front_line_and_finds_something_to_hit()
    {
        var match = Quiet();
        var map = match.Data.Map;
        var (x, y) = match.LaneCentre();
        // A line of tough targets across the middle of the lane, a first wave already fighting it.
        var line = new List<Unit>();
        for (int i = -7; i <= 7; i++) line.Add(match.Spawn(1, "dummy_heavy", x + 6000, y + i * 1100));
        SpawnBlock(match, 0, "militia", 40, x - 2000, y - 6000, y + 6000, 1000);
        var watch = new StandWatch();
        for (int t = 0; t < 8 * Tps; t++)
        {
            match.Step();
            watch.Observe(match);
            foreach (var d in line) match.Debug.RestoreHealth(d.Id); // the line holds
        }
        var second = SpawnBlock(match, 0, "militia", 120, x - 14000, y - 5000, y + 5000, 1000);
        var fought = new HashSet<int>();
        for (int t = 0; t < 25 * Tps; t++)
        {
            match.Step();
            watch.Observe(match);
            foreach (var d in line) match.Debug.RestoreHealth(d.Id); // the line holds
            foreach (var u in second)
                if (u.Action == UnitAction.Attacking) fought.Add(u.Id);
        }
        int fighting = fought.Count;
        Report("second wave into a front line", watch, $"- {fighting} of {second.Count} of the second wave are fighting");
        AssertNobodyStood(watch);
        Assert.True(fighting >= second.Count * 9 / 10, $"only {fighting} of {second.Count} units of the second wave found something to hit");
    }

    [Fact]
    public void Two_armies_that_meet_head_on_keep_everybody_busy()
    {
        var match = Quiet();
        var (x, y) = match.LaneCentre();
        SpawnBlock(match, 0, "militia", 150, x - 16000, y - 6000, y + 6000, 1000);
        SpawnBlock(match, 1, "militia", 150, x - 16000, y - 6000, y + 6000, 1000);
        var watch = new StandWatch();
        for (int t = 0; t < 60 * Tps && match.Units.Count(0) > 0 && match.Units.Count(1) > 0; t++)
        {
            match.Step();
            watch.Observe(match);
        }
        Report("150 against 150", watch);
        AssertNobodyStood(watch);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Units_that_spawn_behind_and_beside_the_castle_reach_the_lane(int player)
    {
        var match = Quiet();
        var map = match.Data.Map;
        var castle = map.CastleCell;
        // Spawners packed behind the castle and along both of its sides.
        for (int row = castle.Y - 2; row <= castle.Y + 4; row += 2) match.Place(player, "barracks", castle.X - 2, row);
        for (int col = castle.X; col <= castle.X + 2; col += 2)
        {
            match.Place(player, "barracks", col, castle.Y - 2);
            match.Place(player, "barracks", col, castle.Y + 4);
        }
        var watch = new StandWatch();
        int left = 0, spawned = 0;
        var seen = new HashSet<int>();
        for (int t = 0; t < 240 * Tps; t++)
        {
            match.Step();
            watch.Observe(match);
            match.Debug.RestoreHealth(match.Players[1 - player].Castle.Id); // the round goes on
            spawned += match.Events.UnitSpawned.Count;
            foreach (var u in match.Units)
                if (u.Player == player && map.MirrorX(player, u.X) > map.ZoneDepthMm && seen.Add(u.Id)) left++;
        }
        Report($"spawners around the castle, player {player}", watch, $"- {left} of {spawned} units reached the lane");
        AssertNobodyStood(watch);
        // The last spawns are still on their way out.
        Assert.True(left >= spawned - 20, $"only {left} of {spawned} units reached the lane");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_crowd_spread_over_the_whole_base_funnels_into_the_lane(int player)
    {
        var match = Quiet();
        var map = match.Data.Map;
        Assert.True(map.LaneRowFirst > 0 && map.LaneRowLast < map.ZoneRows - 1, "the base should be wider than the lane");
        // Buildings on both flanks of the mouth make the funnel a real one.
        for (int row = 0; row + 2 <= map.LaneRowFirst; row += 2) match.Place(player, "farm", map.ZoneCols - 2, row);
        for (int row = map.LaneRowLast + 1; row + 2 <= map.ZoneRows; row += 2) match.Place(player, "farm", map.ZoneCols - 2, row);
        var units = SpawnBlock(match, player, "militia", 400, 34000, 600, map.WidthMm - 600, 1000);
        var watch = new StandWatch();
        int bandLow = map.WidthMm / 2 - map.LaneHalfWidthMm, bandHigh = map.WidthMm / 2 + map.LaneHalfWidthMm;
        int done = -1;
        for (int t = 0; t < 120 * Tps && done < 0; t++)
        {
            match.Step();
            watch.Observe(match);
            if (units.TrueForAll(u => map.MirrorX(player, u.X) > map.ZoneDepthMm + 4000)) done = t;
        }
        Report($"funnel out of the base, player {player}", watch, done < 0 ? "- NOT all out after 120 s" : $"- all out after {done / (double)Tps:0.0} s");
        Assert.True(done >= 0, "every unit should have reached the lane");
        Assert.All(units, u => Assert.InRange(u.Y, bandLow - 1000, bandHigh + 1000));
        AssertNobodyStood(watch);
    }

    [Fact]
    public void A_crowd_funnels_from_the_lane_into_the_enemy_base_and_everybody_reaches_the_castle()
    {
        var match = Quiet();
        var map = match.Data.Map;
        var castle = match.Players[1].Castle;
        // The defender's flanks are built up, so the way in is the mouth and the ground in front of the castle.
        for (int row = 0; row + 2 <= map.LaneRowFirst; row += 2) match.Place(1, "farm", map.ZoneCols - 2, row);
        for (int row = map.LaneRowLast + 1; row + 2 <= map.ZoneRows; row += 2) match.Place(1, "farm", map.ZoneCols - 2, row);
        var units = SpawnBlock(match, 0, "militia", 300, map.ZoneDepthMm + 30000, map.WidthMm / 2 - 7000, map.WidthMm / 2 + 7000, 1000);
        var watch = new StandWatch();
        var fought = new HashSet<int>();
        for (int t = 0; t < 60 * Tps; t++)
        {
            match.Step();
            watch.Observe(match);
            match.Debug.RestoreHealth(castle.Id);
            foreach (var u in units)
                if (u.Action == UnitAction.Attacking && u.TargetIsBuilding) fought.Add(u.Id);
        }
        Report("funnel into the enemy base", watch, $"- {fought.Count} of {units.Count} attacked a building");
        AssertNobodyStood(watch);
        Assert.Equal(units.Count, fought.Count);
    }
}
