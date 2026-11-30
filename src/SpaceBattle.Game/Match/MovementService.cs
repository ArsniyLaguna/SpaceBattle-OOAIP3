namespace SpaceBattle.Game.Match;

/// <summary>Проверяет доступность перемещения и изменяет положение корабля.</summary>
internal sealed class MovementService(MatchWorld world, IDamageService damageService)
{
    public void Move(MatchShip ship)
    {
        var next = ship.Position.Step(ship.Direction);
        if (world.Outside(next) || world.ObstacleAt(next)) return;
        var other = world.Ships.Values.FirstOrDefault(other => other != ship && other.Position == next);
        if (other is not null) { Collide(ship, other); return; }
        if (!ship.SpendFuel()) return;
        ship.Position = next;
        world.Log("move", ship);
    }
    private void Collide(MatchShip ship, MatchShip other)
    {
        // Правило для союзных кораблей уточняется; пока перемещение блокируется.
        if (ship.Team == other.Team || !ship.SpendFuel()) return;
        var damage = world.Rules.CollisionDamage ?? world.Rules.MaxHull;
        // Оба получают урон по состоянию в момент столкновения; убийства врагов учитываются как обычно.
        damageService.Apply(ship, damage, other);
        damageService.Apply(other, damage, ship);
    }
}
