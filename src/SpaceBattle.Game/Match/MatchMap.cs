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
    public double? BoundaryFraction(Cell from, Cell to)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        double? result = null;
        void Consider(double fraction)
        {
            if (fraction >= 0 && fraction <= 1 && (!result.HasValue || fraction < result)) result = fraction;
        }
        if (dx < 0 && to.X <= 0) Consider(-from.X / dx);
        if (dx > 0 && to.X >= _rules.Width - 1) Consider((_rules.Width - 1 - from.X) / dx);
        if (dy < 0 && to.Y <= 0) Consider(-from.Y / dy);
        if (dy > 0 && to.Y >= _rules.Height - 1) Consider((_rules.Height - 1 - from.Y) / dy);
        return result;
    }
}
