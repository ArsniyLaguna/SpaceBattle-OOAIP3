namespace SpaceBattle.Server;

public sealed class Connection(string player, string tokenHash)
{
    public string Player { get; } = player;
    internal string TokenHash { get; } = tokenHash;
    private volatile bool _closed;
    internal bool Closed => _closed;
    internal void Close() => _closed = true;
}

internal sealed class GameSession
{
    private readonly BattleMatch _match;
    private readonly ICheckpoints _store;
    private readonly Replay _log;
    private readonly CommandProcessor _queue;
    private readonly List<(Connection Source, Intent Order)> _pending = [];
    private readonly Dictionary<string, Receipt> _last = [];
    public Guid Id => _log.Id;
    public IEnumerable<string> Players => _log.Players;
    public MatchResult? Result => _match.Result;

    public GameSession(Replay log, ICheckpoints store, int capacity)
    {
        _log = log;
        _store = store;
        var rules = log.Settings.Rules;
        var random = new Random(log.Seed);
        var half = rules.TeamSize;
        _match = new BattleMatch(log.Players[..half], log.Players[half..], rules,
            _ => new Cell(random.Next(rules.Width), random.Next(rules.Height)), log.Settings.Obstacles);
        foreach (var orders in log.Ticks) Execute(orders);
        if (log.Ticks.Count == 0) store.Save(log);
        _queue = CommandProcessor.Start(capacity);
    }

    public Task<object> Route(Connection client, Request request) => _queue.Submit<object>(() =>
    {
        if (client.Closed || _match.Faulted || Result != null || !Players.Contains(client.Player))
            return new Failure("inactive");
        if (request.Op == "state") return new View(Id, _match.Observe(), _last.GetValueOrDefault(client.Player));
        if (request.Game != Id || request.Tick != _match.Elapsed + 1) return new Failure("stale-game-or-tick");
        if (request.Action is not {} action || !Enum.IsDefined(action)) return new Failure("invalid-action");
        if (_pending.Count(p => !p.Source.Closed && p.Source.Player == client.Player) >= _log.Settings.Rules.MaxActionsPerPlayerPerTick)
            return new Failure("limit");
        _pending.Add((client, new(client.Player, action)));
        return new { queued = request.Tick };
    });

    public Task<bool> Advance() => _queue.EnqueueAsync(() =>
    {
        var orders = _pending.Where(p => !p.Source.Closed).Select(p => p.Order).ToArray();
        _pending.Clear();
        Execute(orders);
        _log.Ticks.Add(orders);
        _store.Save(_log);
        return Result != null;
    });

    private void Execute(Intent[] orders)
    {
        foreach (var order in orders) _match.Submit(order.Player, order.Action);
        _match.Tick();
        foreach (var order in orders)
            _last[order.Player] = new(_match.Elapsed, order.Action, _match.LastRefusal(order.Player));
    }

    public Task Stop() => _queue.SoftStop();
}
