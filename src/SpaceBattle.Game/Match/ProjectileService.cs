namespace SpaceBattle.Game.Match;

/// <summary>Создаёт и продвигает торпеды, разрешая их попадания.</summary>
internal sealed class ProjectileService(MatchWorld world, IDamageService damage)
{
    private sealed class Torpedo(MatchShip owner)
    {
        public MatchShip Owner { get; } = owner;
        public Direction Direction { get; } = owner.Direction;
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
            torpedo.Position = torpedo.Position.Step(torpedo.Direction);
            if (world.Boundary(torpedo.Position) || world.ObstacleAt(torpedo.Position)) { _torpedoes.Remove(torpedo); continue; }
            var target = world.Ships.Values.FirstOrDefault(ship => ship.Position == torpedo.Position);
            if (target is null) continue;
            _torpedoes.Remove(torpedo);
            if (target.Team != torpedo.Owner.Team) damage.Apply(target, world.Rules.TorpedoDamage, torpedo.Owner);
        }
    }
}
