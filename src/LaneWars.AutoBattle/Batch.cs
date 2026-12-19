using System.Diagnostics;
using System.Text;
using System.Text.Json;
using LaneWars.Sim;

namespace LaneWars.AutoBattle;

/// <summary>What one side did in one round. "Side" is the spec (A or B), not the player index.</summary>
internal sealed class SideResult
{
    public int Player;
    public string Race = "";
    public bool Won;
    /// <summary>Gold value of the living units at the marks of <see cref="Batch.LeadMarksMinutes"/>.</summary>
    public int[] ArmyValueAt = new int[Batch.LeadMarksMinutes.Length];
    public int GoldEarned;
    public int GoldFromBounties;
    public int GoldSpent;
    public int UnitsSpawned;
    public int UnitsLost;
    public int BuildingsLost;
    public int CastleHpPct;
    public int FinalIncome;
    public int[] Placed = Array.Empty<int>();
    public int[] GoldSpentBy = Array.Empty<int>();
    public int[] Spawned = Array.Empty<int>();
    public int[] Kills = Array.Empty<int>();
    public long[] Damage = Array.Empty<long>();
    public long[] BuildingDamage = Array.Empty<long>();
    public long[] Healing = Array.Empty<long>();
    public int[] Upgrades = Array.Empty<int>();
}

internal sealed class RoundResult
{
    public ulong Seed;
    public bool Swapped;
    /// <summary>0 = side A, 1 = side B, −1 = stopped by --max-minutes.</summary>
    public int WinnerSide = -1;
    public int WinnerPlayer = -1;
    public int Ticks;
    public RoundEndReason Reason;
    public int PeakUnits;
    public SideResult[] Sides = new SideResult[2];
}

/// <summary>Plays many rounds in parallel and prints the balance report.</summary>
internal static class Batch
{
    /// <summary>Round times at which the report asks "who is ahead, and does that side win?".</summary>
    public static readonly int[] LeadMarksMinutes = { 3, 5, 7 };

    private static int ArmyValue(Match match, int player)
    {
        int value = 0;
        foreach (var u in match.Units)
            if (u.Player == player) value += u.Def.SpawnedBy?.GoldCost ?? 0;
        return value;
    }

    public static int Run(GameData data, Options options, string repoRoot)
    {
        var specA = options.P0;
        var specB = options.SideB;
        // Fail early and clearly on a bad spec instead of inside a worker thread.
        specA.Check(data);
        specB.Check(data);
        _ = new Match(data, new MatchConfig { Seed = 0, Player0 = specA.ToConfig(), Player1 = specB.ToConfig(), RoundsToWin = 1 });
        if (options.Swap)
            _ = new Match(data, new MatchConfig { Seed = 0, Player0 = specB.ToConfig(), Player1 = specA.ToConfig(), RoundsToWin = 1 });

        var results = new RoundResult[options.Rounds];
        int maxTicks = options.MaxMinutes * 60 * SimTime.TicksPerSecond;
        var clock = Stopwatch.StartNew();
        long totalTicks = 0;
        Parallel.For(0, options.Rounds, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, i =>
        {
            var r = PlayRound(data, specA, specB, options.Seed + (ulong)i, options.Swap && (i & 1) == 1, maxTicks);
            results[i] = r;
            Interlocked.Add(ref totalTicks, r.Ticks);
        });
        clock.Stop();

        var report = new Report(data, options, results, clock.Elapsed, totalTicks);
        if (options.Quiet) Console.WriteLine(report.SummaryLine());
        else Console.Write(report.Text());

        if (options.Out != null)
        {
            string dir = Path.Combine(repoRoot, "out");
            Directory.CreateDirectory(dir);
            string jsonPath = Path.Combine(dir, options.Out + ".json");
            string csvPath = Path.Combine(dir, options.Out + "_rounds.csv");
            File.WriteAllText(jsonPath, report.Json());
            File.WriteAllText(csvPath, report.Csv());
            if (!options.Quiet)
            {
                Console.WriteLine();
                Console.WriteLine($"Wrote {jsonPath}");
                Console.WriteLine($"Wrote {csvPath}");
            }
        }
        return 0;
    }

    public static RoundResult PlayRound(GameData data, SideSpec specA, SideSpec specB, ulong seed, bool swapped, int maxTicks)
    {
        var config = new MatchConfig
        {
            Seed = seed,
            Player0 = (swapped ? specB : specA).ToConfig(),
            Player1 = (swapped ? specA : specB).ToConfig(),
            RoundsToWin = 1,
        };
        var match = new Match(data, config);
        int peak = 0;
        var armyAt = new int[2, LeadMarksMinutes.Length];
        for (int p = 0; p < 2; p++)
            for (int k = 0; k < LeadMarksMinutes.Length; k++) armyAt[p, k] = -1;
        while (match.Phase == MatchPhase.Playing && match.Tick < maxTicks)
        {
            match.Step();
            if (match.Units.Count > peak) peak = match.Units.Count;
            for (int k = 0; k < LeadMarksMinutes.Length; k++)
            {
                if (match.RoundTick != LeadMarksMinutes[k] * 60 * SimTime.TicksPerSecond || match.Phase != MatchPhase.Playing) continue;
                armyAt[0, k] = ArmyValue(match, 0);
                armyAt[1, k] = ArmyValue(match, 1);
            }
        }

        var result = new RoundResult { Seed = seed, Swapped = swapped, Ticks = match.RoundTick, PeakUnits = peak };
        if (match.Phase == MatchPhase.MatchOver)
        {
            result.WinnerPlayer = match.Winner;
            result.WinnerSide = swapped ? 1 - match.Winner : match.Winner;
            result.Reason = match.LastRoundEndReason;
        }
        for (int side = 0; side < 2; side++)
        {
            int player = swapped ? 1 - side : side;
            var p = match.Players[player];
            var s = p.Stats;
            result.Sides[side] = new SideResult
            {
                Player = player,
                Race = p.Race.Id,
                ArmyValueAt = Enumerable.Range(0, LeadMarksMinutes.Length).Select(k => armyAt[player, k]).ToArray(),
                Won = match.Winner == player,
                GoldEarned = s.GoldEarned,
                GoldFromBounties = s.GoldFromBounties,
                GoldSpent = s.GoldSpent,
                UnitsSpawned = s.UnitsSpawned,
                UnitsLost = s.UnitsLost,
                BuildingsLost = s.BuildingsLost,
                CastleHpPct = p.Castle.MaxHp == 0 ? 0 : (int)((long)p.Castle.Hp * 100 / p.Castle.MaxHp),
                FinalIncome = p.Income,
                Placed = data.Buildings.Select(s.GetPlaced).ToArray(),
                GoldSpentBy = data.Buildings.Select(s.GetGoldSpent).ToArray(),
                Spawned = data.Units.Select(s.GetSpawned).ToArray(),
                Kills = data.Units.Select(s.GetKills).ToArray(),
                Damage = data.Units.Select(s.GetDamage).ToArray(),
                BuildingDamage = data.Units.Select(s.GetBuildingDamage).ToArray(),
                Healing = data.Units.Select(s.GetHealing).ToArray(),
                Upgrades = data.Upgrades.Select(s.GetUpgradesBought).ToArray(),
            };
        }
        return result;
    }
}

/// <summary>Aggregates round results into the text report, the JSON summary and the per-round CSV.</summary>
internal sealed class Report
{
    private readonly GameData _data;
    private readonly Options _options;
    private readonly RoundResult[] _all;
    private readonly List<RoundResult> _finished;
    private readonly TimeSpan _elapsed;
    private readonly long _totalTicks;

    public Report(GameData data, Options options, RoundResult[] results, TimeSpan elapsed, long totalTicks)
    {
        _data = data;
        _options = options;
        _all = results;
        _finished = results.Where(r => r.WinnerSide >= 0).ToList();
        _elapsed = elapsed;
        _totalTicks = totalTicks;
    }

    private static string Clock(double ticks)
    {
        int seconds = (int)Math.Round(ticks / SimTime.TicksPerSecond);
        return $"{seconds / 60}:{seconds % 60:00}";
    }

    private static double Pct(double part, double whole) => whole <= 0 ? 0 : 100.0 * part / whole;

    private int WinsOfSide(int side) => _finished.Count(r => r.WinnerSide == side);

    private IEnumerable<SideResult> Sides(int? side = null)
    {
        foreach (var r in _finished)
            for (int s = 0; s < 2; s++)
                if (side == null || side == s) yield return r.Sides[s];
    }

    public string SummaryLine()
    {
        int n = _finished.Count;
        double avg = n == 0 ? 0 : _finished.Average(r => (double)r.Ticks);
        return $"A={_options.P0} B={_options.SideB} rounds={_all.Length} finished={n} winA={Pct(WinsOfSide(0), n):0.0}% winB={Pct(WinsOfSide(1), n):0.0}% avgLength={Clock(avg)}";
    }

    public string Text()
    {
        var sb = new StringBuilder();
        int n = _finished.Count;
        bool mirror = _options.P0 == _options.SideB;
        sb.AppendLine($"Lane Wars auto-battle: {_all.Length} rounds, seeds {_options.Seed}..{_options.Seed + (ulong)_all.Length - 1}");
        sb.AppendLine($"  A = {_options.P0}    B = {_options.SideB}    {(_options.Swap ? "sides swapped every second round" : "A is always player 0")}");
        sb.AppendLine($"  simulated {_totalTicks / (double)SimTime.TicksPerSecond / 3600:0.0} game hours in {_elapsed.TotalSeconds:0.0} s on {_options.Threads} threads");
        sb.AppendLine();
        if (n == 0)
        {
            sb.AppendLine($"No round finished within {_options.MaxMinutes} game minutes.");
            return sb.ToString();
        }

        int byCastle = _finished.Count(r => r.Reason == RoundEndReason.CastleDestroyed);
        sb.AppendLine($"Finished {n}/{_all.Length}  (castle destroyed {byCastle}, time limit {n - byCastle}, stopped by --max-minutes {_all.Length - n})");

        double winA = Pct(WinsOfSide(0), n);
        double ci = 196.0 * Math.Sqrt(winA / 100 * (1 - winA / 100) / n);
        sb.AppendLine($"Win rate      A {winA:0.0}%   B {100 - winA:0.0}%   (95% interval +/-{ci:0.0} points)");
        double winP0 = Pct(_finished.Count(r => r.WinnerPlayer == 0), n);
        sb.AppendLine($"By position   player 0 {winP0:0.0}%   player 1 {100 - winP0:0.0}%{(mirror || _options.Swap ? "   (side advantage if far from 50)" : "")}");

        var lengths = _finished.Select(r => (double)r.Ticks).OrderBy(t => t).ToArray();
        int inTarget = lengths.Count(t => t >= 8 * 60 * SimTime.TicksPerSecond && t <= 15 * 60 * SimTime.TicksPerSecond);
        sb.AppendLine($"Round length  avg {Clock(lengths.Average())}   median {Clock(lengths[lengths.Length / 2])}   min {Clock(lengths[0])}   max {Clock(lengths[^1])}   within 8-15 min: {Pct(inTarget, n):0}%");
        sb.AppendLine($"Peak units    avg {_finished.Average(r => (double)r.PeakUnits):0}   max {_finished.Max(r => r.PeakUnits)}");
        sb.AppendLine($"A wins by round length   {LengthBucket(0, 10)}   {LengthBucket(10, 13)}   {LengthBucket(13, 16)}   {LengthBucket(16, 999)}");
        sb.Append("Snowball      the side with the more valuable army");
        for (int k = 0; k < Batch.LeadMarksMinutes.Length; k++)
        {
            var (held, counted) = LeadHeld(k);
            sb.Append($"{(k == 0 ? "" : ",")} at {Batch.LeadMarksMinutes[k]}:00 wins {Pct(held, counted):0}%");
        }
        sb.AppendLine("   (50 = a lead means nothing, 100 = it decides the round)");
        sb.AppendLine();

        sb.AppendLine("Economy per side and round    gold earned   from bounties   gold spent   final income   units spawned   castle HP% (winner)");
        for (int side = 0; side < 2; side++)
        {
            var s = Sides(side).ToList();
            var winners = s.Where(x => x.Won).ToList();
            sb.AppendLine($"  {(side == 0 ? "A" : "B")}                           {s.Average(x => (double)x.GoldEarned),9:0}   {Pct(s.Sum(x => (double)x.GoldFromBounties), s.Sum(x => (double)x.GoldEarned)),12:0}%   {s.Average(x => (double)x.GoldSpent),10:0}   {s.Average(x => (double)x.FinalIncome),12:0}   {s.Average(x => (double)x.UnitsSpawned),13:0}   {(winners.Count == 0 ? 0 : winners.Average(x => (double)x.CastleHpPct)),10:0}");
        }
        sb.AppendLine();

        sb.AppendLine("Buildings (a sample is one side of the building's race in one round)");
        sb.AppendLine("  building            picked in   avg count   avg (winners)   avg (losers)   side wins with it / without it   when owning more than the enemy");
        foreach (var b in _data.Buildings)
        {
            if (b.Category == BuildingCategory.Castle) continue;
            var stat = BuildingStat(b);
            if (stat.Samples == 0) continue;
            string with = stat.With == 0 ? "   -" : $"{Pct(stat.WithWins, stat.With),3:0}%";
            string without = stat.Without == 0 ? "   -" : $"{Pct(stat.WithoutWins, stat.Without),3:0}%";
            string ahead = stat.Decided == 0 ? "      -" : $"{Pct(stat.AheadWins, stat.Decided),6:0.0}%  ({stat.Decided} rounds)";
            sb.AppendLine($"  {b.Id,-18} {stat.PickedPct,8:0}%   {stat.Avg,9:0.00}   {stat.AvgWinners,13:0.00}   {stat.AvgLosers,12:0.00}   {with,14} / {without,-13}   {ahead}");
        }
        sb.AppendLine();

        sb.AppendLine("Units (totals over all sides and rounds)");
        sb.AppendLine("  unit            spawned/side    damage/unit   damage per gold spent   of that vs buildings   kills/unit   healing/unit");
        foreach (var u in _data.Units)
        {
            var stat = UnitStat(u);
            if (stat.Spawned == 0) continue;
            sb.AppendLine($"  {u.Id,-14} {stat.Spawned / (double)Math.Max(1, Sides().Count(x => x.Race == u.RaceId)),14:0.0}   {stat.Damage / (double)stat.Spawned,11:0}   {stat.DamagePerGold,21:0.00}   {Pct(stat.BuildingDamage, stat.Damage),19:0}%   {stat.Kills / (double)stat.Spawned,10:0.00}   {stat.Healing / (double)stat.Spawned,12:0}");
        }
        sb.AppendLine();

        if (_data.Upgrades.Count > 0)
        {
            sb.AppendLine("Upgrades");
            sb.AppendLine("  upgrade               bought in   avg count   avg (winners)   avg (losers)");
            foreach (var up in _data.Upgrades)
            {
                var s = Sides().Where(x => x.Race == up.RaceId).ToList();
                if (s.Count == 0 || s.Sum(x => x.Upgrades[up.Index]) == 0) continue;
                var w = s.Where(x => x.Won).ToList();
                var l = s.Where(x => !x.Won).ToList();
                sb.AppendLine($"  {up.Id,-20} {Pct(s.Count(x => x.Upgrades[up.Index] > 0), s.Count),8:0}%   {s.Average(x => (double)x.Upgrades[up.Index]),9:0.00}   {(w.Count == 0 ? 0 : w.Average(x => (double)x.Upgrades[up.Index])),13:0.00}   {(l.Count == 0 ? 0 : l.Average(x => (double)x.Upgrades[up.Index])),12:0.00}");
            }
        }
        return sb.ToString();
    }

    private string LengthBucket(int fromMinutes, int toMinutes)
    {
        var rounds = _finished.Where(r => r.Ticks >= fromMinutes * 60 * SimTime.TicksPerSecond && r.Ticks < toMinutes * 60 * SimTime.TicksPerSecond).ToList();
        string name = toMinutes >= 999 ? $"over {fromMinutes} min" : fromMinutes == 0 ? $"under {toMinutes} min" : $"{fromMinutes}-{toMinutes} min";
        return rounds.Count == 0 ? $"{name}: -" : $"{name}: {Pct(rounds.Count(r => r.WinnerSide == 0), rounds.Count):0}% of {rounds.Count}";
    }

    /// <summary>In how many rounds the side whose army was worth more at the mark went on to win.</summary>
    private (int Held, int Counted) LeadHeld(int mark)
    {
        int held = 0, counted = 0;
        foreach (var r in _finished)
        {
            int a = r.Sides[0].ArmyValueAt[mark], b = r.Sides[1].ArmyValueAt[mark];
            if (a < 0 || b < 0 || a == b) continue;
            counted++;
            if ((a > b) == r.Sides[0].Won) held++;
        }
        return (held, counted);
    }

    private readonly record struct BuildingStats(int Samples, int Total, double PickedPct, double Avg, double AvgWinners, double AvgLosers,
        int With, int WithWins, int Without, int WithoutWins, int AheadWins, int Decided);

    /// <summary>
    /// Pick rate and win contribution of a building, over the sides that could build it (its race).
    /// "Owning more than the enemy" only exists where both sides have the building's race.
    /// </summary>
    private BuildingStats BuildingStat(BuildingDef b)
    {
        var s = Sides().Where(x => x.Race == b.RaceId).ToList();
        if (s.Count == 0) return default;
        var w = s.Where(x => x.Won).ToList();
        var l = s.Where(x => !x.Won).ToList();
        var with = s.Where(x => x.Placed[b.Index] > 0).ToList();
        var without = s.Where(x => x.Placed[b.Index] == 0).ToList();
        int aheadWins = 0, decided = 0;
        foreach (var r in _finished)
        {
            if (r.Sides[0].Race != b.RaceId || r.Sides[1].Race != b.RaceId) continue;
            int a = r.Sides[0].Placed[b.Index], c = r.Sides[1].Placed[b.Index];
            if (a == c) continue;
            decided++;
            if ((a > c) == r.Sides[0].Won) aheadWins++;
        }
        return new BuildingStats(
            s.Count,
            s.Sum(x => x.Placed[b.Index]),
            Pct(with.Count, s.Count),
            s.Average(x => (double)x.Placed[b.Index]),
            w.Count == 0 ? 0 : w.Average(x => (double)x.Placed[b.Index]),
            l.Count == 0 ? 0 : l.Average(x => (double)x.Placed[b.Index]),
            with.Count, with.Count(x => x.Won), without.Count, without.Count(x => x.Won),
            aheadWins, decided);
    }

    private readonly record struct UnitStats(long Spawned, long Damage, long BuildingDamage, long Kills, long Healing, long GoldSpent, double DamagePerGold);

    private UnitStats UnitStat(UnitDef u)
    {
        long spawned = 0, damage = 0, buildingDamage = 0, kills = 0, healing = 0, gold = 0;
        foreach (var s in Sides())
        {
            spawned += s.Spawned[u.Index];
            damage += s.Damage[u.Index];
            buildingDamage += s.BuildingDamage[u.Index];
            kills += s.Kills[u.Index];
            healing += s.Healing[u.Index];
            foreach (var b in _data.Buildings)
                if (ReferenceEquals(b.Spawns, u)) gold += s.GoldSpentBy[b.Index];
        }
        return new UnitStats(spawned, damage, buildingDamage, kills, healing, gold, gold == 0 ? 0 : damage / (double)gold);
    }

    public string Json()
    {
        int n = _finished.Count;
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteString("sideA", _options.P0.ToString());
            w.WriteString("sideB", _options.SideB.ToString());
            w.WriteNumber("rounds", _all.Length);
            w.WriteNumber("firstSeed", _options.Seed);
            w.WriteBoolean("swapSides", _options.Swap);
            w.WriteNumber("finished", n);
            w.WriteNumber("winRateA", Math.Round(Pct(WinsOfSide(0), n), 2));
            w.WriteNumber("winRateB", Math.Round(Pct(WinsOfSide(1), n), 2));
            w.WriteNumber("winRatePlayer0", Math.Round(Pct(_finished.Count(r => r.WinnerPlayer == 0), n), 2));
            w.WriteNumber("avgRoundSeconds", n == 0 ? 0 : Math.Round(_finished.Average(r => (double)r.Ticks) / SimTime.TicksPerSecond, 1));
            w.WriteNumber("endedByTimeLimit", _finished.Count(r => r.Reason == RoundEndReason.TimeLimit));
            w.WriteStartArray("leadHeldPct");
            for (int k = 0; k < Batch.LeadMarksMinutes.Length; k++)
            {
                var (held, counted) = LeadHeld(k);
                w.WriteStartObject();
                w.WriteNumber("minute", Batch.LeadMarksMinutes[k]);
                w.WriteNumber("pct", Math.Round(Pct(held, counted), 1));
                w.WriteEndObject();
            }
            w.WriteEndArray();

            w.WriteStartArray("buildings");
            foreach (var b in _data.Buildings)
            {
                if (b.Category == BuildingCategory.Castle || n == 0) continue;
                var stat = BuildingStat(b);
                if (stat.Samples == 0) continue;
                w.WriteStartObject();
                w.WriteString("id", b.Id);
                w.WriteNumber("pickedPct", Math.Round(stat.PickedPct, 1));
                w.WriteNumber("avgCount", Math.Round(stat.Avg, 3));
                w.WriteNumber("avgCountWinners", Math.Round(stat.AvgWinners, 3));
                w.WriteNumber("avgCountLosers", Math.Round(stat.AvgLosers, 3));
                w.WriteNumber("winRateWith", Math.Round(Pct(stat.WithWins, stat.With), 1));
                w.WriteNumber("winRateWithout", Math.Round(Pct(stat.WithoutWins, stat.Without), 1));
                w.WriteNumber("roundsWithDifferentCounts", stat.Decided);
                w.WriteNumber("winRateWhenOwningMore", Math.Round(Pct(stat.AheadWins, stat.Decided), 1));
                w.WriteEndObject();
            }
            w.WriteEndArray();

            w.WriteStartArray("units");
            foreach (var u in _data.Units)
            {
                if (n == 0) continue;
                var stat = UnitStat(u);
                w.WriteStartObject();
                w.WriteString("id", u.Id);
                w.WriteNumber("spawned", stat.Spawned);
                w.WriteNumber("damage", stat.Damage);
                w.WriteNumber("buildingDamage", stat.BuildingDamage);
                w.WriteNumber("kills", stat.Kills);
                w.WriteNumber("healing", stat.Healing);
                w.WriteNumber("goldSpentOnSpawners", stat.GoldSpent);
                w.WriteNumber("damagePerGold", Math.Round(stat.DamagePerGold, 3));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public string Csv()
    {
        var sb = new StringBuilder();
        sb.Append("seed,swapped,winner_side,winner_player,reason,seconds,peak_units");
        foreach (string side in new[] { "a", "b" })
        {
            sb.Append($",{side}_player,{side}_gold_earned,{side}_gold_bounties,{side}_gold_spent,{side}_income,{side}_units_spawned,{side}_units_lost,{side}_buildings_lost,{side}_castle_hp_pct");
            foreach (var b in _data.Buildings)
                if (b.Category != BuildingCategory.Castle) sb.Append($",{side}_{b.Id}");
            foreach (var u in _data.Units) sb.Append($",{side}_{u.Id}_damage");
        }
        sb.AppendLine();
        foreach (var r in _all)
        {
            string winner = r.WinnerSide < 0 ? "" : r.WinnerSide == 0 ? "A" : "B";
            string reason = r.WinnerSide < 0 ? "unfinished" : r.Reason.ToString();
            sb.Append($"{r.Seed},{(r.Swapped ? 1 : 0)},{winner},{r.WinnerPlayer},{reason},{r.Ticks / SimTime.TicksPerSecond},{r.PeakUnits}");
            foreach (var s in r.Sides)
            {
                sb.Append($",{s.Player},{s.GoldEarned},{s.GoldFromBounties},{s.GoldSpent},{s.FinalIncome},{s.UnitsSpawned},{s.UnitsLost},{s.BuildingsLost},{s.CastleHpPct}");
                foreach (var b in _data.Buildings)
                    if (b.Category != BuildingCategory.Castle) sb.Append($",{s.Placed[b.Index]}");
                foreach (var u in _data.Units) sb.Append($",{s.Damage[u.Index]}");
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
