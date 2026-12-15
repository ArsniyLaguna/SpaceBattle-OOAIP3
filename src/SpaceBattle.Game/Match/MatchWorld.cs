namespace SpaceBattle.Game.Match;

/// <summary>Состояние одного матча.</summary>
internal sealed class MatchWorld
{
    public MatchMap Map { get; }
    private readonly List<GameEvent> _events = [];
    public MatchWorld(MatchRules rules, IEnumerable<Cell> obstacles)
    {
        Rules = rules;
        Map = new MatchMap(rules, obstacles);
    }
    public MatchRules Rules { get; }
    private readonly Dictionary<string, MatchShip> _ships = new(StringComparer.Ordinal);
    public IEnumerable<MatchShip> Ships => _ships.Values;
    public MatchShip FindShip(string player) => _ships[player];

    public int ScoreA { get; private set; }
    public int ScoreB { get; private set; }
    public int Elapsed { get; private set; }
    internal void Restore(MatchSnapshot state)
    {
        if (state.Elapsed < 0 || state.Elapsed > Rules.Duration || state.ScoreA < 0 || state.ScoreB < 0 ||
            state.Players.Length != _ships.Count) throw new InvalidDataException("Некорректное состояние матча.");
        foreach (var player in state.Players) FindShip(player.Player).Restore(player);
        Elapsed = state.Elapsed;
        ScoreA = state.ScoreA;
        ScoreB = state.ScoreB;
    }

    public void AdvanceTime() => Elapsed++;

    public void AwardOpponentOf(MatchShip victim)
    {
        if (victim.Team == 0) ScoreB = checked(ScoreB + Rules.ScorePerDeath);
        else ScoreA = checked(ScoreA + Rules.ScorePerDeath);
    }

    public void AddShip(string player, int team, Cell spawn)
    {
        static double DistanceSquared(Cell a, Cell b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
        var obstacleDistance = Rules.ShipRadius + Rules.ObstacleRadius;
        if (Map.Obstacles.Any(obstacle => DistanceSquared(obstacle, spawn) <= obstacleDistance * obstacleDistance))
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
