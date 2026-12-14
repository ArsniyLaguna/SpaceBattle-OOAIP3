using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;

namespace SpaceBattle.Demo;

internal static class DemoMatchFactory
{
    public static BattleMatch Create(GameSettings settings)
    {
        var rules = settings.Match;
        string[] Roster(string team) => Enumerable.Range(1, rules.TeamSize).Select(i => team + i).ToArray();
        var random = new Random(settings.Demo.RandomSeed);
        return new BattleMatch(Roster("A"), Roster("B"), rules,
            _ => new Cell(random.Next(rules.Width), random.Next(rules.Height)), settings.Demo.Obstacles);
    }
}
