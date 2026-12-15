namespace SpaceBattle.Game.Match;

internal interface IProjectileContacts
{
    bool SurvivesCrossing(MatchShip ship, Cell end, double? blockedAt);
}

/// <summary>Проверяет траекторию и изменяет положение корабля.</summary>
internal sealed class MovementService(MatchWorld world, IDamageService damageService, IProjectileContacts projectiles)
{
    public void Move(MatchShip ship)
    {
        var start = ship.Position;
        var velocity = Cell.Velocity(ship.HeadingDegrees, world.Rules.ShipSpeed);
        var next = start.Add(velocity);
        if (next == start) { ship.Reject("no-displacement"); return; }
        if (!world.Rules.HasFuelForMove(ship.Fuel)) { ship.Reject("no-fuel"); return; }
        var boundaryHit = world.Map.Outside(next) ? world.Map.BoundaryFraction(start, next) : null;
        var obstacleHit = world.Map.FirstObstacle(start, next, world.Rules.ShipRadius);
        var impact = world.Ships.Where(other => other != ship)
            .Select(other => (Ship: other, Hit: Geometry.HitFraction(start, next, other.Position, 2 * world.Rules.ShipRadius, allowSeparation: true)))
            .Where(x => x.Hit.HasValue).OrderBy(x => x.Hit).FirstOrDefault();
        if (boundaryHit.HasValue && (!impact.Hit.HasValue || boundaryHit <= impact.Hit) &&
            (!obstacleHit.HasValue || boundaryHit <= obstacleHit)) { ship.Reject("wall"); return; }
        var hitsObstacle = obstacleHit.HasValue && (!impact.Hit.HasValue || obstacleHit <= impact.Hit);
        if (!hitsObstacle && impact.Hit.HasValue && impact.Ship.Team == ship.Team) { ship.Reject("ally"); return; }
        if (!projectiles.SurvivesCrossing(ship, next, hitsObstacle ? obstacleHit : impact.Hit)) return;
        if (hitsObstacle)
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
        if (!ship.SpendFuel()) return;
        var damage = world.Rules.CollisionDamage ?? world.Rules.MaxHull;
        damageService.Apply(ship, damage, other);
        damageService.Apply(other, damage, ship);
    }
}
