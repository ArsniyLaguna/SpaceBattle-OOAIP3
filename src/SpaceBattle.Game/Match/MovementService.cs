namespace SpaceBattle.Game.Match;

/// <summary>Проверяет траекторию и изменяет положение корабля.</summary>
internal sealed class MovementService(MatchWorld world, IDamageService damageService)
{
    public void Move(MatchShip ship)
    {
        var start = ship.Position;
        var velocity = Cell.Velocity(ship.HeadingDegrees, world.Rules.ShipSpeed);
        var next = start.Add(velocity);
        var boundaryHit = world.Outside(next) ? world.BoundaryFraction(start, next) : null;
        var obstacleHit = world.Obstacles.Select(p => Geometry.HitFraction(start, next, p, world.Rules.ShipRadius + world.Rules.ObstacleRadius))
            .Where(t => t.HasValue).Min();
        var impact = world.Ships.Where(other => other != ship)
            .Select(other => (Ship: other, Hit: Geometry.HitFraction(start, next, other.Position, 2 * world.Rules.ShipRadius)))
            .Where(x => x.Hit.HasValue).OrderBy(x => x.Hit).FirstOrDefault();
        if (boundaryHit.HasValue && (!impact.Hit.HasValue || boundaryHit <= impact.Hit) &&
            (!obstacleHit.HasValue || boundaryHit <= obstacleHit)) return;
        if (obstacleHit.HasValue && (!impact.Hit.HasValue || obstacleHit <= impact.Hit))
        {
            if (ship.SpendFuel()) damageService.Apply(ship, world.Rules.MaxHull, null);
            return;
        }
        if (impact.Hit.HasValue) { Collide(ship, impact.Ship); return; }
        if (!ship.TryMove(velocity)) return;
        world.Log("move", ship);
    }
    private void Collide(MatchShip ship, MatchShip other)
    {
        if (ship.Team == other.Team || !ship.SpendFuel()) return;
        var damage = world.Rules.CollisionDamage ?? world.Rules.MaxHull;
        damageService.Apply(ship, damage, other);
        damageService.Apply(other, damage, ship);
    }
}
