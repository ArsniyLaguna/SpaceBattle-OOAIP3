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
        var canMove = _rules.HasFuelForMove(self.Fuel);
        var canFire = _rules.HasAmmoForShot(self.Ammo);
        if ((!canMove || !canFire) && MatchRules.CourierAvailable(self.DeliveryAt, self.SupplyReadyAt, observation.Elapsed))
            return PlayerAction.RequestSupply;

        var target = observation.Players.Where(p => p.Team != self.Team)
            .MinBy(p => DistanceSquared(p.Position, self.Position))!;
        var dx = target.Position.X - self.Position.X;
        var dy = target.Position.Y - self.Position.Y;
        var desired = Math.Atan2(dy, dx) * 180 / Math.PI;
        var delta = Math.IEEERemainder(desired - self.HeadingDegrees, 360);
        var step = Math.IEEERemainder(_rules.TurnDegrees, 360);
        var forward = self.Position.Step(self.HeadingDegrees, _rules.ShipSpeed);
        bool Clear(Cell end) => end.IsOnMap(_rules.Width, _rules.Height) &&
            !observation.Obstacles.Any(point =>
                Geometry.HitFraction(self.Position, end, point, _rules.ShipRadius + _rules.ObstacleRadius).HasValue);

        if (target.Position != self.Position && step != 0 && Math.Abs(delta) > Math.Abs(step) / 2)
        {
            var (turn, offset) = delta * step > 0
                ? (PlayerAction.TurnRight, step)
                : (PlayerAction.TurnLeft, -step);
            var heading = self.HeadingDegrees + offset;
            // Если после поворота путь перекрыт, сначала обходим препятствие.
            if (canMove && !Clear(self.Position.Step(heading, _rules.ShipSpeed)) && Clear(forward))
                return PlayerAction.Move;
            return turn;
        }
        if (!Clear(forward))
            return Clear(self.Position.Step(self.HeadingDegrees + step, _rules.ShipSpeed))
                ? PlayerAction.TurnRight : PlayerAction.TurnLeft;

        var inFlight = observation.Torpedoes.Any(t => t.Owner == player);
        if (canMove && (!canFire || inFlight || observation.Elapsed % _moveEveryTicks == 0))
            return PlayerAction.Move;
        return canFire ? PlayerAction.Fire : PlayerAction.TurnRight;
    }

    private static double DistanceSquared(Cell a, Cell b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
}
