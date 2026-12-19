using System.Diagnostics;
using LaneWars.Sim;

namespace LaneWars.AutoBattle;

/// <summary>
/// Measures the cost of one simulation tick in a late-game state: both bases full of buildings and at least
/// the requested number of units fighting in the lane and in the bases.
/// </summary>
internal static class Bench
{
    public static int Run(GameData data, int minUnits)
    {
        var race = data.Races[0];
        var match = new Match(data, new MatchConfig
        {
            Seed = 12345,
            Player0 = new PlayerConfig(race.Id),
            Player1 = new PlayerConfig(race.Id),
            RoundsToWin = 1,
        });
        var map = data.Map;

        // Fill both bases with the build menu in turn, leaving every third row free as a road.
        for (int p = 0; p < 2; p++)
        {
            match.Debug.AddGold(p, 1_000_000);
            match.Debug.AddSpecial(p, 1000);
            int next = 0;
            for (int cy = 0; cy + 2 <= map.ZoneRows; cy += 3)
            {
                for (int cx = 0; cx + 2 <= map.ZoneCols; cx += 2)
                {
                    var def = race.BuildMenu[next % race.BuildMenu.Count];
                    if (match.CanPlace(p, def, new Cell(cx, cy)) != CommandResult.Ok) continue;
                    match.Enqueue(new PlaceBuildingCommand(p, def.Id, new Cell(cx, cy)));
                    match.Step();
                    next++;
                }
            }
        }
        match.Debug.FinishConstruction();
        match.Step();

        var army = race.Units.ToArray();
        var rng = new SimRng(99);
        void TopUp()
        {
            // Reinforcements appear in front of each base, like units leaving it.
            while (match.Units.Count < minUnits)
            {
                for (int p = 0; p < 2; p++)
                {
                    var def = army[rng.Next(army.Length)];
                    int local = map.ZoneDepthMm + rng.Next(map.LaneLengthMm / 2 - 2000);
                    match.Debug.SpawnUnit(p, def.Id, map.MirrorX(p, local), 1000 + rng.Next(map.WidthMm - 2000));
                }
            }
        }

        // Keep the castles alive so the round does not end during the measurement.
        void Protect()
        {
            foreach (var p in match.Players) match.Debug.RestoreHealth(p.Castle.Id);
        }

        TopUp();
        const int warmup = 200;
        const int measured = 2000;
        for (int i = 0; i < warmup && match.Phase == MatchPhase.Playing; i++)
        {
            match.Step();
            TopUp();
        }

        var times = new double[measured];
        long units = 0, events = 0;
        int peak = 0, steps = 0;
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var clock = new Stopwatch();
        for (int i = 0; i < measured && match.Phase == MatchPhase.Playing; i++)
        {
            clock.Restart();
            match.Step();
            clock.Stop();
            times[steps++] = clock.Elapsed.TotalMilliseconds;
            units += match.Units.Count;
            events += match.Events.DamageDealt.Count + match.Events.AttackStarted.Count + match.Events.ProjectileFired.Count;
            if (match.Units.Count > peak) peak = match.Units.Count;
            Protect();
            TopUp();
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        if (steps == 0)
        {
            Console.Error.WriteLine("The round ended before anything could be measured.");
            return 1;
        }
        Array.Resize(ref times, steps);
        Array.Sort(times);
        Console.WriteLine($"Bench: {steps} ticks with >= {minUnits} units (avg {units / steps}, peak {peak}), {match.Buildings.Count} buildings, {match.Projectiles.Count} projectiles in flight at the end");
        Console.WriteLine($"  ms per tick   avg {times.Average():0.000}   median {times[steps / 2]:0.000}   p99 {times[(int)(steps * 0.99)]:0.000}   max {times[^1]:0.000}");
        Console.WriteLine($"  budget        a tick is 50 ms of game time, so the average tick uses {times.Average() / 50 * 100:0.00}% of real time");
        Console.WriteLine($"  per tick      {events / (double)steps:0} combat events, {allocated / (double)steps:0} bytes allocated (includes the top-up spawns of this benchmark)");
        if (match.Phase != MatchPhase.Playing) Console.WriteLine("  note: the round ended during the measurement");
        return 0;
    }
}
