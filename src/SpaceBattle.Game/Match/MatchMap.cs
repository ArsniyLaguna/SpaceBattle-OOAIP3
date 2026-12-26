namespace SpaceBattle.Game.Match;

internal sealed class MatchMap
{
    private readonly MatchRules _rules;
    public IReadOnlyList<Cell> Obstacles { get; }

    public MatchMap(MatchRules rules, IEnumerable<Cell> obstacles)
    {
        _rules = rules;
        Obstacles = obstacles.Distinct().ToList().AsReadOnly();
        if (Obstacles.Any(Outside)) throw new ArgumentException("Препятствие за границей карты.");
    }

    public double? FirstObstacle(Cell start, Cell end, double radius) =>
        Obstacles.Select(p => Geometry.HitFraction(start, end, p, radius + _rules.ObstacleRadius)).Min();

    public bool Outside(Cell p) => p.IsOutside(_rules.Width, _rules.Height);
    public bool Boundary(Cell p) => Outside(p) || p.X <= 0 || p.Y <= 0 || p.X >= _rules.Width - 1 || p.Y >= _rules.Height - 1;
    /// <summary>Доля пути до первого касания границы, либо null, если её нет.</summary>
    public double? BoundaryFraction(Cell from, Cell to) =>
        new[] { AxisContact(from.X, to.X, _rules.Width - 1), AxisContact(from.Y, to.Y, _rules.Height - 1) }.Min();

    private static double? AxisContact(double from, double to, double maximum)
    {
        var displacement = to - from;
        if (displacement == 0) return null;
        var edge = displacement < 0 ? 0 : maximum;
        var fraction = (edge - from) / displacement;
        return fraction is >= 0 and <= 1 ? fraction : null;
    }
}
