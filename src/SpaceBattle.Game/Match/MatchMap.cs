namespace SpaceBattle.Game.Match;

internal sealed class MatchMap
{
    private readonly MatchRules _rules;
    public IReadOnlyList<Cell> Obstacles { get; }

    public MatchMap(MatchRules rules, IEnumerable<Cell> obstacles)
    {
        _rules = rules;
        Obstacles = obstacles.Distinct().ToList().AsReadOnly();
        Guard.Argument(!Obstacles.Any(Outside), "Препятствие за границей карты.");
    }

    public double? FirstObstacle(Cell start, Cell end, double radius) =>
        Obstacles.Select(p => Geometry.HitFraction(start, end, p, radius + _rules.ObstacleRadius)).Min();

    public bool Outside(Cell p) => p.IsOutside(_rules.Width, _rules.Height);
    public bool Boundary(Cell p) => !InsideAxis(p.X, _rules.Width) || !InsideAxis(p.Y, _rules.Height);

    private static bool InsideAxis(double coordinate, int size) => coordinate > 0 && coordinate < size - 1;
    /// <summary>Доля пути до первого касания границы, либо null, если её нет.</summary>
    public double? BoundaryFraction(Cell from, Cell to) =>
        new[] { AxisContact(from.X, to.X, _rules.Width - 1), AxisContact(from.Y, to.Y, _rules.Height - 1) }.Min();

    private static double? AxisContact(double from, double to, double maximum)
    {
        var displacement = to - from;
        // Изнутри карты выход соответствует большей из двух долей до краёв.
        // При нулевом смещении обе границы дают бесконечность или NaN.
        return Geometry.OnSegment(Math.Max(-from / displacement, (maximum - from) / displacement));
    }
}
