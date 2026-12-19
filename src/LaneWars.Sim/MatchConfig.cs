namespace LaneWars.Sim;

/// <summary>How one side of a match is set up.</summary>
public sealed class PlayerConfig
{
    /// <summary>Race id from races.json, e.g. <c>highmark</c>.</summary>
    public string RaceId { get; init; } = "";

    /// <summary>Difficulty id from ai.json (<c>easy</c>, <c>medium</c>, <c>hard</c>) to let the built-in AI play this side; null for a human.</summary>
    public string? AiDifficultyId { get; init; }

    /// <summary>Forces the built-in AI to start with this opening from ai.json instead of picking one. Used for balancing.</summary>
    public string? AiOpeningId { get; init; }

    /// <summary>A custom controller. Takes precedence over <see cref="AiDifficultyId"/>.</summary>
    public IAiController? Controller { get; init; }

    public PlayerConfig() { }

    public PlayerConfig(string raceId, string? aiDifficultyId = null)
    {
        RaceId = raceId;
        AiDifficultyId = aiDifficultyId;
    }
}

/// <summary>Everything that defines a match besides the data and the commands. Same config + same commands = same match.</summary>
public sealed class MatchConfig
{
    /// <summary>Seed of the match's random number generator.</summary>
    public ulong Seed { get; init; }

    /// <summary>Player 0 defends the low-X end of the lane.</summary>
    public PlayerConfig Player0 { get; init; } = new();

    /// <summary>Player 1 defends the high-X end of the lane.</summary>
    public PlayerConfig Player1 { get; init; } = new();

    /// <summary>Round wins needed to win the match. Null takes the value from map.json (2 = best of three).</summary>
    public int? RoundsToWin { get; init; }
}

public enum MatchPhase
{
    /// <summary>A round is being played.</summary>
    Playing,
    /// <summary>A round just ended; the battlefield is frozen until the next round starts.</summary>
    Intermission,
    /// <summary>The series is decided. <see cref="Match.Step"/> does nothing any more.</summary>
    MatchOver,
}

/// <summary>
/// Decides what an AI-controlled player builds. A controller only sees the public state of the match (the same
/// a human sees) and answers with commands. It keeps its own random number generator.
/// </summary>
public interface IAiController
{
    /// <summary>Called when a round starts, before its first tick.</summary>
    void OnRoundStarted(Match match, int player);

    /// <summary>Called once per tick while a round is running. Add commands to <paramref name="commands"/>.</summary>
    void Think(Match match, int player, List<Command> commands);
}
