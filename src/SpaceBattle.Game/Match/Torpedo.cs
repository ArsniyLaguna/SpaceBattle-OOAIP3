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
