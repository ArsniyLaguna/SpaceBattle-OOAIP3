namespace SpaceBattle.Game.Match;

/// <summary>Продвигает торпеды и проверяет всю траекторию, включая препятствия.</summary>
internal sealed class ProjectileService(MatchWorld world, IDamageService damage)
{
    // Контакты ближе чем на миллиардную долю единицы карты считаются одновременными.
    private const double SimultaneousContactDistanceTolerance = 1e-9;

    private sealed class Torpedo
    {
        private readonly HashSet<MatchShip> _startingOverlaps;

        public Torpedo(MatchShip owner, IEnumerable<MatchShip> ships, double radius)
        {
            Owner = owner;
            HeadingDegrees = owner.HeadingDegrees;
            Position = owner.Position;
            var radiusSquared = radius * radius;
            _startingOverlaps = ships.Where(ship => ship != owner && DistanceSquared(Position, ship.Position) <= radiusSquared).ToHashSet();
        }

        public MatchShip Owner { get; }
        public double HeadingDegrees { get; }
        public Cell Position { get; set; }

        /// <summary>Торпеда сначала покидает корабли, внутри которых она появилась.</summary>
        public bool CanHit(MatchShip ship, Cell start, double radius)
        {
            if (!_startingOverlaps.Contains(ship)) return true;
            if (DistanceSquared(start, ship.Position) <= radius * radius) return false;
            _startingOverlaps.Remove(ship);
            return true;
        }

        private static double DistanceSquared(Cell a, Cell b) =>
            (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
    }

    private readonly List<Torpedo> _torpedoes = [];
    public int TorpedoCount => _torpedoes.Count;
    public IReadOnlyList<TorpedoState> Snapshot() =>
        _torpedoes.Select(torpedo => new TorpedoState(torpedo.Owner.Player, torpedo.Position, torpedo.HeadingDegrees)).ToList().AsReadOnly();
    public void Fire(MatchShip ship)
    {
        if (ship.Fire())
        {
            _torpedoes.Add(new Torpedo(ship, world.Ships.Values, world.Rules.ShipRadius));
            world.Log("fire", ship);
        }
    }
    public void Advance()
    {
        foreach (var torpedo in _torpedoes.ToArray())
        {
            var start = torpedo.Position;
            var end = start.Step(torpedo.HeadingDegrees, world.Rules.TorpedoSpeed);
            var boundary = world.BoundaryFraction(start, end);
            var targets = world.Ships.Values.Where(ship => ship != torpedo.Owner && torpedo.CanHit(ship, start, world.Rules.ShipRadius))
                .Select(ship => (Ship: ship, Hit: Geometry.HitFraction(start, end, ship.Position, world.Rules.ShipRadius)))
                .Where(x => x.Hit.HasValue).OrderBy(x => x.Hit).ToArray();
            var firstHit = targets.Length > 0 ? targets[0].Hit : null;
            var obstacle = world.Obstacles.Select(p => Geometry.HitFraction(start, end, p, world.Rules.ObstacleRadius))
                .Where(t => t.HasValue).Min();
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
            if (world.Boundary(end)) _torpedoes.Remove(torpedo);
        }
    }
}
