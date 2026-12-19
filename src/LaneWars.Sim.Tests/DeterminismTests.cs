using LaneWars.Sim;
using static LaneWars.Sim.Tests.MatchExtensions;

namespace LaneWars.Sim.Tests;

public class DeterminismTests
{
    private static List<ulong> Checksums(ulong seed, int ticks, string ai0 = "hard", string ai1 = "hard", string? race0 = null, string? race1 = null)
    {
        var match = NewMatch(seed: seed, ai0: ai0, ai1: ai1, race0: race0, race1: race1);
        var list = new List<ulong>(ticks);
        for (int i = 0; i < ticks; i++)
        {
            match.Step();
            list.Add(match.Checksum());
        }
        return list;
    }

    [Fact]
    public void The_same_seed_gives_the_same_checksum_on_every_tick()
    {
        const int ticks = 8 * 60 * Tps; // deep into the fighting
        var a = Checksums(1234, ticks);
        var b = Checksums(1234, ticks);
        for (int i = 0; i < ticks; i++)
            Assert.True(a[i] == b[i], $"checksums differ at tick {i + 1}");
    }

    [Theory]
    [InlineData("verdant", "verdant")]
    [InlineData("highmark", "verdant")]
    [InlineData("verdant", "highmark")]
    public void The_same_seed_gives_the_same_checksum_with_every_pairing_of_races(string race0, string race1)
    {
        const int ticks = 8 * 60 * Tps; // saplings have matured, Sap has been spent
        var a = Checksums(4321, ticks, race0: race0, race1: race1);
        var b = Checksums(4321, ticks, race0: race0, race1: race1);
        for (int i = 0; i < ticks; i++)
            Assert.True(a[i] == b[i], $"checksums differ at tick {i + 1}");
    }

    [Fact]
    public void Another_seed_gives_another_match()
    {
        const int ticks = 3 * 60 * Tps;
        var a = Checksums(1, ticks);
        var b = Checksums(2, ticks);
        Assert.NotEqual(a[^1], b[^1]);
    }

    [Fact]
    public void The_checksum_reflects_every_change_of_state()
    {
        var a = NewMatch();
        var b = NewMatch();
        Assert.Equal(a.Checksum(), b.Checksum());
        a.Step();
        Assert.NotEqual(a.Checksum(), b.Checksum()); // one tick ahead
        b.Step();
        Assert.Equal(a.Checksum(), b.Checksum());

        a.Enqueue(new PlaceBuildingCommand(0, "barracks", new Cell(8, 0)));
        b.Enqueue(new PlaceBuildingCommand(0, "barracks", new Cell(8, 2)));
        a.Step();
        b.Step();
        Assert.NotEqual(a.Checksum(), b.Checksum());
    }

    /// <summary>Lets the built-in AI play and writes down what it ordered and when.</summary>
    private sealed class Recorder : IAiController
    {
        private readonly IAiController _inner;
        public readonly List<Command> Commands = new();

        public Recorder(IAiController inner) => _inner = inner;

        public void OnRoundStarted(Match match, int player) => _inner.OnRoundStarted(match, player);

        public void Think(Match match, int player, List<Command> commands)
        {
            int before = commands.Count;
            _inner.Think(match, player, commands);
            for (int i = before; i < commands.Count; i++)
            {
                // Pin the command to the tick it was given on, as a lockstep client would.
                commands[i] = commands[i] with { ApplyTick = match.Tick };
                Commands.Add(commands[i]);
            }
        }
    }

    [Fact]
    public void Replaying_the_recorded_commands_reproduces_the_match_tick_for_tick()
    {
        var data = TestData.Real;
        const ulong seed = 77;
        const int ticks = 7 * 60 * Tps;
        var recorders = new Recorder[2];
        for (int p = 0; p < 2; p++)
            recorders[p] = new Recorder(new StandardAi(data, data.Ai.FindDifficulty("hard")!, SimRng.Derive(seed, (ulong)(p + 1)), null));
        var original = new Match(data, new MatchConfig
        {
            Seed = seed,
            Player0 = new PlayerConfig { RaceId = "highmark", Controller = recorders[0] },
            Player1 = new PlayerConfig { RaceId = "verdant", Controller = recorders[1] },
        });
        var expected = new List<ulong>(ticks);
        for (int i = 0; i < ticks; i++)
        {
            original.Step();
            expected.Add(original.Checksum());
        }
        // Player 1's commands first: the order of arrival between the players must not matter.
        var commands = recorders[1].Commands.Concat(recorders[0].Commands).ToList();
        Assert.True(commands.Count > 10, "the AIs should have built something");

        // The replay has no AI at all: only the seed and the commands, all queued ahead of time.
        var replay = NewMatch(data, seed, race0: "highmark", race1: "verdant");
        foreach (var command in commands) Assert.Equal(CommandResult.Ok, replay.Enqueue(command));
        for (int i = 0; i < ticks; i++)
        {
            replay.Step();
            Assert.Equal(0, replay.Events.CommandRejected.Count);
            Assert.True(expected[i] == replay.Checksum(), $"replay differs at tick {i + 1}");
        }
    }

    [Theory]
    [InlineData("hard", "hard", 11, "highmark", "highmark")]
    [InlineData("medium", "easy", 12, "highmark", "highmark")]
    [InlineData("easy", "hard", 13, "highmark", "highmark")]
    [InlineData("hard", "hard", 14, "verdant", "verdant")]
    [InlineData("hard", "medium", 15, "highmark", "verdant")]
    [InlineData("easy", "hard", 16, "verdant", "highmark")]
    public void Two_ais_play_a_whole_match_to_the_end(string ai0, string ai1, int seed, string race0, string race1)
    {
        var match = NewMatch(seed: (ulong)seed, ai0: ai0, ai1: ai1, race0: race0, race1: race1);
        var map = match.Data.Map;
        Assert.True(map.RoundTimeLimitTicks > 0);
        int bound = 3 * (map.RoundTimeLimitTicks + map.IntermissionTicks) + 10;
        int peakUnits = 0;
        var roundEnds = new List<RoundEndedEvent>();
        int ticks = 0;
        while (match.Phase != MatchPhase.MatchOver)
        {
            Assert.True(++ticks <= bound, "the match must end in bounded time");
            match.Step();
            foreach (var e in match.Events.RoundEnded) roundEnds.Add(e);
            if (match.Units.Count > peakUnits) peakUnits = match.Units.Count;
            if (ticks % 20 != 0) continue;

            int lastId = 0;
            foreach (var u in match.Units)
            {
                Assert.True(u.Id > lastId);
                lastId = u.Id;
                Assert.True(u.IsAlive);
                Assert.InRange(u.Hp, 1, u.MaxHp);
                Assert.InRange(u.X, 0, map.LengthMm);
                Assert.InRange(u.Y, 0, map.WidthMm);
            }
            foreach (var b in match.Buildings) Assert.InRange(b.Hp, 1, b.MaxHp);
            foreach (var p in match.Players) Assert.True(p.Gold >= 0 && p.Special >= 0);
        }

        Assert.InRange(match.Winner, 0, 1);
        Assert.Equal(match.RoundsToWin, match.Players[match.Winner].RoundsWon);
        Assert.InRange(roundEnds.Count, 2, 3);
        Assert.True(peakUnits > 20, $"expected real armies, peak was {peakUnits} units");
        Assert.Equal(match.Players[0].RoundsWon + match.Players[1].RoundsWon, roundEnds.Count);
    }

    [Fact]
    public void Events_and_state_tell_the_same_story()
    {
        var match = NewMatch(seed: 21, ai0: "hard", ai1: "medium", roundsToWin: 1);
        var alive = new HashSet<int>();
        var flying = new HashSet<int>();
        var standing = new HashSet<int>();
        foreach (var e in match.Events.BuildingPlaced) standing.Add(e.BuildingId);
        int spawned = 0, died = 0;
        int limit = match.Data.Map.RoundTimeLimitTicks + 10;
        for (int t = 0; t < limit && match.Phase == MatchPhase.Playing; t++)
        {
            match.Step();
            var ev = match.Events;
            foreach (var e in ev.UnitSpawned)
            {
                Assert.True(alive.Add(e.UnitId));
                var unit = match.Units.Find(e.UnitId);
                Assert.NotNull(unit);
                Assert.Same(e.Type, unit!.Def);
                Assert.Equal(e.Player, unit.Player);
                spawned++;
            }
            foreach (var e in ev.BuildingPlaced) Assert.True(standing.Add(e.BuildingId));
            foreach (var e in ev.AttackStarted)
            {
                Assert.True(e.AttackerIsBuilding ? standing.Contains(e.AttackerId) : alive.Contains(e.AttackerId));
                Assert.True(e.TargetIsBuilding ? standing.Contains(e.TargetId) : alive.Contains(e.TargetId));
            }
            foreach (var e in ev.ProjectileFired) Assert.True(flying.Add(e.ProjectileId));
            foreach (var e in ev.ProjectileHit) Assert.True(flying.Remove(e.ProjectileId), "every hit belongs to a projectile that was fired");
            foreach (var e in ev.DamageDealt)
            {
                Assert.True(e.Amount > 0);
                Assert.True(e.TargetIsBuilding ? standing.Contains(e.TargetId) : alive.Contains(e.TargetId), "damage to something that does not exist");
                Assert.Equal(e.RemainingHp == 0, e.Flags.HasFlag(DamageFlags.Killed));
            }
            foreach (var e in ev.Healed) Assert.Contains(e.TargetId, alive);
            foreach (var e in ev.UnitDied)
            {
                Assert.True(alive.Remove(e.UnitId), "a unit dies once, after it spawned");
                Assert.Null(match.Units.Find(e.UnitId));
                died++;
            }
            foreach (var e in ev.BuildingDestroyed)
            {
                Assert.True(standing.Remove(e.BuildingId));
                Assert.Null(match.Buildings.Find(e.BuildingId));
            }
            foreach (var e in ev.BuildingCompleted) Assert.True(match.Buildings.Find(e.BuildingId)!.IsComplete);

            Assert.Equal(alive.Count, match.Units.Count);
            Assert.Equal(standing.Count, match.Buildings.Count);
            Assert.Equal(flying.Count, match.Projectiles.Count);
        }
        Assert.NotEqual(MatchPhase.Playing, match.Phase);
        Assert.True(spawned > 50 && died > 20, $"spawned {spawned}, died {died}");
        Assert.Equal(spawned, match.Players[0].Stats.UnitsSpawned + match.Players[1].Stats.UnitsSpawned);
        Assert.Equal(died, match.Players[0].Stats.UnitsLost + match.Players[1].Stats.UnitsLost);
    }
}
