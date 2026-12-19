using System.Text;
using LaneWars.Sim;

namespace LaneWars.AutoBattle;

/// <summary>
/// A controller that builds a fixed rotation of building types and nothing else, as fast as it can pay for it,
/// optionally after a list of buildings it builds once at the start.
/// Two of them playing each other show how one army composition fares against another at equal gold, which is
/// what the combat matrix and the unit stats are supposed to balance. Also a small example of the
/// <see cref="IAiController"/> interface.
/// </summary>
internal sealed class FixedBuildAi : IAiController
{
    private readonly string[] _once;
    private readonly string[] _buildingIds;
    private int _next;
    private int _skipped;

    public FixedBuildAi(params string[] buildingIds) : this(Array.Empty<string>(), buildingIds) { }

    public FixedBuildAi(string[] once, string[] thenRepeat)
    {
        if (thenRepeat.Length == 0) throw new ArgumentException("A build order needs at least one building to repeat.");
        _once = once;
        _buildingIds = thenRepeat;
    }

    public void OnRoundStarted(Match match, int player) => _next = 0;

    public void Think(Match match, int player, List<Command> commands)
    {
        if (match.RoundTick % SimTime.TicksPerSecond != 0) return;
        var me = match.Players[player];
        // A building that needs special resource the player does not have is passed over for the next one in line,
        // so that an order with a top-tier building does not stand still while the resource trickles in.
        BuildingDef? def = null;
        for (int skip = 0; skip <= _buildingIds.Length && def == null; skip++)
        {
            int index = _next + skip;
            string id = index < _once.Length ? _once[index] : _buildingIds[(index - _once.Length) % _buildingIds.Length];
            var candidate = match.Data.GetBuilding(id);
            if (me.Special < candidate.SpecialCost) continue;
            def = candidate;
            _skipped = skip;
        }
        if (def == null || me.Gold < me.GetGoldCost(def)) return;

        // Rows of buildings with a free row between them, filled from the castle toward the lane: the buildings
        // nearest the castle stand under its fire and are the hardest to reach.
        var map = match.Data.Map;
        int firstColumn = map.CastleCell.X + me.Race.Castle.FootprintW;
        for (int cx = firstColumn; cx + def.FootprintW <= map.ZoneCols; cx += def.FootprintW)
        {
            for (int cy = 0; cy + def.FootprintH <= map.ZoneRows; cy += def.FootprintH + 1)
            {
                var cell = new Cell(cx, cy);
                if (match.CanPlace(player, def, cell) != CommandResult.Ok) continue;
                commands.Add(new PlaceBuildingCommand(player, def.Id, cell));
                // After a passed-over entry the order continues where it was; otherwise it moves on.
                if (_skipped == 0) _next++;
                return;
            }
        }
    }
}

/// <summary>Plays fixed army compositions against each other, each side building nothing else.</summary>
internal static class Matrix
{
    public static int Run(GameData data, Options options)
    {
        var race = data.GetRace(options.P0.Race);
        // Default: every military building on its own. --sets "a;b;a+b" names compositions (a rotation per entry).
        string[][] sets = options.MatrixSets != null
            ? options.MatrixSets.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(set => set.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToArray()
            : race.BuildMenu.Where(b => b.Spawns != null).Select(b => new[] { b.Id }).ToArray();
        foreach (var set in sets)
            foreach (string id in set)
                if (data.FindBuilding(id) is not { Placeable: true } b || b.RaceId != race.Id)
                    throw new ArgumentException($"'{id}' is not a placeable building of race '{race.Id}'.");
        string[] names = sets.Select(set => string.Join("+", set.Select(id => id.Length > 5 ? id[..5] : id))).ToArray();

        int rounds = options.Rounds;
        int maxTicks = options.MaxMinutes * 60 * SimTime.TicksPerSecond;
        int count = sets.Length;
        var wins = new int[count, count];
        var played = new int[count, count];
        var ticks = new long[count, count];

        var jobs = new List<(int A, int B, int Round)>();
        for (int a = 0; a < count; a++)
            for (int b = a; b < count; b++)
                for (int r = 0; r < rounds; r++)
                    jobs.Add((a, b, r));

        var gate = new object();
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, job =>
        {
            bool swapped = (job.Round & 1) == 1;
            var first = sets[swapped ? job.B : job.A];
            var second = sets[swapped ? job.A : job.B];
            var match = new Match(data, new MatchConfig
            {
                Seed = options.Seed + (ulong)job.Round,
                Player0 = new PlayerConfig { RaceId = race.Id, Controller = new FixedBuildAi(first) },
                Player1 = new PlayerConfig { RaceId = race.Id, Controller = new FixedBuildAi(second) },
                RoundsToWin = 1,
            });
            // The special resource is not what this mode measures.
            match.Debug.AddSpecial(0, 1000);
            match.Debug.AddSpecial(1, 1000);
            while (match.Phase == MatchPhase.Playing && match.Tick < maxTicks) match.Step();
            if (match.Phase != MatchPhase.MatchOver) return;
            int winner = swapped ? 1 - match.Winner : match.Winner; // 0 = composition A won
            lock (gate)
            {
                played[job.A, job.B]++;
                ticks[job.A, job.B] += match.RoundTick;
                if (winner == 0) wins[job.A, job.B]++;
            }
        });

        int width = Math.Max(12, names.Max(n => n.Length) + 2);
        var sb = new StringBuilder();
        sb.AppendLine($"Fixed-composition matchups for {race.Id}: each side builds only its rotation, {rounds} rounds per pair.");
        sb.AppendLine("Win rate of the row against the column in percent (average round length in minutes).");
        sb.Append("".PadRight(width + 2));
        foreach (string n in names) sb.Append(n.PadLeft(width));
        sb.AppendLine();
        for (int a = 0; a < count; a++)
        {
            sb.Append("  " + names[a].PadRight(width));
            for (int b = 0; b < count; b++)
            {
                int lo = Math.Min(a, b), hi = Math.Max(a, b);
                int n = played[lo, hi];
                if (n == 0)
                {
                    sb.Append("-".PadLeft(width));
                    continue;
                }
                double rate = 100.0 * wins[lo, hi] / n;
                if (a > b) rate = 100 - rate;
                double minutes = ticks[lo, hi] / (double)n / SimTime.TicksPerSecond / 60;
                sb.Append($"{rate:0} ({minutes:0.0})".PadLeft(width));
            }
            sb.AppendLine();
        }
        Console.Write(sb.ToString());
        return 0;
    }
}
