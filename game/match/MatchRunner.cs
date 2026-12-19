using System;
using System.Collections.Generic;
using Godot;
using LaneWars.Sim;

namespace LaneWars.Game;

/// <summary>Who plays a match: seed, race per side, AI per side (null = a person).</summary>
public sealed record MatchSetup
{
    public ulong Seed { get; init; } = 1;
    public string[] Races { get; init; } = { "highmark", "highmark" };
    /// <summary>AI difficulty id per side from ai.json, or null for a human.</summary>
    public string?[] Ai { get; init; } = { null, "medium" };
    /// <summary>The side the person at the screen plays, or -1 when nobody does (autoplay).</summary>
    public int Human { get; init; } = 0;

    /// <summary>The side the camera and HUD belong to.</summary>
    public int ViewPlayer => Human >= 0 ? Human : 0;
}

/// <summary>
/// Owns the simulation of one match and steps it in fixed ticks from the frame clock.
/// Everything that wants to change the match goes through <see cref="Submit"/>; everything that
/// shows it listens to <see cref="Stepped"/> (raised after every single tick, so no event of the
/// simulation is missed when several ticks run in one frame) and draws between ticks with
/// <see cref="Alpha"/>.
/// </summary>
public sealed partial class MatchRunner : Node
{
    public const double TickSeconds = 1.0 / SimTime.TicksPerSecond;

    private static GameData? _data;
    private double _accumulator;
    private readonly List<Command> _log = new();

    public Match Match { get; private set; } = null!;
    public MatchSetup Setup { get; private set; } = new();
    public bool Running => Match != null;

    /// <summary>Game seconds per real second. 1 = normal.</summary>
    public float Speed { get; set; } = 1f;
    public bool Paused { get; set; }
    /// <summary>0..1: how far the frame is between the last two ticks.</summary>
    public float Alpha { get; private set; } = 1f;
    /// <summary>Ticks stepped during the last frame.</summary>
    public int StepsLastFrame { get; private set; }
    /// <summary>Milliseconds the simulation took in the last frame.</summary>
    public double SimMsLastFrame { get; private set; }

    /// <summary>Raised right after a match was created (its first events are readable).</summary>
    public event Action<Match>? Started;
    /// <summary>Raised after every tick.</summary>
    public event Action<Match>? Stepped;

    /// <summary>Folder of the game data; --data=&lt;dir&gt; points it elsewhere (tests with changed data).</summary>
    public static string DataDir { get; set; } = "res://data";

    /// <summary>The game data, loaded once per program. Throws GameDataException with every problem.</summary>
    public static GameData Data => _data ??= LoadData();

    private static GameData LoadData()
    {
        var files = new Dictionary<string, string>();
        foreach (var name in GameData.FileNames)
        {
            var path = DataDir.TrimEnd('/', '\\') + "/" + name;
            if (FileAccess.FileExists(path)) files[name] = FileAccess.GetFileAsString(path);
        }
        return GameData.Load(files);
    }

    public override void _Ready()
    {
        Name = "MatchRunner";
        // The match keeps its own clock; pausing the scene tree is not used.
        ProcessPriority = -100;
    }

    public void Start(MatchSetup setup)
    {
        Setup = setup;
        _log.Clear();
        _accumulator = 0;
        Alpha = 1f;
        Paused = false;
        Match = new Match(Data, ConfigOf(setup));
        Started?.Invoke(Match);
    }

    public void Stop()
    {
        Match = null!;
    }

    private static MatchConfig ConfigOf(MatchSetup s) => new()
    {
        Seed = s.Seed,
        Player0 = new PlayerConfig(s.Races[0], s.Ai[0]),
        Player1 = new PlayerConfig(s.Races[1], s.Ai[1]),
    };

    /// <summary>
    /// Sends an order. It applies in the next tick; the result says at once whether it can work.
    /// Accepted orders are kept with their tick, which is all a replay needs.
    /// </summary>
    public CommandResult Submit(Command command)
    {
        if (Match == null) return CommandResult.RoundNotRunning;
        var stamped = command with { ApplyTick = Match.Tick + 1 };
        // Ask first: a command with a tick is only checked for ids when it is queued.
        var check = command switch
        {
            PlaceBuildingCommand p => Match.CanPlace(p.Player, p.BuildingTypeId, p.Cell),
            UpgradeBuildingCommand u => Match.CanUpgrade(u.Player, u.BuildingId, u.UpgradeId),
            DemolishBuildingCommand d => Match.CanDemolish(d.Player, d.BuildingId),
            UseLastResortCommand r => Match.CanUseLastResort(r.Player, r.X, r.Y),
            _ => CommandResult.UnknownCommand,
        };
        if (check != CommandResult.Ok) return check;
        var result = Match.Enqueue(stamped);
        if (result == CommandResult.Ok) _log.Add(stamped);
        return result;
    }

    public override void _Process(double delta)
    {
        StepsLastFrame = 0;
        SimMsLastFrame = 0;
        if (Match == null) return;
        if (!Paused && Match.Phase != MatchPhase.MatchOver)
        {
            _accumulator += delta * Speed;
            // A long frame must not start a spiral: drop time the simulation cannot catch up with.
            var cap = Math.Max(5, (int)Math.Ceiling(Speed * 4));
            var start = Time.GetTicksUsec();
            while (_accumulator >= TickSeconds && StepsLastFrame < cap)
            {
                Match.Step();
                StepsLastFrame++;
                _accumulator -= TickSeconds;
                Stepped?.Invoke(Match);
                if (Match == null || Match.Phase == MatchPhase.MatchOver) break;
            }
            SimMsLastFrame = (Time.GetTicksUsec() - start) / 1000.0;
            if (_accumulator > TickSeconds) _accumulator = TickSeconds;
        }
        if (Match == null) return;
        Alpha = Match.Phase == MatchPhase.Playing && !Paused
            ? (float)Math.Clamp(_accumulator / TickSeconds, 0.0, 1.0)
            : Paused ? Alpha : 1f;
    }

    /// <summary>
    /// Proves that showing the match did not change it: plays the same seed and the same orders
    /// again without any view and compares the state hash at the current tick.
    /// </summary>
    public bool VerifyAgainstHeadless(out ulong client, out ulong headless)
    {
        client = Match.Checksum();
        var copy = new Match(Data, ConfigOf(Setup));
        // Every order is handed over on the tick it was given on, as in the live match: the
        // simulation drops orders that are still waiting when a round ends, so the whole list
        // cannot be queued in advance.
        var next = 0;
        while (copy.Tick < Match.Tick)
        {
            while (next < _log.Count && _log[next].ApplyTick <= copy.Tick + 1) copy.Enqueue(_log[next++]);
            var before = copy.Tick;
            copy.Step();
            // A replay that ends the match earlier than the live one has already gone another way.
            if (copy.Tick == before) break;
        }
        headless = copy.Checksum();
        return client == headless && copy.Tick == Match.Tick;
    }
}
