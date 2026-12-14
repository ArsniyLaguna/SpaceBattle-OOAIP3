using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;

namespace SpaceBattle.Demo;

public sealed class AutonomousMatchRunner
{
    public MatchResult Run(GameSettings settings, TextWriter output, string resultPath, IPlayerController controller)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resultPath);
        ArgumentNullException.ThrowIfNull(settings);
        JsonResultWriter.Prepare(settings.SourcePath, resultPath);
        var result = Run(settings, output, controller);
        JsonResultWriter.Write(resultPath, result);
        new MatchLogger(output).Saved(resultPath);
        return result;
    }

    public MatchResult Run(GameSettings settings, TextWriter output, IPlayerController controller)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(output);
        var logger = new MatchLogger(output);
        ArgumentNullException.ThrowIfNull(controller);
        var rules = settings.Match;
        string[] Roster(string team) => Enumerable.Range(1, rules.TeamSize).Select(i => team + i).ToArray();
        var random = new Random(settings.Demo.RandomSeed);
        var match = new BattleMatch(Roster("A"), Roster("B"), rules,
            _ => new Cell(random.Next(rules.Width), random.Next(rules.Height)), settings.Demo.Obstacles);
        var players = match.Players.Select(ship => ship.Player).ToArray();
        logger.Start(rules.TeamSize);
        while (match.Result is null)
        {
            var snapshot = match.Observe();
            foreach (var player in players)
                match.Submit(player, controller.Decide(player, snapshot));
            foreach (var e in match.Tick()) logger.Event(e);
        }
        logger.Finish(match.Result);
        return match.Result;
    }
}
