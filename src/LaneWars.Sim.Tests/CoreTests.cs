using System.Reflection;
using LaneWars.Sim;

namespace LaneWars.Sim.Tests;

public class CoreTests
{
    [Fact]
    public void Simulation_runs_at_twenty_ticks_per_second()
    {
        Assert.Equal(20, SimTime.TicksPerSecond);
        Assert.Equal(50, SimTime.MsPerTick);
    }

    [Fact]
    public void Simulation_assembly_holds_no_floating_point_state_and_no_engine_reference()
    {
        var assembly = typeof(Match).Assembly;
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (var type in assembly.GetTypes())
        {
            foreach (var field in type.GetFields(all))
            {
                var t = field.FieldType;
                Assert.False(t == typeof(float) || t == typeof(double) || t == typeof(decimal), $"{type.FullName}.{field.Name} is {t.Name}");
            }
        }
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(), a => a.Name!.StartsWith("Godot", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(0L, 0)]
    [InlineData(1L, 1)]
    [InlineData(2L, 1)]
    [InlineData(3L, 1)]
    [InlineData(4L, 2)]
    [InlineData(15L, 3)]
    [InlineData(16L, 4)]
    [InlineData(17L, 4)]
    [InlineData(999_999L, 999)]
    [InlineData(1_000_000L, 1000)]
    [InlineData(19_600_000_000L, 140_000)]
    [InlineData(4_611_686_014_132_420_609L, 2_147_483_647)]
    public void Integer_square_root_is_the_exact_floor(long value, int expected)
        => Assert.Equal(expected, IntMath.Sqrt(value));

    [Fact]
    public void Integer_square_root_is_exact_around_every_square()
    {
        for (long root = 1; root < 200_000; root += 37)
        {
            Assert.Equal(root, IntMath.Sqrt(root * root));
            Assert.Equal(root - 1, IntMath.Sqrt(root * root - 1));
            Assert.Equal(root, IntMath.Sqrt(root * root + 1));
        }
    }

    [Fact]
    public void Distance_to_a_rectangle_is_zero_inside_and_measured_from_the_edge_outside()
    {
        Assert.Equal(0, IntMath.DistToRect(10, 10, 0, 0, 20, 20));
        Assert.Equal(30, IntMath.DistToRect(50, 0, 0, 0, 20, 20));
        Assert.Equal(30, IntMath.DistToRect(0, -50, 0, 0, 20, 20));
        Assert.Equal(50, IntMath.DistToRect(50, 60, 0, 0, 20, 20)); // 30-40-50 triangle off the corner
    }

    [Fact]
    public void Rng_repeats_for_the_same_seed_and_differs_for_another()
    {
        var a = new SimRng(42);
        var b = new SimRng(42);
        var c = new SimRng(43);
        bool anyDifferent = false;
        for (int i = 0; i < 1000; i++)
        {
            ulong x = a.NextULong();
            Assert.Equal(x, b.NextULong());
            if (x != c.NextULong()) anyDifferent = true;
        }
        Assert.True(anyDifferent);
    }

    [Fact]
    public void Rng_stays_inside_the_requested_range_and_reaches_both_ends()
    {
        var rng = new SimRng(7);
        bool low = false, high = false;
        for (int i = 0; i < 10_000; i++)
        {
            int v = rng.Range(-3, 3);
            Assert.InRange(v, -3, 3);
            low |= v == -3;
            high |= v == 3;
            Assert.InRange(rng.Next(10), 0, 9);
        }
        Assert.True(low && high);
        Assert.Equal(0, rng.Next(1));
        Assert.Equal(5, rng.Range(5, 5));
    }

    [Fact]
    public void Derived_seeds_are_independent_per_salt()
    {
        Assert.NotEqual(SimRng.Derive(1, 1), SimRng.Derive(1, 2));
        Assert.NotEqual(SimRng.Derive(1, 1), SimRng.Derive(2, 1));
        Assert.Equal(SimRng.Derive(9, 4), SimRng.Derive(9, 4));
    }

    [Theory]
    [InlineData("normal", 100, 150, 100, 70)]
    [InlineData("pierce", 200, 75, 90, 35)]
    [InlineData("magic", 125, 75, 200, 35)]
    [InlineData("siege", 100, 50, 100, 150)]
    [InlineData("chaos", 100, 100, 100, 100)]
    public void Combat_matrix_matches_the_design_document(string attack, int light, int medium, int heavy, int fortified)
    {
        var combat = TestData.Real.Combat;
        int a = combat.AttackTypeIndex(attack);
        Assert.True(a >= 0);
        Assert.Equal(light, combat.DamagePct(a, combat.ArmorTypeIndex("light")));
        Assert.Equal(medium, combat.DamagePct(a, combat.ArmorTypeIndex("medium")));
        Assert.Equal(heavy, combat.DamagePct(a, combat.ArmorTypeIndex("heavy")));
        Assert.Equal(fortified, combat.DamagePct(a, combat.ArmorTypeIndex("fortified")));
    }

    [Fact]
    public void The_two_sides_of_the_map_mirror_each_other()
    {
        var map = TestData.Real.Map;
        Assert.Equal(2 * map.ZoneCols * map.CellSizeMm + map.LaneLengthMm, map.LengthMm);
        Assert.Equal(map.ZoneRows * map.CellSizeMm, map.WidthMm);
        var cell = new Cell(5, 2);
        int x0 = map.FootprintCenterX(0, cell, 2);
        int x1 = map.FootprintCenterX(1, cell, 2);
        Assert.Equal(map.LengthMm, x0 + x1);
        Assert.Equal(6 * map.CellSizeMm, x0);
        Assert.Equal(3 * map.CellSizeMm, map.FootprintCenterY(cell, 2));
        Assert.Equal(1, MapDef.Forward(0));
        Assert.Equal(-1, MapDef.Forward(1));
    }

    [Fact]
    public void World_positions_convert_to_each_players_own_cells()
    {
        var map = TestData.Real.Map;
        int s = map.CellSizeMm;
        Assert.Equal(new Cell(0, 0), map.WorldToCell(0, 1, 1));
        Assert.Equal(new Cell(3, 2), map.WorldToCell(0, 3 * s + 10, 2 * s + 10));
        Assert.Equal(new Cell(3, 2), map.WorldToCell(1, map.LengthMm - 3 * s - 10, 2 * s + 10));
        Assert.False(map.IsCellInZone(map.WorldToCell(0, map.LengthMm / 2, 100)));
        Assert.False(map.IsCellInZone(map.WorldToCell(0, -5, 100)));
        Assert.True(map.IsInZone(0, 10));
        Assert.False(map.IsInZone(0, map.LengthMm / 2));
        Assert.True(map.IsInZone(1, map.LengthMm - 10));
    }

    [Fact]
    public void A_cursor_position_gives_the_cell_that_centres_the_footprint_on_it()
    {
        var map = TestData.Real.Map;
        for (int player = 0; player < 2; player++)
        {
            var cell = new Cell(6, 4);
            int x = map.FootprintCenterX(player, cell, 2);
            int y = map.FootprintCenterY(cell, 2);
            Assert.Equal(cell, map.WorldToFootprintCell(player, x, y, 2, 2));
            Assert.Equal(cell, map.WorldToFootprintCell(player, x + 300, y - 300, 2, 2));
            var odd = new Cell(6, 4);
            Assert.Equal(odd, map.WorldToFootprintCell(player, map.FootprintCenterX(player, odd, 1), map.FootprintCenterY(odd, 1), 1, 1));
        }
    }

    [Fact]
    public void Entity_ids_are_unique_ascending_and_found_by_id()
    {
        var match = MatchExtensions.NewMatch(TestData.WithoutCastleAttack());
        var (x, y) = match.LaneCentre();
        var a = match.Spawn(0, "militia", x - 30000, y);
        var b = match.Spawn(0, "knight", x - 32000, y);
        Assert.True(b.Id > a.Id);
        Assert.Same(a, match.Units.Find(a.Id));
        Assert.True(match.Units.TryGet(b.Id, out var found));
        Assert.Same(b, found);
        Assert.Null(match.Units.Find(999_999));
        int last = 0;
        foreach (var u in match.Units)
        {
            Assert.True(u.Id > last);
            last = u.Id;
        }
        // Buildings and units share one id space, so an id names exactly one thing.
        foreach (var building in match.Buildings) Assert.Null(match.Units.Find(building.Id));
    }
}
