namespace SpaceBattle.Game.Match;

internal static class RosterValidator
{
    public static void Validate(IReadOnlyList<string> teamA, IReadOnlyList<string> teamB, MatchRules rules)
    {
        ArgumentNullException.ThrowIfNull(teamA);
        ArgumentNullException.ThrowIfNull(teamB);
        if (teamA.Count != rules.TeamSize || teamB.Count != rules.TeamSize)
            throw new ArgumentException("В обеих командах должно быть заданное число игроков.");
        var names = teamA.Concat(teamB).ToArray();
        if (names.Any(string.IsNullOrWhiteSpace) || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
            throw new ArgumentException("Идентификаторы игроков должны быть непустыми и уникальными.");
    }
}
