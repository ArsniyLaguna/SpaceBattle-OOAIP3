namespace SpaceBattle.Game.Match;

/// <summary>Координирует ввод, игровые службы, время и результат одного матча.</summary>
public sealed class BattleMatch
{
    private readonly MatchWorld _world;
    private readonly ProjectileService _projectiles;
    private readonly MeteorService _meteors;
    private readonly MatchActionFactory _actions;
    private readonly Func<int, Cell> _meteorPosition;
    private readonly List<(string Player, PlayerAction Action)> _orders = [];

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
        _world = new MatchWorld(rules, obstacles ?? []);
        var damage = new DamageService(_world);
        _projectiles = new ProjectileService(_world, damage);
        _meteors = new MeteorService(_world, damage);
        _meteorPosition = meteorPosition;
        var scope = new Scope(MatchActionFactory.Shared());
        scope.Register("world", _world);
        scope.Register("projectiles", _projectiles);
        scope.Register("movement", new MovementService(_world, damage));
        scope.Seal();
        _actions = new MatchActionFactory(scope);
        for (var i = 0; i < rules.TeamSize; i++)
        {
            var row = (int)(((2L * i + 1) * rules.Height) / (2L * rules.TeamSize));
            _world.AddShip(teamA[i], 0, rules.TeamASpawnPoints?[i] ?? new Cell(rules.SpawnInset, row));
            _world.AddShip(teamB[i], 1, rules.TeamBSpawnPoints?[i] ?? new Cell(rules.Width - 1 - rules.SpawnInset, row));
        }
    }
    public int Elapsed => _world.Elapsed;
    public MatchResult? Result { get; private set; }
    public bool Faulted { get; private set; }
    public IReadOnlyList<PlayerState> Players => _world.Ships.Values.Select(ship => ship.State()).ToArray();
    public int TorpedoCount => _projectiles.TorpedoCount;
    public MatchObservation Observe() => new(Elapsed, _world.Scores[0], _world.Scores[1], Players, _projectiles.Snapshot(),
        _world.Rules with { TeamASpawnPoints = _world.Rules.TeamASpawnPoints?.ToArray(), TeamBSpawnPoints = _world.Rules.TeamBSpawnPoints?.ToArray() },
        _world.Obstacles.ToArray(), Result);

    public void Submit(string player, PlayerAction action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(player);
        if (Result is not null || Faulted) throw new InvalidOperationException("Матч завершён или остановлен из-за ошибки.");
        if (!_world.Ships.ContainsKey(player)) throw new KeyNotFoundException("Игрок не участвует в матче.");
        if (!Enum.IsDefined(action)) throw new ArgumentOutOfRangeException(nameof(action));
        if (_orders.Count(order => order.Player == player) >= _world.Rules.MaxActionsPerPlayerPerTick)
            throw new InvalidOperationException("Достигнут лимит команд игрока на такт.");
        _orders.Add((player, action));
    }
    public IReadOnlyList<GameEvent> Tick()
    {
        if (Result is not null || Faulted) throw new InvalidOperationException("Матч завершён или остановлен из-за ошибки.");
        try
        {
            _world.ClearEvents();
            var macro = new MacroCommand(_orders.Select(order => _actions.Create(_world.Ships[order.Player], order.Action)));
            macro.Execute();
            _orders.Clear();
            _projectiles.Advance();
            _world.Elapsed++;
            if (Elapsed % _world.Rules.MeteorInterval == 0) _meteors.Apply(_meteorPosition(Elapsed));
            foreach (var ship in _world.Ships.Values)
                if (ship.Deliver(Elapsed)) _world.Log("supply-delivered", ship);
            if (Elapsed == _world.Rules.Duration)
            {
                Result = new MatchResult(_world.Scores[0], _world.Scores[1], _world.Ships.Values.Select(s => new PlayerResult(s.Player, s.Team, s.Kills, s.Deaths)).ToArray());
                _world.Log("match-ended", null, default);
            }
            return _world.Events();
        }
        catch { Faulted = true; throw; } // Частично выполненный такт нельзя безопасно повторить.
    }
}
