namespace SpaceBattle.Game.Match;

internal static class SpawnService
{
    public static void Place(MatchWorld world, IReadOnlyList<string> teamA, IReadOnlyList<string> teamB)
    {
        var rules = world.Rules;
        for (var i = 0; i < rules.TeamSize; i++)
        {
            var row = (int)(((2L * i + 1) * rules.Height) / (2L * rules.TeamSize));
            world.AddShip(teamA[i], 0, rules.TeamASpawnPoints?[i] ?? new Cell(rules.SpawnInset, row),
                rules.TeamAInitialHeadingDegrees);
            world.AddShip(teamB[i], 1, rules.TeamBSpawnPoints?[i] ?? new Cell(rules.Width - 1 - rules.SpawnInset, row),
                rules.TeamBInitialHeadingDegrees);
        }
    }
}
