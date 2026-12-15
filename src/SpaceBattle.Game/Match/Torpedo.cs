namespace SpaceBattle.Game.Match;

internal sealed class Torpedo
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

    internal Torpedo(MatchWorld world, SavedProjectile state)
    {
        if (world.Map.Outside(state.Position) || !double.IsFinite(state.HeadingDegrees))
            throw new InvalidDataException("Некорректная позиция торпеды.");
        Owner = world.FindShip(state.Owner);
        Position = state.Position;
        HeadingDegrees = state.HeadingDegrees;
        _startingOverlaps = state.Overlaps.Select(world.FindShip).ToHashSet();
    }

    internal SavedProjectile Save() => new(Owner.Player, Position, HeadingDegrees,
        _startingOverlaps.Select(ship => ship.Player).ToArray());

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
