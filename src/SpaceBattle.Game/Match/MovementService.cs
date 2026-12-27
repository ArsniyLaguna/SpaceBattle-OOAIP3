namespace SpaceBattle.Game.Match;

internal interface IProjectileContacts
{
    bool SurvivesCrossing(MatchShip ship, Cell end, double? blockedAt);
}

/// <summary>Проверяет траекторию и изменяет положение корабля.</summary>
internal sealed class MovementService(MatchWorld world, IDamageService damageService, IProjectileContacts projectiles)
{
    private readonly record struct Contact(double? Fraction, Action Apply);
    private static readonly OrderedChecks<(MatchShip Ship, Cell Next, MatchRules Rules), string> MoveChecks = new(
        (static move => move.Next == move.Ship.Position, "no-displacement"),
        (static move => !move.Rules.HasFuelForMove(move.Ship.Fuel), "no-fuel"));

    public void Move(MatchShip ship)
    {
        var start = ship.Position;
        var velocity = Cell.Velocity(ship.HeadingDegrees, world.Rules.ShipSpeed);
        var next = start.Add(velocity);
        var refusal = MoveChecks.FirstFailure((ship, next, world.Rules));
        if (refusal is not null) { ship.Reject(refusal); return; }

        var contact = FirstContact(ship, next, velocity);
        if (projectiles.SurvivesCrossing(ship, next, contact.Fraction)) contact.Apply();
    }

    private Contact FirstContact(MatchShip ship, Cell end, Cell velocity)
    {
        var start = ship.Position;
        var radius = world.Rules.ShipRadius;
        var wall = world.Map.Outside(end) ? world.Map.BoundaryFraction(start, end) : null;
        var obstacle = world.Map.FirstObstacle(start, end, radius);
        var nearest = world.Ships.Where(other => other != ship)
            .Select(other => (Ship: other, Hit: Geometry.HitFraction(start, end, other.Position,
                2 * radius, allowSeparation: true)))
            .Where(other => other.Hit.HasValue).OrderBy(other => other.Hit).FirstOrDefault();

        // При равенстве расстояний остаётся первый контакт. До выбора мир не меняется.
        Contact[] contacts =
        [
            new(wall, () => ship.Reject("wall")),
            new(obstacle, () => HitObstacle(ship)),
            new(nearest.Hit, () => Collide(ship, nearest.Ship))
        ];
        return contacts.Where(c => c.Fraction.HasValue)
            .DefaultIfEmpty(new(null, () => Advance(ship, velocity))).MinBy(c => c.Fraction);
    }

    private void Advance(MatchShip ship, Cell velocity)
    {
        ship.Move(velocity);
        world.Log("move", ship);
    }

    private void HitObstacle(MatchShip ship)
    {
        ship.SpendFuel();
        damageService.Apply(ship, world.Rules.MaxHull, null);
    }

    private void Collide(MatchShip ship, MatchShip other)
    {
        if (other.Team == ship.Team) { ship.Reject("ally"); return; }
        ship.SpendFuel();
        var damage = world.Rules.CollisionDamage ?? world.Rules.MaxHull;
        damageService.Apply(ship, damage, other);
        damageService.Apply(other, damage, ship);
    }
}
