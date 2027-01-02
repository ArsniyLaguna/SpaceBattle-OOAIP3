using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;

namespace SpaceBattle.Demo;

public sealed class AutonomousMatchRunner
{
    private readonly Func<GameSettings, BattleMatch> _create;

    public AutonomousMatchRunner(Func<GameSettings, BattleMatch> create) =>
        _create = create ?? throw new ArgumentNullException(nameof(create));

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
            // Демонстрационные пилоты по-прежнему принимают одно решение в секунду.
            if (match.Elapsed % match.TicksPerSecond == 0)
            {
                var snapshot = match.Observe();
                foreach (var player in players)
                    match.Submit(player, controller.Decide(player, snapshot));
            }
            foreach (var e in match.Tick()) logger.Event(e);
        }
        logger.Finish(match.Result);
        return match.Result;
    }
}
