namespace LaneWars.Sim;

/// <summary>
/// All game data, loaded and validated from the JSON files in <c>game/data</c>. Immutable after loading and
/// safe to share between matches and threads.
/// </summary>
public sealed class GameData
{
    /// <summary>The files <see cref="Load"/> expects, by name.</summary>
    public static IReadOnlyList<string> FileNames { get; } = new[]
    {
        "combat.json", "economy.json", "map.json", "races.json", "units.json", "buildings.json", "upgrades.json", "ai.json",
    };

    public CombatDef Combat { get; internal init; } = null!;
    public EconomyDef Economy { get; internal init; } = null!;
    public MapDef Map { get; internal init; } = null!;
    public AiDef Ai { get; internal init; } = null!;
    public IReadOnlyList<RaceDef> Races { get; internal init; } = Array.Empty<RaceDef>();
    public IReadOnlyList<UnitDef> Units { get; internal init; } = Array.Empty<UnitDef>();
    public IReadOnlyList<BuildingDef> Buildings { get; internal init; } = Array.Empty<BuildingDef>();
    public IReadOnlyList<UpgradeDef> Upgrades { get; internal init; } = Array.Empty<UpgradeDef>();

    private readonly Dictionary<string, RaceDef> _races = new(StringComparer.Ordinal);
    private readonly Dictionary<string, UnitDef> _units = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BuildingDef> _buildings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, UpgradeDef> _upgrades = new(StringComparer.Ordinal);

    internal GameData() { }

    internal void BuildIndex()
    {
        foreach (var r in Races) _races[r.Id] = r;
        foreach (var u in Units) _units[u.Id] = u;
        foreach (var b in Buildings) _buildings[b.Id] = b;
        foreach (var u in Upgrades) _upgrades[u.Id] = u;
    }

    public RaceDef? FindRace(string id) => _races.GetValueOrDefault(id);
    public UnitDef? FindUnit(string id) => _units.GetValueOrDefault(id);
    public BuildingDef? FindBuilding(string id) => _buildings.GetValueOrDefault(id);
    public UpgradeDef? FindUpgrade(string id) => _upgrades.GetValueOrDefault(id);

    public RaceDef GetRace(string id) => FindRace(id) ?? throw new ArgumentException($"Unknown race '{id}'.");
    public UnitDef GetUnit(string id) => FindUnit(id) ?? throw new ArgumentException($"Unknown unit '{id}'.");
    public BuildingDef GetBuilding(string id) => FindBuilding(id) ?? throw new ArgumentException($"Unknown building '{id}'.");
    public UpgradeDef GetUpgrade(string id) => FindUpgrade(id) ?? throw new ArgumentException($"Unknown upgrade '{id}'.");

    /// <summary>
    /// Loads and validates the data. The caller reads the files and passes their text by file name
    /// (see <see cref="FileNames"/>), so this works with Godot's res:// as well as with plain disk access.
    /// </summary>
    /// <exception cref="GameDataException">The data is invalid. The exception lists every problem with file and field.</exception>
    public static GameData Load(IReadOnlyDictionary<string, string> jsonByFileName)
    {
        if (!TryLoad(jsonByFileName, out var data, out var problems)) throw new GameDataException(problems);
        return data!;
    }

    /// <summary>Like <see cref="Load"/>, but returns the problems instead of throwing.</summary>
    public static bool TryLoad(IReadOnlyDictionary<string, string> jsonByFileName, out GameData? data, out IReadOnlyList<DataProblem> problems)
    {
        var ctx = new DataLoadContext();
        data = GameDataLoader.Load(ctx, jsonByFileName);
        problems = ctx.Problems;
        if (ctx.Problems.Count > 0) data = null;
        return data != null;
    }

    /// <summary>Convenience for tools and tests: reads the files from a directory on disk and loads them.</summary>
    public static GameData LoadFromDirectory(string directory) => Load(ReadDirectory(directory));

    /// <summary>Reads the data files of a directory into the dictionary <see cref="Load"/> takes. Missing files are left out.</summary>
    public static Dictionary<string, string> ReadDirectory(string directory)
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string name in FileNames)
        {
            string path = Path.Combine(directory, name);
            if (File.Exists(path)) files[name] = File.ReadAllText(path);
        }
        return files;
    }
}
