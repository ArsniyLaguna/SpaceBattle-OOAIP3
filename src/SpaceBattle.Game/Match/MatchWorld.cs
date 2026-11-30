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
    public Dictionary<string, MatchShip> Ships { get; } = new(StringComparer.Ordinal);
    public int[] Scores { get; } = new int[2];
    public int Elapsed { get; set; }
    public bool Outside(Cell p) => p.X < 0 || p.Y < 0 || p.X >= Rules.Width || p.Y >= Rules.Height;
    public bool ObstacleAt(Cell p) => _obstacles.Contains(p);
    public bool Boundary(Cell p) => Outside(p) || p.X == 0 || p.Y == 0 || p.X == Rules.Width - 1 || p.Y == Rules.Height - 1;
    public void AddShip(string player, int team, Cell spawn)
    {
        if (ObstacleAt(spawn)) throw new ArgumentException("Препятствие расположено на месте появления.");
        Ships.Add(player, new MatchShip(player, team, spawn, Rules));
    }
    public void Log(string kind, MatchShip? ship, Cell at) => _events.Add(new GameEvent(Elapsed, kind, ship?.Player, at));
    public void Log(string kind, MatchShip ship) => Log(kind, ship, ship.Position);
    public void ClearEvents() => _events.Clear();
    public IReadOnlyList<GameEvent> Events() => _events.ToArray();
}
