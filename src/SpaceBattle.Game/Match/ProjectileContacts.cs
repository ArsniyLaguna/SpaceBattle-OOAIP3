namespace SpaceBattle.Game.Match;

/// <summary>Проверяет контакты при движении любой стороны, сохраняя порядок попаданий.</summary>
internal sealed class ProjectileContacts(MatchWorld world, IDamageService damage,
    List<Torpedo> projectiles) : IProjectileContacts
{
    // Контакты ближе чем на миллиардную долю единицы карты считаются одновременными.
    private const double SimultaneousContactDistanceTolerance = 1e-9;

    private bool Hit(MatchShip target, MatchShip owner) =>
        !target.IsRespawning(world.Elapsed) && damage.Apply(target, world.Rules.TorpedoDamage, owner);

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
            if (owner.Team != ship.Team && Hit(ship, owner)) return false;
        }
        return true;
    }

    public bool StopsOnPath(Torpedo torpedo, Cell end)
    {
        var start = torpedo.Position;
        var boundary = world.Map.ExitFraction(start, end);
        var targets = world.Ships.Where(ship => ship != torpedo.Owner && torpedo.CanHit(ship, start, world.Rules.ShipRadius))
            .Select(ship => (Ship: ship, Hit: Geometry.HitFraction(start, end, ship.Position, world.Rules.ShipRadius)))
            .Where(x => x.Hit.HasValue).OrderBy(x => x.Hit).ToArray();
        var firstHit = targets.FirstOrDefault().Hit;
        var obstacle = world.Map.FirstObstacle(start, end, 0);
        var limit = firstHit ?? double.PositiveInfinity;
        if (boundary <= limit || obstacle <= limit) return true;
        // Первый контакт учитывает и союзников. Урон получают только противники
        // из заранее зафиксированной группы одновременных попаданий.
        var enemiesHit = targets.Where(target => target.Ship.Team != torpedo.Owner.Team &&
            Math.Abs(target.Hit!.Value - limit) * world.Rules.TorpedoStep() <= SimultaneousContactDistanceTolerance);
        foreach (var target in enemiesHit)
            Hit(target.Ship, torpedo.Owner);

        return firstHit.HasValue;
    }
}
