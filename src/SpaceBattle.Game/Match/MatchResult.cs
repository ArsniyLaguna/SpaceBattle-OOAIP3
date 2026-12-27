namespace SpaceBattle.Game.Match;

public sealed record MatchResult(int ScoreA, int ScoreB, IReadOnlyList<PlayerResult> Players)
{
    public int? Winner => ScoreA.CompareTo(ScoreB) switch
    {
        > 0 => 0,
        < 0 => 1,
        _ => null
    };
}
