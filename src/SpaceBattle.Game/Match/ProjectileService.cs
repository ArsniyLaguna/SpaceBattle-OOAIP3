namespace SpaceBattle.Game.Match;

/// <summary>Продвигает торпеды и проверяет всю траекторию, включая препятствия.</summary>
internal sealed class ProjectileService
{
    private readonly List<Torpedo> _torpedoes = [];
    private readonly MatchWorld _world;
    internal ProjectileContacts Contacts { get; }

    public ProjectileService(MatchWorld world, IDamageService damage)
    {
        _world = world;
        Contacts = new ProjectileContacts(world, damage, _torpedoes);
    }

    internal SavedProjectile[] Save() => _torpedoes.Select(t => t.Save()).ToArray();
    internal void Restore(IEnumerable<SavedProjectile> shots) =>
        _torpedoes.AddRange(shots.Select(shot => new Torpedo(_world, shot)));

    public int TorpedoCount => _torpedoes.Count;
    public IReadOnlyList<TorpedoState> Snapshot() =>
        _torpedoes.Select(torpedo => new TorpedoState(torpedo.Owner.Player, torpedo.Position, torpedo.HeadingDegrees)).ToList().AsReadOnly();
    public void Fire(MatchShip ship)
    {
        if (!ship.Fire()) return;
        if (!_world.Map.Boundary(ship.Position))
            _torpedoes.Add(new Torpedo(ship, _world.Ships, _world.Rules.ShipRadius));
        _world.Log("fire", ship);
    }
    public void Advance() => _torpedoes.RemoveAll(AdvanceOne);

    private bool AdvanceOne(Torpedo torpedo)
    {
        var end = torpedo.Position.Step(torpedo.HeadingDegrees, _world.Rules.TorpedoSpeed);
        var stopped = Contacts.StopsOnPath(torpedo, end);
        torpedo.Position = end;
        return stopped;
    }
}
