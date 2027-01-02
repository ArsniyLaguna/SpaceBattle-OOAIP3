namespace SpaceBattle.Game.Match;

internal static class RosterValidator
{
    public static void Validate(IReadOnlyList<string> teamA, IReadOnlyList<string> teamB, MatchRules rules)
    {
        ArgumentNullException.ThrowIfNull(teamA);
        ArgumentNullException.ThrowIfNull(teamB);
        Guard.Argument(teamA.Count == rules.TeamSize && teamB.Count == rules.TeamSize,
            "В обеих командах должно быть заданное число игроков.");
        var names = teamA.Concat(teamB).ToArray();
        Guard.Argument(names.All(name => !string.IsNullOrWhiteSpace(name)) &&
            names.Distinct(StringComparer.Ordinal).Count() == names.Length,
            "Идентификаторы игроков должны быть непустыми и уникальными.");
    }
}
