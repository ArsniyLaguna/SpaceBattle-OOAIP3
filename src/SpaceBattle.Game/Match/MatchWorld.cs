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

    private readonly int[] _scores = new int[2];
    public int ScoreA => _scores[0];
    public int ScoreB => _scores[1];
    public MeteorImpact? LastMeteor { get; set; }
    public int Elapsed { get; private set; }
    // Торпеды наносят урон до TickClock, метеориты — после. Номер такта у них общий.
    public int CurrentTick { get; private set; }
    internal void Restore(MatchSnapshot state)
    {
        Guard.Data(state is { Elapsed: >= 0, ScoreA: >= 0, ScoreB: >= 0 } &&
            state.Elapsed <= Rules.Ticks(Rules.Duration) && state.Players.Length == _ships.Count, "Некорректное состояние матча.");
        foreach (var player in state.Players)
        {
            Guard.Data(player.RespawnUntil >= 0 && player.RespawnUntil <= state.Elapsed + Rules.Ticks(MatchRules.RespawnSeconds),
                "Некорректный срок защиты после возрождения.");
            FindShip(player.Player).Restore(player);
        }
        Elapsed = state.Elapsed;
        LastMeteor = state.LastMeteor;
        _scores[0] = state.ScoreA;
        _scores[1] = state.ScoreB;
    }

    public void BeginTick()
    {
        CurrentTick = Elapsed + 1;
        _events.Clear();
    }

    public void AdvanceTime() => Elapsed = CurrentTick;

    public void AwardOpponentOf(MatchShip victim)
    {
        var opponent = 1 - victim.Team;
        _scores[opponent] = checked(_scores[opponent] + Rules.ScorePerDeath);
    }

    public void AddShip(string player, int team, Cell spawn, double heading)
    {
        static double DistanceSquared(Cell a, Cell b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
        var obstacleDistance = Rules.ShipRadius + Rules.ObstacleRadius;
        Guard.Argument(!(Map.Obstacles.Any(obstacle => DistanceSquared(obstacle, spawn) <= obstacleDistance * obstacleDistance)), "Препятствие пересекает место появления корабля.");
        var shipDistance = 2 * Rules.ShipRadius;
        Guard.Argument(!(Ships.Any(ship => DistanceSquared(ship.Position, spawn) <= shipDistance * shipDistance)), "Начальные позиции кораблей пересекаются.");
        _ships.Add(player, new MatchShip(player, team, spawn, heading, Rules));
    }
    public void Log(string kind, MatchShip? ship, Cell at) => _events.Add(new GameEvent((double)Elapsed / Rules.TicksPerSecond, kind, ship?.Player, at));
    public void Log(string kind, MatchShip ship) => Log(kind, ship, ship.Position);
    public IReadOnlyList<GameEvent> Events() => _events.ToArray();
}
