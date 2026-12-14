namespace SpaceBattle.Game.Match;

/// <summary>Управляет жизненным циклом матча. Требует последовательного доступа.</summary>
public sealed class BattleMatch
{
    private bool _executing;
    private readonly MatchWorld _world;
    private readonly ProjectileService _projectiles;
    private readonly MatchTickContext _tick;
    private readonly Ioc _ioc;
    private readonly Scope _scope;
    private readonly OrderProcessor _orders;
    private readonly ObservationFactory _observations;

    public BattleMatch(IReadOnlyList<string> teamA, IReadOnlyList<string> teamB, MatchRules rules,
        Func<int, Cell> meteorPosition, IEnumerable<Cell>? obstacles = null)
    {
        ArgumentNullException.ThrowIfNull(rules); ArgumentNullException.ThrowIfNull(meteorPosition);
        rules.Validate();
        RosterValidator.Validate(teamA, teamB, rules);
        var components = MatchComposition.Create(rules, obstacles ?? []);
        _world = components.World;
        _ioc = components.Ioc;
        _scope = components.Scope;
        _projectiles = components.Projectiles;
        _orders = new OrderProcessor(_world, components.Actions);
        _observations = new ObservationFactory(_world, _projectiles);
        _tick = new MatchTickContext(_world, _projectiles, components.Meteors, _orders, meteorPosition);
        SpawnService.Place(_world, teamA, teamB);
    }
    public int Elapsed => _world.Elapsed;
    public MatchResult? Result => _tick.Result;
    public bool Faulted { get; private set; }
    public IReadOnlyList<PlayerState> Players => _observations.Players();
    public int TorpedoCount => _projectiles.TorpedoCount;
    public MatchObservation Observe() => _observations.Create(Result);

    public void Submit(string player, PlayerAction action)
    {
        EnsureReady();
        _orders.Submit(player, action);
    }
    private void EnsureReady()
    {
        if (_executing || Result is not null || Faulted)
            throw new InvalidOperationException("Матч выполняет такт, завершён или остановлен из-за ошибки.");
    }

    public IReadOnlyList<GameEvent> Tick()
    {
        EnsureReady();
        _executing = true;
        try
        {
            _world.ClearEvents();
            using var currentScope = _ioc.Enter(_scope);
            _tick.Run();
            return _world.Events();
        }
        catch { Faulted = true; throw; } // Частично выполненный такт нельзя безопасно повторить.
        finally { _executing = false; }
    }
}
