using System.Globalization;
using LaneWars.Sim;

namespace LaneWars.AutoBattle;

/// <summary>Command line of the auto-battle tool.</summary>
internal static class Cli
{
    private const string Usage = """
        LaneWars.AutoBattle - plays AI-vs-AI rounds without rendering and reports balance figures.

        Usage:
          dotnet run --project src/LaneWars.AutoBattle -c Release -- [options]

        Options:
          --rounds N           Rounds to play (default 200). Round i uses seed (--seed + i).
          --seed S             First seed (default 1).
          --p0 SPEC            Player 0 as race[:difficulty[:opening]] (default highmark:hard).
          --p1 SPEC            Player 1, same format (default: same as --p0).
                               A side can also be a fixed build order instead of an AI: race:build:ORDER, where
                               ORDER is building ids joined by '+', repeated for the whole round, optionally after
                               a start that is built once: "highmark:build:market>barracks+archery_range".
          --swap               Swap the two specs on every second round, to cancel any side advantage.
                               Results are then reported per spec ("A" = --p0 spec, "B" = --p1 spec).
          --threads T          Worker threads (default: all cores).
          --max-minutes M      Stop a round after M game minutes and count it as unfinished (default 40).
          --out NAME           Also write out/NAME.json and out/NAME_rounds.csv under the repo root.
          --data DIR           Data directory (default: game/data found by walking up from the current directory).
          --quiet              Print only the summary line.

        Other modes:
          --bench [UNITS]      Measure milliseconds per tick with at least UNITS units fighting (default 600).
          --matrix             Every military building against every other, each side building only that one
                               (--rounds per pair, default 200; race taken from --p0). Shows unit balance at equal gold.
          --sets "a;b;a+b"     With --matrix: the compositions to compare. Each entry is a rotation of building ids
                               joined by '+', e.g. "barracks;barracks+archery_range".
          --search             Look for the fixed build order that does best against an AI. --p0 names the race
                               of the build orders, --p1 the opponent (default: the hard AI of the same race),
                               --rounds the rounds per candidate (default here 24; finalists get ten times as many).
          --counters           Every short rotation of military buildings against every other, for all races. Prints
                               the balance between the races when both choose well, and the answer table of the AI.
                               --rounds per pair (default here 4), --max-rotation N buildings per rotation (1-3,
                               default 3). With --write it replaces "counters" in ai.json.
          --trace SEED         Play one round and print a timeline (one line per 30 game seconds).
          --validate           Load the data, print problems, exit with 1 if there are any.
          --list               List races, difficulties and openings.
        """;

    public static int Run(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        var options = new Options();
        try
        {
            options.Parse(args);
        }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine(e.Message);
            Console.Error.WriteLine();
            Console.Error.WriteLine(Usage);
            return 2;
        }
        if (options.Help)
        {
            Console.WriteLine(Usage);
            return 0;
        }

        string? dataDir = options.DataDir ?? Paths.FindDataDirectory();
        if (dataDir == null)
        {
            Console.Error.WriteLine("Cannot find game/data. Run from inside the repository or pass --data DIR.");
            return 2;
        }

        if (!GameData.TryLoad(GameData.ReadDirectory(dataDir), out var data, out var problems))
        {
            Console.Error.WriteLine($"Data in {dataDir} is invalid:");
            foreach (var p in problems) Console.Error.WriteLine("  " + p);
            return 1;
        }
        if (options.Validate)
        {
            Console.WriteLine($"Data in {dataDir} is valid: {data!.Races.Count} race(s), {data.Units.Count} units, {data.Buildings.Count} buildings, {data.Upgrades.Count} upgrades.");
            return 0;
        }

        try
        {
            if (options.List) return Listing.Run(data!);
            if (options.BenchUnits > 0) return Bench.Run(data!, options.BenchUnits);
            if (options.TraceSeed.HasValue) return Trace.Run(data!, options);
            if (options.Search)
            {
                if (!options.RoundsGiven) options.Rounds = 24;
                return Search.Run(data!, options);
            }
            if (options.Counters) return Counters.Run(data!, options, dataDir);
            if (options.Matrix) return Matrix.Run(data!, options);
            return Batch.Run(data!, options, Paths.FindRepoRoot(dataDir));
        }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine(e.Message);
            return 2;
        }
    }
}

/// <summary>
/// One side of an auto-battle: race, difficulty and an optional forced opening. With the difficulty "build" the
/// third part is a fixed build order played by <see cref="FixedBuildAi"/> instead of an AI.
/// </summary>
internal sealed record SideSpec(string Race, string Difficulty, string? Opening)
{
    public static SideSpec Parse(string text)
    {
        var parts = text.Split(':');
        if (parts.Length is < 1 or > 3 || parts[0].Length == 0)
            throw new ArgumentException($"'{text}' is not a player spec. Use race[:difficulty[:opening]], e.g. highmark:hard:highmark_army_first.");
        return new SideSpec(parts[0], parts.Length > 1 && parts[1].Length > 0 ? parts[1] : "hard", parts.Length > 2 && parts[2].Length > 0 ? parts[2] : null);
    }

    public const string BuildOrder = "build";

    public PlayerConfig ToConfig()
    {
        if (Difficulty != BuildOrder) return new() { RaceId = Race, AiDifficultyId = Difficulty, AiOpeningId = Opening };
        if (Opening == null) throw new ArgumentException($"'{this}' needs a build order, e.g. {Race}:{BuildOrder}:market>barracks+archery_range.");
        string[] parts = Opening.Split('>');
        if (parts.Length > 2) throw new ArgumentException($"'{Opening}' has more than one '>'.");
        string[] once = parts.Length == 2 ? Ids(parts[0]) : Array.Empty<string>();
        return new() { RaceId = Race, Controller = new FixedBuildAi(once, Ids(parts[^1])) };
    }

    /// <summary>Throws with a clear message if a build order names something the race cannot place.</summary>
    public void Check(GameData data)
    {
        if (Difficulty != BuildOrder || Opening == null) return;
        foreach (string id in Opening.Split('>', '+'))
            if (data.FindBuilding(id.Trim()) is not { Placeable: true } b || b.RaceId != Race)
                throw new ArgumentException($"'{id}' in '{this}' is not a placeable building of race '{Race}'.");
    }

    private static string[] Ids(string list) => list.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public override string ToString() => Opening == null ? $"{Race}:{Difficulty}" : $"{Race}:{Difficulty}:{Opening}";
}

internal sealed class Options
{
    public int Rounds = 200;
    public ulong Seed = 1;
    public SideSpec P0 = new("highmark", "hard", null);
    public SideSpec? P1;
    public bool Swap;
    public int Threads = Environment.ProcessorCount;
    public int MaxMinutes = 40;
    public string? Out;
    public string? DataDir;
    public bool Quiet;
    public int BenchUnits;
    public ulong? TraceSeed;
    public bool Matrix;
    public bool Search;
    public bool Counters;
    public bool Write;
    public int MaxRotation = 3;
    public bool RoundsGiven;
    public string? MatrixSets;
    public bool Validate;
    public bool List;
    public bool Help;

    public SideSpec SideB => P1 ?? P0;

    public void Parse(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            switch (a)
            {
                case "--rounds": Rounds = Int(args, ref i, 1); RoundsGiven = true; break;
                case "--seed": Seed = ULong(args, ref i); break;
                case "--p0": P0 = SideSpec.Parse(Value(args, ref i)); break;
                case "--p1": P1 = SideSpec.Parse(Value(args, ref i)); break;
                case "--swap": Swap = true; break;
                case "--threads": Threads = Int(args, ref i, 1); break;
                case "--max-minutes": MaxMinutes = Int(args, ref i, 1); break;
                case "--out": Out = Value(args, ref i); break;
                case "--data": DataDir = Value(args, ref i); break;
                case "--quiet": Quiet = true; break;
                case "--bench":
                    BenchUnits = 600;
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out int n))
                    {
                        BenchUnits = Math.Max(1, n);
                        i++;
                    }
                    break;
                case "--trace": TraceSeed = ULong(args, ref i); break;
                case "--matrix": Matrix = true; break;
                case "--search": Search = true; break;
                case "--counters": Counters = true; break;
                case "--write": Write = true; break;
                case "--max-rotation": MaxRotation = Math.Min(3, Int(args, ref i, 1)); break;
                case "--sets": MatrixSets = Value(args, ref i); Matrix = true; break;
                case "--validate": Validate = true; break;
                case "--list": List = true; break;
                case "--help" or "-h" or "/?": Help = true; break;
                default: throw new ArgumentException($"Unknown option '{a}'.");
            }
        }
    }

    private static string Value(string[] args, ref int i)
    {
        if (i + 1 >= args.Length) throw new ArgumentException($"Option '{args[i]}' needs a value.");
        return args[++i];
    }

    private static int Int(string[] args, ref int i, int min)
    {
        string name = args[i];
        string v = Value(args, ref i);
        if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) || n < min)
            throw new ArgumentException($"Option '{name}' needs a whole number of at least {min}, got '{v}'.");
        return n;
    }

    private static ulong ULong(string[] args, ref int i)
    {
        string name = args[i];
        string v = Value(args, ref i);
        if (!ulong.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong n))
            throw new ArgumentException($"Option '{name}' needs a non-negative whole number, got '{v}'.");
        return n;
    }
}

internal static class Paths
{
    /// <summary>Walks up from the current directory and from the executable until a game/data folder shows up.</summary>
    public static string? FindDataDirectory()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "game", "data");
                if (File.Exists(Path.Combine(candidate, "units.json"))) return candidate;
            }
        }
        return null;
    }

    /// <summary>The repository root for a data directory of the form root/game/data; otherwise the current directory.</summary>
    public static string FindRepoRoot(string dataDir)
    {
        var dir = new DirectoryInfo(Path.GetFullPath(dataDir));
        if (dir.Name == "data" && dir.Parent?.Name == "game" && dir.Parent.Parent != null) return dir.Parent.Parent.FullName;
        return Directory.GetCurrentDirectory();
    }
}

internal static class Listing
{
    public static int Run(GameData data)
    {
        Console.WriteLine("Races:");
        foreach (var r in data.Races) Console.WriteLine($"  {r.Id,-12} {r.Name}");
        Console.WriteLine("Difficulties:");
        foreach (var d in data.Ai.Difficulties) Console.WriteLine($"  {d.Id,-12} {d.Name}");
        Console.WriteLine("Openings:");
        foreach (var o in data.Ai.Openings) Console.WriteLine($"  {o.Id,-26} {o.RaceId,-10} {string.Join(", ", o.Build.Select(b => b.Id))}");
        return 0;
    }
}
