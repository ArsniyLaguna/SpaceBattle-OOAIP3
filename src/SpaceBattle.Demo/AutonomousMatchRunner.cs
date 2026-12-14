using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;

namespace SpaceBattle.Demo;

public sealed class AutonomousMatchRunner
{
    private readonly Func<GameSettings, BattleMatch> _create;

    public AutonomousMatchRunner() : this(DemoMatchFactory.Create) { }

    public AutonomousMatchRunner(Func<GameSettings, BattleMatch> create) =>
        _create = create ?? throw new ArgumentNullException(nameof(create));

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
        var match = _create(settings);
        var players = match.Players.Select(ship => ship.Player).ToArray();
        logger.Start(players.Length / 2);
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
