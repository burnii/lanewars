using LaneWars.Sim;

namespace LaneWars.Sim.Tests;

/// <summary>The examples of docs/SIM_API.md, kept compiling and running.</summary>
public class DocExampleTests
{
    [Fact]
    public void The_sixty_second_tour_runs_as_written()
    {
        var console = new StringWriter();

        // 1. Load the data (once per program). Throws GameDataException listing every problem.
        GameData data = GameData.LoadFromDirectory(TestData.Directory);

        // 2. Create a match: human on the left, built-in AI on the right.
        var match = new Match(data, new MatchConfig
        {
            Seed = 42,
            Player0 = new PlayerConfig("highmark"),
            Player1 = new PlayerConfig("highmark", "medium"),
        });

        // 3. Give orders. The result says at once whether the order can work.
        CommandResult result = match.Enqueue(new PlaceBuildingCommand(0, "barracks", new Cell(8, 2)));
        console.WriteLine(result); // Ok

        // 4. Step the match 20 times per second of game time and read what happened.
        for (int tick = 0; tick < 60 * SimTime.TicksPerSecond; tick++)
        {
            match.Step();
            foreach (var e in match.Events.BuildingCompleted)
                console.WriteLine($"{match.Tick}: player {e.Player} finished a {e.Type.Name}");
            foreach (var e in match.Events.UnitSpawned)
                console.WriteLine($"{match.Tick}: {e.Type.Id} #{e.UnitId} appears at {e.X / 1000.0:0.0} m, {e.Y / 1000.0:0.0} m");
        }

        console.WriteLine($"Gold: {match.Players[0].Gold}, units on the field: {match.Units.Count}");

        string output = console.ToString();
        Assert.StartsWith("Ok", output);
        Assert.Contains("player 0 finished a Barracks", output);
        Assert.Contains("militia #", output);
        Assert.True(match.Units.Count > 0);
    }

    [Fact]
    public void Loading_from_a_dictionary_works_like_the_godot_example()
    {
        var files = new Dictionary<string, string>();
        foreach (string name in GameData.FileNames)
            files[name] = File.ReadAllText(Path.Combine(TestData.Directory, name));
        GameData data = GameData.Load(files);
        Assert.Equal(8, GameData.FileNames.Count);
        Assert.NotEmpty(data.Races);
    }

    [Fact]
    public void The_interpolation_recipe_never_jumps_more_than_one_tick_of_movement()
    {
        var match = MatchExtensions.NewMatch(seed: 9, ai0: "hard", ai1: "hard");
        match.Run(4 * 60 * SimTime.TicksPerSecond);
        Assert.NotEmpty(match.Units);
        int fastest = 0;
        foreach (var def in match.Data.Units) fastest = Math.Max(fastest, def.MoveSpeed * 2); // charge and pushes included
        for (int i = 0; i < 100; i++)
        {
            match.Step();
            foreach (var u in match.Units)
            {
                long dx = u.X - u.PrevX, dy = u.Y - u.PrevY;
                Assert.True(dx * dx + dy * dy <= (long)fastest * fastest, $"{u.Def.Id} moved {dx},{dy} in one tick");
                Assert.False(u.FacingX == 0 && u.FacingY == 0);
            }
        }
    }
}
