namespace SpaceBattle.Server;

public static class Rating
{
    public static IReadOnlyDictionary<string, int> Changes(MatchResult result, int step)
    {
        var winner = result.Winner;
        return result.Players.ToDictionary(p => p.Player,
            p => winner == null ? 0 : winner == p.Team ? step : -step);
    }
}
