using System.Text.Json.Nodes;
using LaneWars.Sim;

namespace LaneWars.Sim.Tests;

/// <summary>
/// Loads the real data from game/data and lets a test change it before loading. Tests of fixed design rules
/// assert the numbers from GAME_DESIGN.md; tests of tunable (TBD) values read them from the data instead.
/// </summary>
internal static class TestData
{
    private static readonly Lazy<string> DataDirectory = new(FindDataDirectory);
    private static readonly Lazy<GameData> Shared = new(() => GameData.LoadFromDirectory(DataDirectory.Value));

    /// <summary>The unmodified game data. Shared between tests; it is immutable.</summary>
    public static GameData Real => Shared.Value;

    public static string Directory => DataDirectory.Value;

    private static string FindDataDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "game", "data");
            if (File.Exists(Path.Combine(candidate, "units.json"))) return candidate;
        }
        throw new InvalidOperationException("game/data not found above " + AppContext.BaseDirectory);
    }

    public static Dictionary<string, string> Files() => GameData.ReadDirectory(DataDirectory.Value);

    /// <summary>Loads the data after applying changes. The callback gets the parsed root object of each file by name.</summary>
    public static GameData Patched(Action<Dictionary<string, JsonObject>> change)
        => GameData.Load(PatchedFiles(change));

    public static Dictionary<string, string> PatchedFiles(Action<Dictionary<string, JsonObject>> change)
    {
        var roots = new Dictionary<string, JsonObject>();
        foreach (var (name, text) in Files()) roots[name] = JsonNode.Parse(text)!.AsObject();
        change(roots);
        return roots.ToDictionary(kv => kv.Key, kv => kv.Value.ToJsonString());
    }

    /// <summary>The object with the given id inside units.json, buildings.json or upgrades.json.</summary>
    public static JsonObject ById(this Dictionary<string, JsonObject> roots, string file, string id)
    {
        string list = Path.GetFileNameWithoutExtension(file);
        foreach (var item in roots[file][list]!.AsArray())
            if ((string?)item!["id"] == id) return item.AsObject();
        throw new ArgumentException($"No '{id}' in {file}.");
    }

    public static JsonObject Unit(this Dictionary<string, JsonObject> roots, string id) => roots.ById("units.json", id);
    public static JsonObject Building(this Dictionary<string, JsonObject> roots, string id) => roots.ById("buildings.json", id);

    /// <summary>
    /// Data in which castles do not shoot and units deal no meaningful damage to buildings unless a test wants it.
    /// Keeps tests about one rule free of side effects from another.
    /// </summary>
    public static GameData WithoutCastleAttack() => PeacefulCastles.Value;

    private static readonly Lazy<GameData> PeacefulCastles = new(() => Patched(r =>
    {
        r.Building("highmark_castle").Remove("attack");
        AddDummies(r);
    }));

    /// <summary>
    /// Adds one target unit per armor type (<c>dummy_light</c>, <c>dummy_medium</c>, …): tough, without an attack
    /// and as good as standing still, so a test measures one attacker and nothing else.
    /// </summary>
    public static void AddDummies(Dictionary<string, JsonObject> r)
    {
        foreach (var armor in r["combat.json"]["armorTypes"]!.AsArray())
        {
            r["units.json"]["units"]!.AsArray().Add(new JsonObject
            {
                ["id"] = "dummy_" + (string)armor!,
                ["name"] = "Dummy",
                ["race"] = "highmark",
                ["tier"] = 1,
                ["hp"] = 3000,
                ["armor"] = (string)armor!,
                ["moveSpeedMmPerSec"] = 0,
                ["radiusMm"] = 500,
                ["acquisitionRangeMm"] = 0,
                ["bounty"] = 0,
            });
        }
    }

    /// <summary>A deep copy of a JSON object with some fields replaced.</summary>
    public static JsonObject Clone(this JsonObject source, params (string Key, JsonNode? Value)[] changes)
    {
        var copy = JsonNode.Parse(source.ToJsonString())!.AsObject();
        foreach (var (key, value) in changes) copy[key] = value;
        return copy;
    }

    public static JsonArray Abilities(params JsonObject[] abilities)
    {
        var array = new JsonArray();
        foreach (var a in abilities) array.Add(a);
        return array;
    }

    /// <summary>
    /// The real data plus a second race made only of data, using the generic mechanics the next race needs:
    /// growth (young and mature buildings), reflection, regeneration, a small splash, and a special resource
    /// that only mature buildings produce. Proves that a race drops in without code changes.
    /// The numbers follow GAME_DESIGN.md section 5 where it gives any.
    /// </summary>
    public static GameData TwoRaces() => SecondRace.Value;

    private static readonly Lazy<GameData> SecondRace = new(() => Patched(r =>
    {
        AddDummies(r);
        r["races.json"]["races"]!.AsArray().Add(new JsonObject
        {
            ["id"] = "verdant",
            ["name"] = "Verdant Choir",
            ["castle"] = "verdant_castle",
            ["specialResource"] = new JsonObject { ["id"] = "sap", ["name"] = "Sap" },
            ["growth"] = new JsonObject { ["matureAfterMs"] = 180000, ["youngIntervalPct"] = 140, ["matureSpeedPct"] = 115 },
        });

        var units = r["units.json"]["units"]!.AsArray();
        units.Add(r.Unit("militia").Clone(("id", "thornling"), ("name", "Thornling"), ("race", "verdant"),
            ("abilities", Abilities(new JsonObject { ["type"] = "reflect", ["pct"] = 10, ["meleeOnly"] = true }))));
        var seedcaster = r.Unit("longbowman").Clone(("id", "seedcaster"), ("name", "Seedcaster"), ("race", "verdant"));
        seedcaster["attack"]!["splashRadiusMm"] = 1500;
        seedcaster["attack"]!["splashPct"] = 50;
        units.Add(seedcaster);
        units.Add(r.Unit("knight").Clone(("id", "mossback_treant"), ("name", "Mossback Treant"), ("race", "verdant"),
            ("abilities", Abilities(new JsonObject { ["type"] = "regeneration", ["amount"] = 10, ["intervalMs"] = 1000, ["outOfCombatMs"] = 4000 }))));

        var buildings = r["buildings.json"]["buildings"]!.AsArray();
        buildings.Add(r.Building("highmark_castle").Clone(("id", "verdant_castle"), ("name", "Verdant Castle"), ("race", "verdant")));
        var nest = r.Building("barracks").Clone(("id", "bramble_nest"), ("name", "Bramble Nest"), ("race", "verdant"));
        nest["spawns"]!["unit"] = "thornling";
        nest["produces"] = new JsonObject { ["amount"] = 1, ["intervalMs"] = 60000, ["storageCap"] = 3, ["requiresMature"] = true };
        buildings.Add(nest);
        var spire = r.Building("archery_range").Clone(("id", "pollen_spire"), ("name", "Pollen Spire"), ("race", "verdant"));
        spire["spawns"]!["unit"] = "seedcaster";
        buildings.Add(spire);
        var hollow = r.Building("stable").Clone(("id", "root_hollow"), ("name", "Root Hollow"), ("race", "verdant"));
        hollow["spawns"]!["unit"] = "mossback_treant";
        buildings.Add(hollow);
        buildings.Add(r.Building("market").Clone(("id", "sap_well"), ("name", "Sap Well"), ("race", "verdant")));
    }));
}

/// <summary>Short-hands for driving a match in tests.</summary>
internal static class MatchExtensions
{
    public const int Tps = SimTime.TicksPerSecond;

    public static Match NewMatch(GameData? data = null, ulong seed = 1, string? ai0 = null, string? ai1 = null, int? roundsToWin = null,
        string? race0 = null, string? race1 = null)
    {
        data ??= TestData.Real;
        string race = data.Races[0].Id;
        return new Match(data, new MatchConfig
        {
            Seed = seed,
            Player0 = new PlayerConfig(race0 ?? race, ai0),
            Player1 = new PlayerConfig(race1 ?? race, ai1),
            RoundsToWin = roundsToWin,
        });
    }

    /// <summary>A free cell block for a 2x2 building, counted along the back rows away from the castle. Index 0, 1, 2, …</summary>
    public static (int X, int Y) Slot(int index) => (4 + 2 * (index % 5), index / 5 * 2);

    public static bool Any<T>(this EventList<T> list, Func<T, bool> predicate) where T : struct
    {
        foreach (var e in list) if (predicate(e)) return true;
        return false;
    }

    public static void Run(this Match match, int ticks)
    {
        for (int i = 0; i < ticks; i++) match.Step();
    }

    public static void RunSeconds(this Match match, int seconds) => match.Run(seconds * Tps);

    /// <summary>Steps until the condition holds; fails the test if it does not within the limit.</summary>
    public static int RunUntil(this Match match, Func<bool> condition, int maxTicks, string because = "")
    {
        for (int i = 0; i < maxTicks; i++)
        {
            if (condition()) return i;
            match.Step();
        }
        Assert.True(condition(), $"Condition not reached within {maxTicks} ticks. {because}");
        return maxTicks;
    }

    /// <summary>Places a building through the normal command path, with enough gold and stone, and returns it.</summary>
    public static Building Place(this Match match, int player, string buildingId, int cx, int cy, bool finish = true)
    {
        var def = match.Data.GetBuilding(buildingId);
        var state = match.Players[player];
        int missingGold = state.GetGoldCost(def) - state.Gold;
        if (missingGold > 0) match.Debug.AddGold(player, missingGold);
        if (def.SpecialCost > state.Special) match.Debug.AddSpecial(player, def.SpecialCost - state.Special);
        var result = match.Enqueue(new PlaceBuildingCommand(player, buildingId, new Cell(cx, cy)));
        Assert.Equal(CommandResult.Ok, result);
        match.Step();
        Building? placed = null;
        foreach (var e in match.Events.BuildingPlaced)
            if (e.Player == player && e.Type.Id == buildingId) placed = match.Buildings.Find(e.BuildingId);
        Assert.NotNull(placed);
        if (finish)
        {
            match.Debug.FinishConstruction();
            match.Step();
            Assert.True(placed!.IsComplete);
        }
        return placed!;
    }

    public static Unit Spawn(this Match match, int player, string unitId, int xMm, int yMm)
        => match.Debug.SpawnUnit(player, unitId, xMm, yMm);

    /// <summary>A spot in the middle of the open lane, far from both castles.</summary>
    public static (int X, int Y) LaneCentre(this Match match) => (match.Data.Map.LengthMm / 2, match.Data.Map.WidthMm / 2);

    public static int Count(this EntityList<Unit> units, int player, string? unitId = null)
    {
        int n = 0;
        foreach (var u in units)
            if (u.Player == player && (unitId == null || u.Def.Id == unitId)) n++;
        return n;
    }
}
