namespace SpaceBattle.Game.Match;

/// <summary>Продвигает торпеды и проверяет всю траекторию, включая препятствия.</summary>
internal sealed class ProjectileService(MatchWorld world, IDamageService damage) : IProjectileContacts
{
    // Контакты ближе чем на миллиардную долю единицы карты считаются одновременными.
    private const double SimultaneousContactDistanceTolerance = 1e-9;

    private readonly List<Torpedo> _torpedoes = [];
    public int TorpedoCount => _torpedoes.Count;
    public IReadOnlyList<TorpedoState> Snapshot() =>
        _torpedoes.Select(torpedo => new TorpedoState(torpedo.Owner.Player, torpedo.Position, torpedo.HeadingDegrees)).ToList().AsReadOnly();
    public void Fire(MatchShip ship)
    {
        if (ship.Fire())
        {
            if (!world.Map.Boundary(ship.Position))
                _torpedoes.Add(new Torpedo(ship, world.Ships, world.Rules.ShipRadius));
            world.Log("fire", ship);
        }
    }
    public bool SurvivesCrossing(MatchShip ship, Cell end, double? blockedAt)
    {
        var radius = world.Rules.ShipRadius;
        var contacts = _torpedoes.Where(t => t.Owner != ship && t.CanHit(ship, t.Position, radius))
            .Select(t => (Shot: t, Hit: Geometry.HitFraction(ship.Position, end, t.Position, radius)))
            .Where(c => c.Hit.HasValue && (!blockedAt.HasValue || c.Hit < blockedAt))
            .OrderBy(c => c.Hit).ToArray();

        foreach (var contact in contacts)
        {
            _torpedoes.Remove(contact.Shot);
            if (contact.Shot.Owner.Team == ship.Team) continue;
            if (damage.Apply(ship, world.Rules.TorpedoDamage, contact.Shot.Owner)) return false;
        }
        return true;
    }

    public void Advance()
    {
        foreach (var torpedo in _torpedoes.ToArray())
        {
            var start = torpedo.Position;
            var end = start.Step(torpedo.HeadingDegrees, world.Rules.TorpedoSpeed);
            var boundary = world.Map.BoundaryFraction(start, end);
            var targets = world.Ships.Where(ship => ship != torpedo.Owner && torpedo.CanHit(ship, start, world.Rules.ShipRadius))
                .Select(ship => (Ship: ship, Hit: Geometry.HitFraction(start, end, ship.Position, world.Rules.ShipRadius)))
                .Where(x => x.Hit.HasValue).OrderBy(x => x.Hit).ToArray();
            var firstHit = targets.Length > 0 ? targets[0].Hit : null;
            var obstacle = world.Map.FirstObstacle(start, end, 0);
            if (boundary.HasValue && (!firstHit.HasValue || boundary <= firstHit)) { _torpedoes.Remove(torpedo); continue; }
            if (obstacle.HasValue && (!firstHit.HasValue || obstacle <= firstHit)) { _torpedoes.Remove(torpedo); continue; }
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
                _torpedoes.Remove(torpedo);
                continue;
            }
            torpedo.Position = end;
            if (world.Map.Boundary(end)) _torpedoes.Remove(torpedo);
        }
    }
}
