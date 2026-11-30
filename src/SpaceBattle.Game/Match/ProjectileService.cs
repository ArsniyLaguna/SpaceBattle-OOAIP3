namespace SpaceBattle.Game.Match;

/// <summary>Продвигает торпеды и проверяет всю траекторию, включая препятствия.</summary>
internal sealed class ProjectileService(MatchWorld world, IDamageService damage)
{
    private sealed class Torpedo(MatchShip owner)
    {
        public MatchShip Owner { get; } = owner;
        public double HeadingDegrees { get; } = owner.HeadingDegrees;
        public Cell Position { get; set; } = owner.Position;
    }
    private readonly List<Torpedo> _torpedoes = [];
    public int TorpedoCount => _torpedoes.Count;
    public void Fire(MatchShip ship)
    {
        if (ship.Fire()) { _torpedoes.Add(new Torpedo(ship)); world.Log("fire", ship); }
    }
    public void Advance()
    {
        foreach (var torpedo in _torpedoes.ToArray())
        {
            var start = torpedo.Position;
            var end = start.Step(torpedo.HeadingDegrees, world.Rules.TorpedoSpeed);
            var boundary = world.BoundaryFraction(start, end);
            var target = world.Ships.Values.Where(ship => ship != torpedo.Owner)
                .Select(ship => (Ship: ship, Hit: Geometry.HitFraction(start, end, ship.Position, world.Rules.ShipRadius)))
                .Where(x => x.Hit.HasValue).OrderBy(x => x.Hit).FirstOrDefault();
            var obstacle = world.Obstacles.Select(p => Geometry.HitFraction(start, end, p, world.Rules.ObstacleRadius))
                .Where(t => t.HasValue).Min();
            if (boundary.HasValue && (!target.Hit.HasValue || boundary <= target.Hit)) { _torpedoes.Remove(torpedo); continue; }
            if (obstacle.HasValue && (!target.Hit.HasValue || obstacle <= target.Hit)) { _torpedoes.Remove(torpedo); continue; }
            if (target.Hit.HasValue)
            {
                // Объект за границей карты недостижим для торпеды.
                if (!world.Boundary(target.Ship.Position) && target.Ship.Team != torpedo.Owner.Team)
                    damage.Apply(target.Ship, world.Rules.TorpedoDamage, torpedo.Owner);
                _torpedoes.Remove(torpedo);
                continue;
            }
            torpedo.Position = end;
            if (world.Boundary(end)) _torpedoes.Remove(torpedo);
        }
    }
}
