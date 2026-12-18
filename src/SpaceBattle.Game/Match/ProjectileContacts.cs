namespace SpaceBattle.Game.Match;

/// <summary>Проверяет контакты при движении любой стороны, сохраняя порядок попаданий.</summary>
internal sealed class ProjectileContacts(MatchWorld world, IDamageService damage,
    List<Torpedo> projectiles) : IProjectileContacts
{
    // Контакты ближе чем на миллиардную долю единицы карты считаются одновременными.
    private const double SimultaneousContactDistanceTolerance = 1e-9;

    public bool SurvivesCrossing(MatchShip ship, Cell end, double? blockedAt)
    {
        var radius = world.Rules.ShipRadius;
        var limit = blockedAt ?? double.PositiveInfinity;
        var contacts = projectiles.Where(t => t.Owner != ship && t.CanHit(ship, t.Position, radius))
            .Select(t => (Shot: t, Hit: Geometry.HitFraction(ship.Position, end, t.Position, radius)))
            .Where(c => c.Hit < limit)
            .OrderBy(c => c.Hit).ToArray();

        foreach (var contact in contacts)
        {
            projectiles.Remove(contact.Shot);
            var owner = contact.Shot.Owner;
            if (owner.Team != ship.Team && damage.Apply(ship, world.Rules.TorpedoDamage, owner)) return false;
        }
        return true;
    }

    public bool StopsOnPath(Torpedo torpedo, Cell end)
    {
        var start = torpedo.Position;
        var boundary = world.Map.BoundaryFraction(start, end);
        var targets = world.Ships.Where(ship => ship != torpedo.Owner && torpedo.CanHit(ship, start, world.Rules.ShipRadius))
            .Select(ship => (Ship: ship, Hit: Geometry.HitFraction(start, end, ship.Position, world.Rules.ShipRadius)))
            .Where(x => x.Hit.HasValue).OrderBy(x => x.Hit).ToArray();
        var firstHit = targets.Length > 0 ? targets[0].Hit : null;
        var obstacle = world.Map.FirstObstacle(start, end, 0);
        if (boundary.HasValue && (!firstHit.HasValue || boundary <= firstHit)) return true;
        if (obstacle.HasValue && (!firstHit.HasValue || obstacle <= firstHit)) return true;
        if (firstHit.HasValue)
        {
            // Набор попаданий фиксируется до возрождений, чтобы все корабли на одном
            // расстоянии получили урон. Для сравнения долей учитываем длину отрезка.
            foreach (var target in targets.Where(target =>
                Math.Abs(target.Hit!.Value - firstHit.Value) * world.Rules.TorpedoSpeed <= SimultaneousContactDistanceTolerance))
            {
                if (target.Ship.Team != torpedo.Owner.Team)
                    damage.Apply(target.Ship, world.Rules.TorpedoDamage, torpedo.Owner);
            }
            return true;
        }
        return world.Map.Boundary(end);
    }
}
