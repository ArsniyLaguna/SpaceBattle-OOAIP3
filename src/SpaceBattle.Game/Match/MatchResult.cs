namespace SpaceBattle.Game.Match;

public sealed record MatchResult(int ScoreA, int ScoreB, IReadOnlyList<PlayerResult> Players)
{
    public int? Winner => SelectOutcome<int?>(0, 1, null);

    public T SelectOutcome<T>(T teamA, T teamB, T draw) => ScoreA.CompareTo(ScoreB) switch
    {
        > 0 => teamA,
        < 0 => teamB,
        _ => draw
    };
}
