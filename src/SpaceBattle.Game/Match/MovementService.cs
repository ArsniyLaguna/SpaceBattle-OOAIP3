namespace SpaceBattle.Game.Match;

internal interface IProjectileContacts
{
    bool SurvivesCrossing(MatchShip ship, Cell end, double? blockedAt);
}

/// <summary>Проверяет траекторию и изменяет положение корабля.</summary>
internal sealed class MovementService(MatchWorld world, IDamageService damageService, IProjectileContacts projectiles)
{
    private enum BlockKind { Wall, Obstacle, Ship }

    private sealed record Block(double? Fraction, BlockKind Kind, MatchShip? Ship = null);

    public void Move(MatchShip ship)
    {
        var start = ship.Position;
        var velocity = Cell.Velocity(ship.HeadingDegrees, world.Rules.ShipSpeed);
        var next = start.Add(velocity);
        if (next == start) { ship.Reject("no-displacement"); return; }
        if (!world.Rules.HasFuelForMove(ship.Fuel)) { ship.Reject("no-fuel"); return; }

        var block = FirstBlock(ship, next);
        if (!projectiles.SurvivesCrossing(ship, next, block?.Fraction)) return;

        // Топливо проверено до контактов. После несмертельного попадания его запас прежний.
        switch (block)
        {
            case { Kind: BlockKind.Wall }:
                ship.Reject("wall");
                break;
            case { Kind: BlockKind.Obstacle }:
                ship.SpendFuel();
                damageService.Apply(ship, world.Rules.MaxHull, null);
                break;
            case { Ship: { } ally } when ally.Team == ship.Team:
                ship.Reject("ally");
                break;
            case { Ship: { } opponent }:
                Collide(ship, opponent);
                break;
            default:
                ship.TryMove(velocity);
                world.Log("move", ship);
                break;
        }
    }

    private Block? FirstBlock(MatchShip ship, Cell end)
    {
        var start = ship.Position;
        var radius = world.Rules.ShipRadius;
        var wall = world.Map.Outside(end) ? world.Map.BoundaryFraction(start, end) : null;
        var obstacle = world.Map.FirstObstacle(start, end, radius);
        var ships = world.Ships.Where(other => other != ship)
            .Select(other => new Block(Geometry.HitFraction(start, end, other.Position, 2 * radius,
                allowSeparation: true), BlockKind.Ship, other));

        // OrderBy сохраняет порядок равных контактов: стена, препятствие, корабль.
        Block[] blocks = [new(wall, BlockKind.Wall), new(obstacle, BlockKind.Obstacle), .. ships];
        return blocks.Where(block => block.Fraction.HasValue).OrderBy(block => block.Fraction).FirstOrDefault();
    }

    private void Collide(MatchShip ship, MatchShip other)
    {
        ship.SpendFuel();
        var damage = world.Rules.CollisionDamage ?? world.Rules.MaxHull;
        damageService.Apply(ship, damage, other);
        damageService.Apply(other, damage, ship);
    }
}
