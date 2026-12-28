namespace SpaceBattle.Server;

public static class Rating
{
    public static IReadOnlyDictionary<string, int> Changes(MatchResult result, int step)
    {
        var changeA = result.SelectOutcome(step, -step, 0);
        int[] byTeam = [changeA, -changeA];
        return result.Players.ToDictionary(p => p.Player, p => byTeam[p.Team]);
    }
}
