namespace SpaceBattle.Server;

public static class Rating
{
    public static IReadOnlyDictionary<string, int> Changes(MatchResult result, int step) =>
        result.Players.ToDictionary(p => p.Player,
            p => result.Winner == null ? 0 : result.Winner == p.Team ? step : -step);
}
