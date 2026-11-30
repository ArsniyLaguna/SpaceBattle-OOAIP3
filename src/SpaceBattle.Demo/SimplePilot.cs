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
        var desired = Math.Abs(dx) >= Math.Abs(dy) ? (dx >= 0 ? 0.0 : 180.0) : (dy >= 0 ? 90.0 : 270.0);
        var delta = (desired - self.HeadingDegrees + 540) % 360 - 180;
        // Допуск учитывает размер настраиваемого шага поворота.
        if (Math.Abs(delta) > _rules.TurnDegrees / 2) return delta > 0 ? PlayerAction.TurnRight : PlayerAction.TurnLeft;
        return observation.Elapsed % _moveEveryTicks == 0 ? PlayerAction.Move : PlayerAction.Fire;
    }
    private static double DistanceSquared(Cell a, Cell b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
}
