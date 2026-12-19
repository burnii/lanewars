namespace LaneWars.Sim;

/// <summary>One problem found while loading the data files.</summary>
public sealed record DataProblem(string File, string Field, string Message)
{
    public override string ToString() => $"{File}: {Field}: {Message}";
}

/// <summary>Thrown by <see cref="GameData.Load"/> when the data is invalid. Lists every problem, not only the first.</summary>
public sealed class GameDataException : Exception
{
    public IReadOnlyList<DataProblem> Problems { get; }

    public GameDataException(IReadOnlyList<DataProblem> problems)
        : base(BuildMessage(problems))
    {
        Problems = problems;
    }

    private static string BuildMessage(IReadOnlyList<DataProblem> problems)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("Game data is invalid (").Append(problems.Count).Append(" problem(s)):");
        foreach (var p in problems) sb.Append("\n  ").Append(p);
        return sb.ToString();
    }
}
