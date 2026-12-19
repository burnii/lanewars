using System.Text;
using LaneWars.Sim;

namespace LaneWars.AutoBattle;

/// <summary>Plays one round and prints what happened, for debugging the AI and the rules by eye.</summary>
internal static class Trace
{
    public static int Run(GameData data, Options options)
    {
        var player0 = options.P0.ToConfig();
        var player1 = options.SideB.ToConfig();
        string name0 = options.P0.ToString(), name1 = options.SideB.ToString();
        if (options.MatrixSets != null)
        {
            // --sets "a+b;c": fixed build rotations instead of the AI, first entry for player 0, second for player 1.
            var sets = options.MatrixSets.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (sets.Length != 2) throw new ArgumentException("--trace with --sets needs exactly two compositions, e.g. \"barracks;archery_range\".");
            name0 = sets[0];
            name1 = sets[1];
            player0 = new PlayerConfig { RaceId = options.P0.Race, Controller = new FixedBuildAi(sets[0].Split('+')) };
            player1 = new PlayerConfig { RaceId = options.SideB.Race, Controller = new FixedBuildAi(sets[1].Split('+')) };
        }
        var match = new Match(data, new MatchConfig
        {
            Seed = options.TraceSeed!.Value,
            Player0 = player0,
            Player1 = player1,
            RoundsToWin = 1,
        });
        if (options.MatrixSets != null)
        {
            match.Debug.AddSpecial(0, 1000);
            match.Debug.AddSpecial(1, 1000);
        }
        Console.WriteLine($"Trace of seed {options.TraceSeed}: player 0 = {name0}, player 1 = {name1}");
        int maxTicks = options.MaxMinutes * 60 * SimTime.TicksPerSecond;
        int interval = 30 * SimTime.TicksPerSecond;
        while (match.Phase == MatchPhase.Playing && match.Tick < maxTicks)
        {
            match.Step();
            foreach (var e in match.Events.BuildingPlaced)
                if (e.Type.Category != BuildingCategory.Castle)
                    Console.WriteLine($"  {Time(match)}  P{e.Player} builds {e.Type.Id} at {e.Cell}");
            foreach (var e in match.Events.UpgradeStarted)
                Console.WriteLine($"  {Time(match)}  P{e.Player} starts upgrade {e.Upgrade.Id}");
            foreach (var e in match.Events.BuildingDestroyed)
                Console.WriteLine($"  {Time(match)}  P{e.Player} loses {e.Type.Id}");
            foreach (var e in match.Events.CommandRejected)
                Console.WriteLine($"  {Time(match)}  P{e.Player} command rejected: {e.Reason} ({e.Command})");
            if (match.RoundTick % interval == 0) Console.WriteLine(Line(match));
            if (match.RoundTick % (4 * interval) == 0) Console.Write(Map(match));
        }
        Console.WriteLine(Line(match));
        Console.Write(Map(match));
        Console.WriteLine(match.Phase == MatchPhase.MatchOver
            ? $"Player {match.Winner} wins after {Time(match)} ({match.LastRoundEndReason})."
            : $"Not finished after {options.MaxMinutes} minutes.");
        return 0;
    }

    private static string Time(Match match)
    {
        int s = match.RoundTick / SimTime.TicksPerSecond;
        return $"{s / 60,2}:{s % 60:00}";
    }

    private static string Line(Match match)
    {
        var sb = new StringBuilder();
        sb.Append(Time(match));
        foreach (var p in match.Players)
        {
            var units = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var u in match.Units)
                if (u.Player == p.Index) units[u.Def.Id] = units.GetValueOrDefault(u.Def.Id) + 1;
            int buildings = match.Buildings.Count(b => b.Player == p.Index) - 1;
            sb.Append($" | P{p.Index} gold {p.Gold,4} +{p.Income,3} {p.Race.SpecialResourceId} {p.Special} bld {buildings,2} castle {p.Castle.Hp,5} units {units.Values.Sum(),3}");
            if (units.Count > 0) sb.Append(" (" + string.Join(" ", units.Select(kv => $"{kv.Key[..2]}{kv.Value}")) + ")");
        }
        return sb.ToString();
    }

    /// <summary>The battlefield as text, one character per grid cell: letters are buildings, digits are unit counts.</summary>
    public static string Map(Match match)
    {
        var map = match.Data.Map;
        int cols = map.LengthMm / map.CellSizeMm;
        int rows = map.ZoneRows;
        var grid = new char[rows, cols];
        var counts = new int[rows, cols];
        var owner = new int[rows, cols];
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
                grid[y, x] = x < map.ZoneCols || x >= cols - map.ZoneCols ? '.' : ' ';

        foreach (var b in match.Buildings)
        {
            char c = b.Def.Category == BuildingCategory.Castle ? '#' : b.Def.Id[0];
            if (b.Player == 1) c = char.ToUpperInvariant(c);
            if (!b.IsComplete) c = '+';
            for (int y = (b.Y - b.HalfHeight) / map.CellSizeMm; y < (b.Y + b.HalfHeight) / map.CellSizeMm; y++)
                for (int x = (b.X - b.HalfWidth) / map.CellSizeMm; x < (b.X + b.HalfWidth) / map.CellSizeMm; x++)
                    if (x >= 0 && x < cols && y >= 0 && y < rows) grid[y, x] = c;
        }
        foreach (var u in match.Units)
        {
            int x = Math.Clamp(u.X / map.CellSizeMm, 0, cols - 1);
            int y = Math.Clamp(u.Y / map.CellSizeMm, 0, rows - 1);
            counts[y, x]++;
            owner[y, x] |= 1 << u.Player;
        }

        var sb = new StringBuilder();
        sb.AppendLine("    +" + new string('-', cols) + "+   digits = units of player 0, a-i = units of player 1 (a=1), * = both, + = construction");
        for (int y = 0; y < rows; y++)
        {
            sb.Append("    |");
            for (int x = 0; x < cols; x++)
            {
                int n = counts[y, x];
                if (n == 0) sb.Append(grid[y, x]);
                else if (owner[y, x] == 3) sb.Append('*');
                else if (owner[y, x] == 1) sb.Append((char)('0' + Math.Min(n, 9)));
                else sb.Append((char)('a' + Math.Min(n, 9) - 1));
            }
            sb.AppendLine("|");
        }
        sb.AppendLine("    +" + new string('-', cols) + "+");
        return sb.ToString();
    }
}
