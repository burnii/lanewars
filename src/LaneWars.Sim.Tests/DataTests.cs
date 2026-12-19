using System.Text.Json.Nodes;
using LaneWars.Sim;

namespace LaneWars.Sim.Tests;

public class DataTests
{
    [Fact]
    public void Real_data_loads_without_problems()
    {
        bool ok = GameData.TryLoad(TestData.Files(), out var data, out var problems);
        Assert.True(ok, string.Join("\n", problems));
        Assert.NotNull(data);
    }

    [Fact]
    public void Highmark_has_the_fixed_ids_from_the_architecture_contract()
    {
        var data = TestData.Real;
        var race = data.GetRace("highmark");
        foreach (string unit in new[] { "militia", "longbowman", "knight", "monk", "trebuchet" })
            Assert.Equal("highmark", data.GetUnit(unit).RaceId);
        foreach (string building in new[] { "barracks", "archery_range", "stable", "monastery", "siege_workshop", "market", "guild_hall", "quarry", "farm", "mill", "bakery", "highmark_castle" })
            Assert.Equal("highmark", data.GetBuilding(building).RaceId);
        Assert.Equal("highmark_castle", race.Castle.Id);
        Assert.Equal("stone", race.SpecialResourceId);
    }

    [Fact]
    public void Verdant_has_the_fixed_ids_from_the_architecture_contract()
    {
        var data = TestData.Real;
        var race = data.GetRace("verdant");
        foreach (string unit in new[] { "thornling", "seedcaster", "mossback_treant", "bloom_oracle", "elder_walker" })
            Assert.Equal("verdant", data.GetUnit(unit).RaceId);
        foreach (string building in new[] { "bramble_nest", "pollen_spire", "root_hollow", "moonpetal_shrine", "ancient_seed", "sap_well", "verdant_castle" })
            Assert.Equal("verdant", data.GetBuilding(building).RaceId);
        Assert.Equal(5, race.Units.Count);
        Assert.Equal(7, race.Buildings.Count);
        Assert.Equal("verdant_castle", race.Castle.Id);
        Assert.Equal("sap", race.SpecialResourceId);
    }

    [Fact]
    public void Every_projectile_id_has_a_model()
    {
        // The projectile models the art team delivers (ARCHITECTURE.md section 6); the id is the file name.
        var models = new HashSet<string> { "arrow", "boulder", "holy_bolt", "seed_pod", "sap_glob", "thorn" };
        var data = TestData.Real;
        foreach (var u in data.Units)
            if (u.Attack?.Projectile != null) Assert.Contains(u.Attack.Projectile.Id, models);
        foreach (var b in data.Buildings)
            if (b.Attack?.Projectile != null) Assert.Contains(b.Attack.Projectile.Id, models);
    }

    [Theory]
    [InlineData("bramble_nest", "thornling", 1, 90, 0)]
    [InlineData("pollen_spire", "seedcaster", 1, 110, 0)]
    [InlineData("root_hollow", "mossback_treant", 2, 220, 0)]
    [InlineData("moonpetal_shrine", "bloom_oracle", 2, 240, 0)]
    [InlineData("ancient_seed", "elder_walker", 3, 480, 2)]
    [InlineData("barracks", "militia", 1, 80, 0)]
    [InlineData("archery_range", "longbowman", 1, 110, 0)]
    [InlineData("stable", "knight", 2, 260, 0)]
    [InlineData("monastery", "monk", 2, 220, 0)]
    [InlineData("siege_workshop", "trebuchet", 3, 450, 2)]
    public void Military_roster_matches_the_design_document(string building, string unit, int tier, int gold, int stone)
    {
        var def = TestData.Real.GetBuilding(building);
        Assert.Equal(unit, def.Spawns!.Id);
        Assert.Equal(tier, def.Tier);
        Assert.Equal(tier, def.Spawns.Tier);
        Assert.Equal(gold, def.GoldCost);
        Assert.Equal(stone, def.SpecialCost);
        Assert.Same(def, def.Spawns.SpawnedBy);
    }

    [Theory]
    [InlineData("thornling", "normal", "medium")]
    [InlineData("seedcaster", "pierce", "light")]
    [InlineData("mossback_treant", "normal", "heavy")]
    [InlineData("bloom_oracle", "magic", "medium")]
    [InlineData("elder_walker", "siege", "fortified")]
    [InlineData("militia", "normal", "medium")]
    [InlineData("longbowman", "pierce", "light")]
    [InlineData("knight", "normal", "heavy")]
    [InlineData("monk", "magic", "light")]
    [InlineData("trebuchet", "siege", "fortified")]
    public void Units_have_the_attack_and_armor_types_of_the_design_document(string unit, string attack, string armor)
    {
        var def = TestData.Real.GetUnit(unit);
        Assert.Equal(attack, def.Attack!.AttackTypeId);
        Assert.Equal(armor, def.ArmorTypeId);
    }

    [Theory]
    [InlineData("market", 150)]
    [InlineData("quarry", 120)]
    [InlineData("farm", 60)]
    [InlineData("mill", 80)]
    [InlineData("bakery", 100)]
    public void Economy_buildings_cost_what_the_design_document_says(string building, int gold)
        => Assert.Equal(gold, TestData.Real.GetBuilding(building).GoldCost);

    [Fact]
    public void Every_building_and_castle_has_fortified_armor()
    {
        foreach (var b in TestData.Real.Buildings) Assert.Equal("fortified", b.ArmorTypeId);
    }

    [Fact]
    public void Build_menu_lists_placeable_buildings_only()
    {
        var race = TestData.Real.GetRace("highmark");
        Assert.DoesNotContain(race.BuildMenu, b => b.Id is "guild_hall" or "highmark_castle");
        Assert.Contains(race.BuildMenu, b => b.Id == "barracks");
        Assert.Contains(race.Buildings, b => b.Id == "guild_hall");
    }

    [Fact]
    public void Bounties_stay_in_the_range_the_design_asks_for()
    {
        foreach (var unit in TestData.Real.Units) Assert.InRange(unit.Bounty, 2, 10);
        Assert.True(TestData.Real.GetUnit("militia").Bounty < TestData.Real.GetUnit("knight").Bounty);
        Assert.True(TestData.Real.GetUnit("knight").Bounty < TestData.Real.GetUnit("trebuchet").Bounty);
    }

    [Fact]
    public void A_missing_file_is_reported_by_name()
    {
        var files = TestData.Files();
        files.Remove("units.json");
        Assert.False(GameData.TryLoad(files, out var data, out var problems));
        Assert.Null(data);
        Assert.Contains(problems, p => p.File == "units.json" && p.Message.Contains("missing"));
    }

    [Fact]
    public void Broken_json_is_reported_and_does_not_throw()
    {
        var files = TestData.Files();
        files["combat.json"] = "{ this is not json";
        Assert.False(GameData.TryLoad(files, out _, out var problems));
        Assert.Contains(problems, p => p.File == "combat.json" && p.Message.Contains("JSON"));
    }

    [Fact]
    public void Every_problem_is_reported_with_file_and_field_not_only_the_first()
    {
        var files = TestData.PatchedFiles(r =>
        {
            r.Unit("militia")["hp"] = -5;                                   // out of range
            r.Unit("knight")["armor"] = "plate";                            // unknown armor type
            r.Unit("longbowman")["attack"]!["damge"] = 3;                   // typo: unknown field
            r.Building("barracks")["spawns"]!["unit"] = "footman";          // unknown reference
            r.Building("stable")["buildTimeMs"] = 1234;                     // not a multiple of a tick
            r["economy.json"]["startingGold"] = "lots";                     // wrong type
        });
        Assert.False(GameData.TryLoad(files, out _, out var problems));
        Assert.Contains(problems, p => p.File == "units.json" && p.Field == "units[militia].hp");
        Assert.Contains(problems, p => p.File == "units.json" && p.Field == "units[knight].armor" && p.Message.Contains("plate"));
        Assert.Contains(problems, p => p.File == "units.json" && p.Field == "units[longbowman].attack.damge" && p.Message.Contains("unknown field"));
        Assert.Contains(problems, p => p.File == "buildings.json" && p.Field == "buildings[barracks].spawns.unit" && p.Message.Contains("footman"));
        Assert.Contains(problems, p => p.File == "buildings.json" && p.Field == "buildings[stable].buildTimeMs");
        Assert.Contains(problems, p => p.File == "economy.json" && p.Field == "startingGold");
        Assert.True(problems.Count >= 6);
    }

    [Fact]
    public void Load_throws_one_exception_that_lists_all_problems()
    {
        var files = TestData.PatchedFiles(r =>
        {
            r.Unit("militia").Remove("hp");
            r.Unit("monk").Remove("name");
        });
        var e = Assert.Throws<GameDataException>(() => GameData.Load(files));
        Assert.Equal(2, e.Problems.Count);
        Assert.Contains("units[militia].hp", e.Message);
        Assert.Contains("units[monk].name", e.Message);
    }

    [Fact]
    public void Decimals_are_rejected_because_the_simulation_is_integer_only()
    {
        var files = TestData.PatchedFiles(r => r.Unit("militia")["hp"] = 420.5);
        Assert.False(GameData.TryLoad(files, out _, out var problems));
        Assert.Contains(problems, p => p.Field == "units[militia].hp" && p.Message.Contains("integer"));
    }

    [Fact]
    public void Cross_file_references_are_checked()
    {
        var files = TestData.PatchedFiles(r =>
        {
            r["races.json"]["races"]![0]!["castle"] = "barracks";
            r.ById("upgrades.json", "tempered_arms")["atBuildings"]!.AsArray().Add("paladin_hall");
            r["ai.json"]["openings"]![0]!["build"]!.AsArray().Add("guild_hall");
            r.Building("mill")["link"]!["requires"] = "windmill";
        });
        Assert.False(GameData.TryLoad(files, out _, out var problems));
        Assert.Contains(problems, p => p.File == "races.json" && p.Field == "races[highmark].castle");
        Assert.Contains(problems, p => p.File == "upgrades.json" && p.Message.Contains("paladin_hall"));
        Assert.Contains(problems, p => p.File == "ai.json" && p.Message.Contains("guild_hall"));
        Assert.Contains(problems, p => p.File == "buildings.json" && p.Message.Contains("windmill"));
    }

    [Fact]
    public void Unknown_ability_type_names_the_known_ones()
    {
        var files = TestData.PatchedFiles(r =>
            r.Unit("militia")["abilities"] = new JsonArray(new JsonObject { ["type"] = "teleport" }));
        Assert.False(GameData.TryLoad(files, out _, out var problems));
        Assert.Contains(problems, p => p.Message.Contains("teleport") && p.Message.Contains("charge"));
    }

    [Fact]
    public void A_projectile_that_cannot_hit_is_rejected()
    {
        var files = TestData.PatchedFiles(r => r.Unit("longbowman")["attack"]!["projectile"]!["homing"] = false);
        Assert.False(GameData.TryLoad(files, out _, out var problems));
        Assert.Contains(problems, p => p.Field.EndsWith("projectile.homing"));
    }

    [Fact]
    public void Match_rejects_a_config_with_unknown_ids()
    {
        var data = TestData.Real;
        Assert.Throws<ArgumentException>(() => new Match(data, new MatchConfig { Player0 = new PlayerConfig("elves"), Player1 = new PlayerConfig("highmark") }));
        Assert.Throws<ArgumentException>(() => new Match(data, new MatchConfig { Player0 = new PlayerConfig("highmark", "godlike"), Player1 = new PlayerConfig("highmark") }));
        Assert.Throws<ArgumentException>(() => new Match(data, new MatchConfig
        {
            Player0 = new PlayerConfig { RaceId = "highmark", AiDifficultyId = "hard", AiOpeningId = "no_such_opening" },
            Player1 = new PlayerConfig("highmark"),
        }));
    }
}
