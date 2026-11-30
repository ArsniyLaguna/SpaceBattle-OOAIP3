namespace SpaceBattle.Game.Match;

/// <summary>Один матч, продвигаемый внешними тактами. Сетевое взаимодействие отсутствует.</summary>
public sealed class BattleMatch
{
    private sealed class Torpedo(MatchShip owner)
    {
        public MatchShip Owner { get; } = owner;
        public Direction Direction { get; } = owner.Direction;
        public Cell Position { get; set; } = owner.Position;
    }
    private readonly MatchRules _rules;
    private readonly Dictionary<string, MatchShip> _ships;
    private readonly HashSet<Cell> _obstacles;
    private readonly Func<int, Cell> _meteorPosition;
    private readonly List<Torpedo> _torpedoes = [];
    private readonly Dictionary<string, PlayerAction> _orders = new(StringComparer.Ordinal);
    private readonly List<GameEvent> _events = [];
    private readonly int[] _scores = new int[2];

    public BattleMatch(IReadOnlyList<string> teamA, IReadOnlyList<string> teamB, MatchRules rules,
        Func<int, Cell> meteorPosition, IEnumerable<Cell>? obstacles = null)
    {
        ArgumentNullException.ThrowIfNull(teamA); ArgumentNullException.ThrowIfNull(teamB);
        ArgumentNullException.ThrowIfNull(rules); ArgumentNullException.ThrowIfNull(meteorPosition);
        rules.Validate();
        if (teamA.Count != rules.TeamSize || teamB.Count != rules.TeamSize)
            throw new ArgumentException("В обеих командах должно быть заданное число игроков.");
        var names = teamA.Concat(teamB).ToArray();
        if (names.Any(string.IsNullOrWhiteSpace) || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
            throw new ArgumentException("Идентификаторы игроков должны быть непустыми и уникальными.");
        _rules = rules;
        _meteorPosition = meteorPosition;
        _ships = new Dictionary<string, MatchShip>(StringComparer.Ordinal);
        _obstacles = (obstacles ?? []).ToHashSet();
        if (_obstacles.Any(Outside)) throw new ArgumentException("Препятствие за границей карты.");
        for (var i = 0; i < rules.TeamSize; i++)
        {
            var row = (int)(((2L * i + 1) * rules.Height) / (2L * rules.TeamSize));
            AddShip(teamA[i], 0, new Cell(1, row));
            AddShip(teamB[i], 1, new Cell(rules.Width - 2, row));
        }
    }
    public int Elapsed { get; private set; }
    public MatchResult? Result { get; private set; }
    public IReadOnlyList<PlayerState> Players => _ships.Values.Select(ship => ship.State()).ToArray();
    public int TorpedoCount => _torpedoes.Count;

    public void Submit(string player, PlayerAction action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(player);
        if (Result is not null) throw new InvalidOperationException("Матч завершён.");
        if (!_ships.ContainsKey(player)) throw new KeyNotFoundException("Игрок не участвует в матче.");
        if (!Enum.IsDefined(action)) throw new ArgumentOutOfRangeException(nameof(action));
        if (!_orders.TryAdd(player, action)) throw new InvalidOperationException("Игрок уже отправил команду на этот такт.");
    }
    public IReadOnlyList<GameEvent> Tick()
    {
        if (Result is not null) throw new InvalidOperationException("Матч завершён.");
        _events.Clear();
        foreach (var (player, action) in _orders) Execute(_ships[player], action);
        _orders.Clear();
        AdvanceTorpedoes();
        Elapsed++;
        if (Elapsed % _rules.MeteorInterval == 0) Meteor(_meteorPosition(Elapsed));
        foreach (var ship in _ships.Values)
            if (ship.Deliver(Elapsed)) Log("supply-delivered", ship);
        if (Elapsed == _rules.Duration)
        {
            Result = new MatchResult(_scores[0], _scores[1], _ships.Values.Select(s => new PlayerResult(s.Player, s.Team, s.Kills, s.Deaths)).ToArray());
            _events.Add(new GameEvent(Elapsed, "match-ended", null, default));
        }
        return _events.ToArray();
    }
    private void AddShip(string player, int team, Cell spawn)
    {
        if (_obstacles.Contains(spawn)) throw new ArgumentException("Препятствие расположено на месте появления.");
        _ships.Add(player, new MatchShip(player, team, spawn, _rules));
    }
    private bool Outside(Cell point) => point.X < 0 || point.Y < 0 || point.X >= _rules.Width || point.Y >= _rules.Height;
    private void Execute(MatchShip ship, PlayerAction action)
    {
        switch (action)
        {
            case PlayerAction.TurnRight: ship.Turn(); Log("turn", ship); break;
            case PlayerAction.Move:
                var next = ship.Position.Step(ship.Direction);
                // Реакция на столкновение ещё не согласована: занятую клетку не пересекаем.
                if (!Outside(next) && !_obstacles.Contains(next) && !_ships.Values.Any(other => other != ship && other.Position == next) && ship.SpendFuel())
                { ship.Position = next; Log("move", ship); }
                break;
            case PlayerAction.Fire:
                if (ship.Fire()) { _torpedoes.Add(new Torpedo(ship)); Log("fire", ship); }
                break;
            case PlayerAction.RequestSupply:
                if (ship.RequestSupply(Elapsed)) Log("supply-requested", ship);
                break;
        }
    }
    private void AdvanceTorpedoes()
    {
        foreach (var torpedo in _torpedoes.ToArray())
        {
            torpedo.Position = torpedo.Position.Step(torpedo.Direction);
            if (Outside(torpedo.Position) || torpedo.Position.X == 0 || torpedo.Position.Y == 0 ||
                torpedo.Position.X == _rules.Width - 1 || torpedo.Position.Y == _rules.Height - 1 ||
                _obstacles.Contains(torpedo.Position)) { _torpedoes.Remove(torpedo); continue; }
            var target = _ships.Values.FirstOrDefault(ship => ship.Position == torpedo.Position);
            if (target is null) continue;
            _torpedoes.Remove(torpedo);
            if (target.Team != torpedo.Owner.Team) Damage(target, _rules.TorpedoDamage, torpedo.Owner);
        }
    }
    private void Meteor(Cell center)
    {
        if (Outside(center)) throw new InvalidOperationException("Точка метеорита за пределами карты.");
        _events.Add(new GameEvent(Elapsed, "meteor", null, center));
        var targets = _ships.Values.Where(s => Math.Abs((long)s.Position.X - center.X) <= _rules.MeteorRadius && Math.Abs((long)s.Position.Y - center.Y) <= _rules.MeteorRadius).ToArray();
        foreach (var target in targets) Damage(target, _rules.MaxHull, null);
    }
    private void Damage(MatchShip target, int damage, MatchShip? attacker)
    {
        var at = target.Position;
        _events.Add(new GameEvent(Elapsed, "hit", target.Player, at));
        if (!target.Damage(damage, Elapsed)) return;
        _scores[1 - target.Team]++;
        if (attacker is not null && attacker.Team != target.Team) attacker.Kills++;
        _events.Add(new GameEvent(Elapsed, "destroyed", target.Player, at));
        target.Respawn();
        Log("respawn", target);
    }
    private void Log(string kind, MatchShip ship) => _events.Add(new GameEvent(Elapsed, kind, ship.Player, ship.Position));
}
