using SpaceBattle.Game.Match;

namespace SpaceBattle.Demo;

/// <summary>Детерминированная простая стратегия для автономной демонстрации.</summary>
public sealed class SimplePilot : IPlayerController
{
    private readonly MatchRules _rules;
    private readonly int _moveEveryTicks;

    public SimplePilot(MatchRules rules, int moveEveryTicks)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(moveEveryTicks);
        _rules = rules;
        _moveEveryTicks = moveEveryTicks;
    }

    public PlayerAction Decide(string player, MatchObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        var self = observation.Players.Single(p => p.Player == player);
        if (self.Ammo < _rules.AmmoPerShot || self.Fuel < _rules.FuelPerMove) return PlayerAction.RequestSupply;
        var target = observation.Players.Where(p => p.Team != self.Team)
            .OrderBy(p => DistanceSquared(p.Position, self.Position)).First();
        var dx = target.Position.X - self.Position.X;
        var dy = target.Position.Y - self.Position.Y;
        if (dx != 0 || dy != 0)
        {
            var desired = Math.Atan2(dy, dx) * 180 / Math.PI;
            var delta = Math.IEEERemainder(desired - self.HeadingDegrees, 360);
            var step = Math.IEEERemainder(_rules.TurnDegrees, 360);
            // Выбираем ближайший курс. При равных отклонениях сохраняем текущий.
            if (step != 0 && Math.Abs(delta) > Math.Abs(step) / 2)
                return delta * step > 0 ? PlayerAction.TurnRight : PlayerAction.TurnLeft;
        }
        return observation.Elapsed % _moveEveryTicks == 0 ? PlayerAction.Move : PlayerAction.Fire;
    }
    private static double DistanceSquared(Cell a, Cell b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
}
