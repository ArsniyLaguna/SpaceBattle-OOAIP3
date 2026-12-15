namespace SpaceBattle.Game.Match;

public sealed record MatchResult(int ScoreA, int ScoreB, IReadOnlyList<PlayerResult> Players)
{
    public int? Winner => ScoreA == ScoreB ? null : ScoreA > ScoreB ? 0 : 1;
}
