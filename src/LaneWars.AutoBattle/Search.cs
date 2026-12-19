using System.Text;
using LaneWars.Sim;

namespace LaneWars.AutoBattle;

/// <summary>
/// Looks for the fixed build order that does best against an AI: first every short order, then two rounds of
/// small changes to the best ones, then a replay of the finalists on fresh seeds (the screening numbers of the
/// best of many candidates are flattered by luck; the replay is not).
/// An AI that a person cannot beat by repeating one build order must hold about 50% here.
/// </summary>
internal static class Search
{
    private sealed class Candidate
    {
        public string[] Once = Array.Empty<string>();
        public string[] Repeat = Array.Empty<string>();
        public int Wins, Played;
        public int FinalWins, FinalPlayed;
        public long FinalTicks;
        public string Key => (Once.Length > 0 ? string.Join("+", Once) + ">" : "") + string.Join("+", Repeat);
        public double Rate => Played == 0 ? 0 : 100.0 * Wins / Played;
        public double FinalRate => FinalPlayed == 0 ? 0 : 100.0 * FinalWins / FinalPlayed;
    }

    private const int MaxRepeat = 5;
    private const int MaxOnce = 3;
    private const int Survivors = 6;
    private const int Generations = 2;
    private const int Finalists = 5;
    private const int FinalFactor = 10;

    public static int Run(GameData data, Options options)
    {
        var race = data.GetRace(options.P0.Race);
        var opponent = options.P1 ?? new SideSpec(race.Id, "hard", null);
        opponent.Check(data);
        int rounds = options.Rounds;
        int maxTicks = options.MaxMinutes * 60 * SimTime.TicksPerSecond;

        string[] military = race.BuildMenu.Where(b => b.Spawns != null && b.SpecialCost == 0).Select(b => b.Id).ToArray();
        string[] topTier = race.BuildMenu.Where(b => b.Spawns != null && b.SpecialCost > 0).Select(b => b.Id).ToArray();
        string[] producers = race.BuildMenu.Where(b => b.Spawns == null && b.Produces is { RequiresMature: false }).Select(b => b.Id).ToArray();
        string[] income = race.BuildMenu
            .Where(b => b.Spawns == null && b.Category == BuildingCategory.Economy && b.Link == null && b.Aura == null && !producers.Contains(b.Id))
            .OrderByDescending(b => b.Income).Take(1).Select(b => b.Id).ToArray();

        var all = new Dictionary<string, Candidate>(StringComparer.Ordinal);
        Candidate? Add(IEnumerable<string> once, IEnumerable<string> repeat)
        {
            var c = new Candidate { Once = once.ToArray(), Repeat = repeat.ToArray() };
            if (c.Repeat.Length == 0 || c.Repeat.Length > MaxRepeat || c.Once.Length > MaxOnce) return null;
            // Top-tier buildings need the special resource: a race with a producer building has to build it first.
            if (producers.Length > 0 && c.Repeat.Any(topTier.Contains) && !c.Once.Any(producers.Contains))
            {
                if (c.Once.Length >= MaxOnce) return null;
                c.Once = c.Once.Append(producers[0]).ToArray();
            }
            return all.TryAdd(c.Key, c) ? c : null;
        }

        // Stage 1: every rotation of one to three buildings, with and without an income building at the start.
        var fresh = new List<Candidate>();
        void Keep(Candidate? c)
        {
            if (c != null) fresh.Add(c);
        }
        foreach (var rotation in Multisets(military, 3))
        {
            Keep(Add(Array.Empty<string>(), rotation));
            foreach (string eco in income)
            {
                Keep(Add(new[] { eco }, rotation));
                Keep(Add(new[] { rotation[0], eco }, rotation));
            }
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        int evaluated = 0;
        void Evaluate(List<Candidate> list, int count, ulong firstSeed, bool final)
        {
            var jobs = new List<(Candidate C, int Round)>();
            foreach (var c in list)
                for (int r = 0; r < count; r++) jobs.Add((c, r));
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, job =>
            {
                var spec = new SideSpec(race.Id, SideSpec.BuildOrder, job.C.Key);
                var result = Batch.PlayRound(data, spec, opponent, firstSeed + (ulong)job.Round, (job.Round & 1) == 1, maxTicks);
                lock (job.C)
                {
                    if (final)
                    {
                        job.C.FinalPlayed++;
                        job.C.FinalTicks += result.Ticks;
                        if (result.WinnerSide == 0) job.C.FinalWins++;
                    }
                    else
                    {
                        job.C.Played++;
                        if (result.WinnerSide == 0) job.C.Wins++;
                    }
                }
            });
            evaluated += list.Count;
        }

        Console.WriteLine($"Build-order search: {race.Id} build orders against {opponent}, {rounds} rounds per candidate, sides swapped every second round.");
        Evaluate(fresh, rounds, options.Seed, final: false);
        Console.WriteLine($"  stage 1: {fresh.Count} short orders, best {Best(all.Values, 1)[0].Key} at {Best(all.Values, 1)[0].Rate:0}%");

        // Stage 2: small changes to the best ones.
        for (int g = 0; g < Generations; g++)
        {
            fresh = new List<Candidate>();
            foreach (var parent in Best(all.Values, Survivors))
            {
                foreach (string b in military.Concat(topTier))
                {
                    Keep(Add(parent.Once, parent.Repeat.Append(b)));
                    for (int i = 0; i < parent.Repeat.Length; i++)
                    {
                        if (parent.Repeat[i] == b) continue;
                        var changed = (string[])parent.Repeat.Clone();
                        changed[i] = b;
                        Keep(Add(parent.Once, changed));
                    }
                    Keep(Add(parent.Once.Append(b), parent.Repeat));
                }
                for (int i = 0; i < parent.Repeat.Length; i++)
                    Keep(Add(parent.Once, parent.Repeat.Where((_, k) => k != i)));
                for (int i = 0; i < parent.Once.Length; i++)
                    Keep(Add(parent.Once.Where((_, k) => k != i), parent.Repeat));
                foreach (string eco in income)
                {
                    Keep(Add(parent.Once.Append(eco), parent.Repeat));
                    Keep(Add(parent.Once.Prepend(eco), parent.Repeat));
                }
            }
            if (fresh.Count == 0) break;
            Evaluate(fresh, rounds, options.Seed, final: false);
            Console.WriteLine($"  stage 2.{g + 1}: {fresh.Count} variations, best so far {Best(all.Values, 1)[0].Key} at {Best(all.Values, 1)[0].Rate:0}%");
        }

        // Stage 3: the finalists again, on seeds none of them has seen.
        var finalists = Best(all.Values, Finalists);
        int finalRounds = rounds * FinalFactor;
        Evaluate(finalists, finalRounds, options.Seed + 1_000_000, final: true);
        clock.Stop();

        var sb = new StringBuilder();
        sb.AppendLine();
        sb.AppendLine($"Finalists, replayed over {finalRounds} rounds on fresh seeds ({all.Count} orders tried in {clock.Elapsed.TotalSeconds:0} s):");
        sb.AppendLine("  win rate   +/-    screening   avg length   build order (start > repeated)");
        foreach (var c in finalists.OrderByDescending(c => c.FinalRate))
        {
            double p = c.FinalRate / 100;
            double ci = 196.0 * Math.Sqrt(p * (1 - p) / Math.Max(1, c.FinalPlayed));
            double minutes = c.FinalPlayed == 0 ? 0 : c.FinalTicks / (double)c.FinalPlayed / SimTime.TicksPerSecond / 60;
            sb.AppendLine($"  {c.FinalRate,7:0.0}%   {ci,3:0.0}   {c.Rate,8:0}%   {minutes,7:0.0} min   {c.Key}");
        }
        var top = finalists.OrderByDescending(c => c.FinalRate).First();
        sb.AppendLine();
        sb.AppendLine($"Best fixed build order: {top.Key} wins {top.FinalRate:0.0}% against {opponent}.");
        Console.Write(sb.ToString());
        return 0;
    }

    private static List<Candidate> Best(IEnumerable<Candidate> candidates, int count)
        => candidates.Where(c => c.Played > 0).OrderByDescending(c => c.Rate).ThenBy(c => c.Key, StringComparer.Ordinal).Take(count).ToList();

    /// <summary>Every multiset of one to <paramref name="maxSize"/> of the items, each as a list in item order.</summary>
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
