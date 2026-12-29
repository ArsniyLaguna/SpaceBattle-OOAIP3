namespace SpaceBattle.Game.Match;

/// <summary>Управляет жизненным циклом матча. Требует последовательного доступа.</summary>
public sealed partial class BattleMatch
{
    private bool _executing;
    private readonly MatchComposition.Components _components;

    public BattleMatch(IReadOnlyList<string> teamA, IReadOnlyList<string> teamB, MatchRules rules,
        Func<int, Cell> meteorPosition, IEnumerable<Cell>? obstacles = null)
    {
        ArgumentNullException.ThrowIfNull(rules); ArgumentNullException.ThrowIfNull(meteorPosition);
        rules.Validate();
        RosterValidator.Validate(teamA, teamB, rules);
        _components = MatchComposition.Create(rules, obstacles ?? [], meteorPosition);
        SpawnService.Place(_components.World, teamA, teamB);
    }
    public int TicksPerSecond => _components.World.Rules.TicksPerSecond;
    public int Elapsed => _components.World.Elapsed;
    public MatchResult? Result => _components.Tick.Result;
    public bool Faulted { get; private set; }
    public IReadOnlyList<PlayerState> Players => _components.Observations.Players();
    public int TorpedoCount => _components.Projectiles.TorpedoCount;
    public MatchObservation Observe() => _components.Observations.Create(Result);

    public string? LastRefusal(string player) => _components.World.FindShip(player).Refusal;

    public void Submit(string player, PlayerAction action)
    {
        EnsureReady();
        _components.Orders.Submit(player, action);
    }
    private bool BetweenTicks => !_executing && !Faulted;

    private void EnsureReady()
    {
        Guard.State(BetweenTicks && Result is null, "Матч выполняет такт, завершён или остановлен из-за ошибки.");
    }

    public IReadOnlyList<GameEvent> Tick()
    {
        EnsureReady();
        _executing = true;
        try
        {
            _components.World.ClearEvents();
            using var currentScope = _components.EnterScope();
            _components.Tick.Run();
            return _components.World.Events();
        }
        catch { Faulted = true; throw; } // Частично выполненный такт нельзя безопасно повторить.
        finally { _executing = false; }
    }
}
