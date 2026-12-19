using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaneWars.Sim;

namespace LaneWars.AutoBattle;

/// <summary>
/// Measures which army composition beats which. Every short rotation of military buildings of one race plays
/// every rotation of the other as a fixed build order, both with the same simple start. From the table of
/// results come
///   - the answer table the AI uses (ai.json, "counters"): the best rotation against each enemy rotation,
///   - a balance figure that does not depend on any AI: the win rate when both sides pick their rotation as
///     well as possible (the value of the table as a game, found by fictitious play).
/// </summary>
internal static class Counters
{
    /// <summary>Shares of a rotation are counted in sixths, so that rotations of one, two and three compare directly.</summary>
    private const int ShareUnit = 6;

    private sealed class Side
    {
        public RaceDef Race = null!;
        public string[] Buildings = Array.Empty<string>();
        public HashSet<string> PlainBuildings = new(StringComparer.Ordinal);
        public List<string[]> Rotations = new();
        public List<string> Keys = new();
        public List<SideSpec> Specs = new();
        public List<int[]> Shares = new();
        /// <summary>Rotations without top-tier buildings: only these are offered to the AI as answers.</summary>
        public List<bool> Plain = new();
    }

    private sealed class Table
    {
        public Side Us = null!, Them = null!;
        /// <summary>Win share of our rotation i against their rotation j.</summary>
        public double[,] Win = new double[0, 0];
        public double Value;
        public double[] OurMix = Array.Empty<double>(), TheirMix = Array.Empty<double>();
    }

    public static int Run(GameData data, Options options, string dataDir)
    {
        int rounds = options.RoundsGiven ? options.Rounds : 4;
        int maxTicks = options.MaxMinutes * 60 * SimTime.TicksPerSecond;
        var sides = data.Races.Select(r => MakeSide(data, r, options.MaxRotation)).ToList();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long played = 0;

        var tables = new List<Table>();
        for (int a = 0; a < sides.Count; a++)
        {
            for (int b = a; b < sides.Count; b++)
            {
                var us = sides[a];
                var them = sides[b];
                var win = new double[us.Rotations.Count, them.Rotations.Count];
                var jobs = new List<(int I, int J)>();
                for (int i = 0; i < us.Rotations.Count; i++)
                    for (int j = a == b ? i + 1 : 0; j < them.Rotations.Count; j++) jobs.Add((i, j));
                Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, job =>
                {
                    double points = 0;
                    for (int r = 0; r < rounds; r++)
                    {
                        var result = Batch.PlayRound(data, us.Specs[job.I], them.Specs[job.J], options.Seed + (ulong)r, (r & 1) == 1, maxTicks);
                        points += result.WinnerSide == 0 ? 1 : result.WinnerSide < 0 ? 0.5 : 0;
                    }
                    win[job.I, job.J] = points / rounds;
                    Interlocked.Add(ref played, rounds);
                });
                if (a == b)
                {
                    for (int i = 0; i < us.Rotations.Count; i++)
                    {
                        win[i, i] = 0.5;
                        for (int j = 0; j < i; j++) win[i, j] = 1 - win[j, i];
                    }
                }
                tables.Add(Solve(new Table { Us = us, Them = them, Win = win }));
                if (a != b) tables.Add(Solve(new Table { Us = them, Them = us, Win = Flip(win) }));
            }
        }
        clock.Stop();

        var sb = new StringBuilder();
        sb.AppendLine($"Counter table: {played} rounds between fixed rotations of up to {options.MaxRotation} buildings ({rounds} per pair, start: first building, then one income building) in {clock.Elapsed.TotalSeconds:0} s.");
        sb.AppendLine();
        sb.AppendLine("Balance when both sides choose their rotation as well as possible (no AI involved):");
        foreach (var t in tables)
        {
            if (string.CompareOrdinal(t.Us.Race.Id, t.Them.Race.Id) > 0) continue;
            double mean = 0;
            foreach (double w in t.Win) mean += w / t.Win.Length;
            sb.AppendLine($"  {t.Us.Race.Id} vs {t.Them.Race.Id}: {t.Us.Race.Id} wins {100 * t.Value:0.0}%   (over all pairs of rotations, well chosen or not: {100 * mean:0.0}%)");
            sb.AppendLine($"    {t.Us.Race.Id} plays   {Mix(t.Us, t.OurMix)}");
            sb.AppendLine($"    {t.Them.Race.Id} plays   {Mix(t.Them, t.TheirMix)}");
        }
        sb.AppendLine();
        sb.AppendLine("Strongest rotations by average result against every enemy rotation:");
        foreach (var t in tables)
        {
            var avg = Enumerable.Range(0, t.Us.Rotations.Count)
                .Select(i => (Key: t.Us.Keys[i], Avg: Enumerable.Range(0, t.Them.Rotations.Count).Average(j => t.Win[i, j])))
                .OrderByDescending(x => x.Avg).Take(5);
            sb.AppendLine($"  {t.Us.Race.Id} against {t.Them.Race.Id}:  " + string.Join(",  ", avg.Select(x => $"{x.Key} {100 * x.Avg:0}%")));
        }
        sb.AppendLine();
        sb.AppendLine("How often each building is part of the best answer to an enemy rotation, and of the equilibrium mix:");
        foreach (var t in tables)
        {
            sb.AppendLine($"  {t.Us.Race.Id} against {t.Them.Race.Id}");
            var answers = Enumerable.Range(0, t.Them.Rotations.Count).Select(j => AnswerText(t, j).Split('+')).ToArray();
            foreach (string building in t.Us.Buildings)
            {
                int inAnswers = answers.Count(answer => answer.Contains(building));
                double inMix = Enumerable.Range(0, t.Us.Rotations.Count).Where(i => t.Us.Rotations[i].Contains(building)).Sum(i => t.OurMix[i]);
                int own = t.Us.Keys.IndexOf(building);
                string aloneText = own < 0 ? "   -" : $"{100 * Enumerable.Range(0, t.Them.Rotations.Count).Average(j => t.Win[own, j]),3:0}%";
                sb.AppendLine($"    {building,-18} in {inAnswers,2} of {answers.Length} answers   in the equilibrium mix {100 * inMix,3:0}%   alone against all rotations {aloneText}");
            }
        }
        Console.Write(sb.ToString());

        var json = new JsonArray();
        foreach (var t in tables)
        {
            var responses = new JsonObject();
            for (int j = 0; j < t.Them.Rotations.Count; j++) responses[t.Them.Keys[j]] = AnswerText(t, j);
            json.Add(new JsonObject
            {
                ["race"] = t.Us.Race.Id,
                ["against"] = t.Them.Race.Id,
                ["default"] = t.Us.Keys[BestAgainstMix(t)],
                ["responses"] = responses,
            });
        }

        string outDir = Path.Combine(Paths.FindRepoRoot(dataDir), "out");
        Directory.CreateDirectory(outDir);
        string csv = Path.Combine(outDir, "counters.csv");
        using (var w = new StreamWriter(csv))
        {
            w.WriteLine("race,against,rotation,enemy_rotation,win_pct");
            foreach (var t in tables)
                for (int i = 0; i < t.Us.Rotations.Count; i++)
                    for (int j = 0; j < t.Them.Rotations.Count; j++)
                        w.WriteLine($"{t.Us.Race.Id},{t.Them.Race.Id},{t.Us.Keys[i]},{t.Them.Keys[j]},{100 * t.Win[i, j]:0}");
        }
        Console.WriteLine();
        Console.WriteLine($"Wrote {csv}");

        if (options.Write)
        {
            // Replace only the "counters" entry of ai.json; write to a temporary file first so that a reader never
            // sees half a file.
            string path = Path.Combine(dataDir, "ai.json");
            var root = JsonNode.Parse(File.ReadAllText(path), null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })!.AsObject();
            root["counters"] = json;
            string temp = path + ".tmp";
            File.WriteAllText(temp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
            File.Move(temp, path, overwrite: true);
            Console.WriteLine($"Wrote the counters section of {path}");
        }
        else
        {
            Console.WriteLine("ai.json not changed (pass --write to replace its \"counters\" section).");
        }
        return 0;
    }

    private static Side MakeSide(GameData data, RaceDef race, int maxRotation)
    {
        var side = new Side { Race = race };
        var military = race.BuildMenu.Where(b => b.Spawns != null).ToList();
        side.Buildings = military.Select(b => b.Id).ToArray();
        side.PlainBuildings = military.Where(b => b.SpecialCost == 0).Select(b => b.Id).ToHashSet(StringComparer.Ordinal);
        string? income = race.BuildMenu
            .Where(b => b.Spawns == null && b.Income > 0 && b.Link == null && b.Aura == null)
            .OrderByDescending(b => b.Income).Select(b => b.Id).FirstOrDefault();
        string? producer = race.BuildMenu.Where(b => b.Spawns == null && b.Produces is { RequiresMature: false }).Select(b => b.Id).FirstOrDefault();

        foreach (var rotation in Multisets(side.Buildings, maxRotation))
        {
            var defs = rotation.Select(data.GetBuilding).ToArray();
            var first = defs.FirstOrDefault(d => d.SpecialCost == 0);
            if (first == null) continue; // only top-tier buildings: nothing to build until the special resource arrives
            var start = new List<string> { first.Id };
            if (income != null) start.Add(income);
            if (producer != null && defs.Any(d => d.SpecialCost > 0)) start.Add(producer);
            string key = string.Join("+", rotation);
            side.Rotations.Add(rotation);
            side.Keys.Add(key);
            side.Specs.Add(new SideSpec(race.Id, SideSpec.BuildOrder, string.Join("+", start) + ">" + key));
            side.Plain.Add(defs.All(d => d.SpecialCost == 0));
            side.Shares.Add(side.Buildings.Select(b => rotation.Count(x => x == b) * ShareUnit / rotation.Length).ToArray());
        }
        return side;
    }

    private static double[,] Flip(double[,] win)
    {
        var flipped = new double[win.GetLength(1), win.GetLength(0)];
        for (int i = 0; i < win.GetLength(0); i++)
            for (int j = 0; j < win.GetLength(1); j++) flipped[j, i] = 1 - win[i, j];
        return flipped;
    }

    /// <summary>Fictitious play: both sides keep answering the other's choices so far. Converges to the value of the table.</summary>
    private static Table Solve(Table t)
    {
        int n = t.Win.GetLength(0), m = t.Win.GetLength(1);
        var ourCount = new double[n];
        var theirCount = new double[m];
        var ourPayoff = new double[n];   // against their choices so far
        var theirPayoff = new double[m]; // our win share against it, over our choices so far
        int i = 0, j = 0;
        const int Iterations = 20000;
        for (int k = 0; k < Iterations; k++)
        {
            ourCount[i]++;
            theirCount[j]++;
            for (int x = 0; x < n; x++) ourPayoff[x] += t.Win[x, j];
            for (int y = 0; y < m; y++) theirPayoff[y] += t.Win[i, y];
            i = Array.IndexOf(ourPayoff, ourPayoff.Max());
            j = Array.IndexOf(theirPayoff, theirPayoff.Min());
        }
        t.OurMix = ourCount.Select(c => c / Iterations).ToArray();
        t.TheirMix = theirCount.Select(c => c / Iterations).ToArray();
        // The value lies between what each side can guarantee with its mix.
        t.Value = (theirPayoff.Min() + ourPayoff.Max()) / (2 * Iterations);
        return t;
    }

    private static string Mix(Side side, double[] mix)
        => string.Join(", ", Enumerable.Range(0, mix.Length).Where(i => mix[i] >= 0.05).OrderByDescending(i => mix[i]).Select(i => $"{side.Keys[i]} {100 * mix[i]:0}%"));

    /// <summary>
    /// Our best rotation against their rotation j. Results of single pairs are all-or-nothing and few, so similar
    /// enemy rotations count too (the enemy the AI sees never matches a row exactly), and so does a little of how
    /// the rotation does against everything.
    /// </summary>
    /// <summary>
    /// The answer as the AI reads it. A top-tier building is appended when the same buildings with it did at least
    /// as well against this enemy as without it: it waits for the special resource, so the answer has to stand
    /// without it first.
    /// </summary>
    private static string AnswerText(Table t, int j)
    {
        int plain = BestAnswer(t, j, i => t.Us.Plain[i], out double plainScore);
        var basis = t.Us.Rotations[plain].Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
        int with = BestAnswer(t, j, i => !t.Us.Plain[i] && t.Us.Rotations[i].Where(b => t.Us.PlainBuildings.Contains(b)).Distinct().OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(basis), out double withScore);
        if (with < 0 || withScore < plainScore) return t.Us.Keys[plain];
        return t.Us.Keys[plain] + "+" + string.Join("+", t.Us.Rotations[with].Where(b => !t.Us.PlainBuildings.Contains(b)).Distinct());
    }

    private static int BestAnswer(Table t, int j, Func<int, bool> allowed, out double bestScore)
    {
        int n = t.Win.GetLength(0), m = t.Win.GetLength(1);
        int best = -1;
        bestScore = double.MinValue;
        for (int i = 0; i < n; i++)
        {
            if (!allowed(i)) continue;
            double sum = 0, weight = 0, all = 0;
            for (int y = 0; y < m; y++)
            {
                all += t.Win[i, y];
                int distance = 0;
                for (int k = 0; k < t.Them.Buildings.Length; k++) distance += Math.Abs(t.Them.Shares[j][k] - t.Them.Shares[y][k]);
                double w = y == j ? 2 * ShareUnit : Math.Max(0, ShareUnit - distance);
                sum += w * t.Win[i, y];
                weight += w;
            }
            double score = sum / weight + 0.15 * all / m;
            if (score <= bestScore) continue;
            bestScore = score;
            best = i;
        }
        return best;
    }

    /// <summary>What to build while nothing is known about the enemy: the best answer to their equilibrium mix.</summary>
    private static int BestAgainstMix(Table t)
    {
        int n = t.Win.GetLength(0), m = t.Win.GetLength(1);
        int best = 0;
        double bestScore = double.MinValue;
        for (int i = 0; i < n; i++)
        {
            if (!t.Us.Plain[i]) continue;
            double score = 0;
            for (int y = 0; y < m; y++) score += t.TheirMix[y] * t.Win[i, y];
            if (score <= bestScore) continue;
            bestScore = score;
            best = i;
        }
        return best;
    }

    private static IEnumerable<string[]> Multisets(string[] items, int maxSize)
    {
        var current = new List<string>();
        IEnumerable<string[]> Extend(int from)
        {
            if (current.Count > 0) yield return current.ToArray();
            if (current.Count == maxSize) yield break;
            for (int i = from; i < items.Length; i++)
            {
                current.Add(items[i]);
                foreach (var set in Extend(i)) yield return set;
                current.RemoveAt(current.Count - 1);
            }
        }
        return Extend(0);
    }
}
