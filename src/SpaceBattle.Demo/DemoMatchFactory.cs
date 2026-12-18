using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;

namespace SpaceBattle.Demo;

internal static class DemoMatchFactory
{
    public static BattleMatch Create(GameSettings settings, MapSettings map, int seed)
    {
        var rules = settings.Match;
        string[] Roster(string team) => Enumerable.Range(1, rules.TeamSize).Select(i => team + i).ToArray();
        return new BattleMatch(Roster("A"), Roster("B"), rules,
            MeteorSequence.Create(rules, seed), map.Obstacles);
    }
}
