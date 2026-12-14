namespace SpaceBattle.Game.Match;

/// <summary>Состояние и геометрия одной игры; не выбирает порядок выполнения такта.</summary>
internal sealed class MatchWorld
{
    private readonly HashSet<Cell> _obstacles;
    private readonly List<GameEvent> _events = [];
    public MatchWorld(MatchRules rules, IEnumerable<Cell> obstacles)
    {
        Rules = rules;
        _obstacles = obstacles.ToHashSet();
        if (_obstacles.Any(Outside)) throw new ArgumentException("Препятствие за границей карты.");
    }
    public MatchRules Rules { get; }
    private readonly Dictionary<string, MatchShip> _ships = new(StringComparer.Ordinal);
    public IEnumerable<MatchShip> Ships => _ships.Values;
    public MatchShip FindShip(string player) => _ships[player];

    public int ScoreA { get; private set; }
    public int ScoreB { get; private set; }
    public int Elapsed { get; private set; }
    public void AdvanceTime() => Elapsed++;

    public void AwardOpponentOf(MatchShip victim)
    {
        if (victim.Team == 0) ScoreB += Rules.ScorePerDeath;
        else ScoreA += Rules.ScorePerDeath;
    }

    public bool Outside(Cell p) => p.X < 0 || p.Y < 0 || p.X > Rules.Width - 1 || p.Y > Rules.Height - 1;
    public IEnumerable<Cell> Obstacles => _obstacles;
    public bool Boundary(Cell p) => Outside(p) || p.X <= 0 || p.Y <= 0 || p.X >= Rules.Width - 1 || p.Y >= Rules.Height - 1;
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
        if (dx > 0 && to.X >= Rules.Width - 1) Consider((Rules.Width - 1 - from.X) / dx);
        if (dy < 0 && to.Y <= 0) Consider(-from.Y / dy);
        if (dy > 0 && to.Y >= Rules.Height - 1) Consider((Rules.Height - 1 - from.Y) / dy);
        return result;
    }
    public void AddShip(string player, int team, Cell spawn)
    {
        static double DistanceSquared(Cell a, Cell b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
        var obstacleDistance = Rules.ShipRadius + Rules.ObstacleRadius;
        if (_obstacles.Any(obstacle => DistanceSquared(obstacle, spawn) <= obstacleDistance * obstacleDistance))
            throw new ArgumentException("Препятствие пересекает место появления корабля.");
        var shipDistance = 2 * Rules.ShipRadius;
        if (Ships.Any(ship => DistanceSquared(ship.Position, spawn) <= shipDistance * shipDistance))
            throw new ArgumentException("Начальные позиции кораблей пересекаются.");
        _ships.Add(player, new MatchShip(player, team, spawn, Rules));
    }
    public void Log(string kind, MatchShip? ship, Cell at) => _events.Add(new GameEvent(Elapsed, kind, ship?.Player, at));
    public void Log(string kind, MatchShip ship) => Log(kind, ship, ship.Position);
    public void ClearEvents() => _events.Clear();
    public IReadOnlyList<GameEvent> Events() => _events.ToArray();
}
