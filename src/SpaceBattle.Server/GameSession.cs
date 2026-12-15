namespace SpaceBattle.Server;

internal sealed class GameSession
{
    private readonly BattleMatch _match;
    private readonly ICheckpoints _store;
    private readonly int _seed;
    private readonly CommandProcessor _queue;
    private readonly List<(Connection Source, Intent Order)> _pending = [];
    private readonly Dictionary<string, Receipt> _last;
    public Guid Id { get; }
    public string[] Players { get; }
    public int Elapsed => _match.Elapsed;
    public MatchResult? Result => _match.Result;

    internal static BattleMatch CreateMatch(NewGame game)
    {
        var rules = game.Settings.Rules;
        return new BattleMatch(game.Players[..rules.TeamSize], game.Players[rules.TeamSize..], rules,
            MeteorSequence.Create(rules, game.Seed), game.Settings.Obstacles);
    }

    internal GameSession(NewGame game, ICheckpoints store, int capacity)
        : this(game.Id, game.Seed, CreateMatch(game), [], store, capacity) { }

    internal GameSession(Checkpoint saved, ICheckpoints store, int capacity)
        : this(saved.Id, saved.Seed, BattleMatch.Restore(saved.State,
            MeteorSequence.Create(saved.State.Rules, saved.Seed, saved.State.Elapsed)), saved.Last, store, capacity) { }

    private GameSession(Guid id, int seed, BattleMatch match, Dictionary<string, Receipt> last,
        ICheckpoints store, int capacity)
    {
        Id = id;
        _seed = seed;
        _store = store;
        _match = match;
        _last = new(last);
        Players = match.Players.Select(p => p.Player).ToArray();
        _queue = CommandProcessor.Start(capacity);
    }

    internal Task Initialize() => _queue.EnqueueAsync(() => { Save(); return true; });

    private void Save() => _store.Save(new(Id, _seed, _match.Capture(), new(_last)));

    public Task<object> Observe(Connection link) => Dispatch(link,
        () => new View(Id, _match.Observe(), _last.GetValueOrDefault(link.Player)));

    public Task<object> Act(Connection link, Request request) => Dispatch(link, () =>
    {
        if (request.Game != Id || request.Tick != Elapsed + 1) return new Failure("stale-game-or-tick");
        if (request.Action is not {} action || !Enum.IsDefined(action)) return new Failure("invalid-action");
        // До границы такта можно заменить только приказ закрытого соединения.
        if (_pending.Any(p => !p.Source.Closed && p.Source.Player == link.Player)) return new Failure("limit");
        _pending.Add((link, new(link.Player, action)));
        return new { queued = request.Tick };
    });

    private Task<object> Dispatch(Connection client, Func<object> run) => _queue.Submit<object>(() =>
        client.Closed || _match.Faulted || Result != null || !Players.Contains(client.Player)
            ? new Failure("inactive") : run());

    public Task<bool> Advance() => _queue.EnqueueAsync(() =>
    {
        var orders = _pending.Where(p => !p.Source.Closed).Select(p => p.Order).ToArray();
        _pending.Clear();
        Execute(_match, orders, _last);
        Save();
        return Result != null;
    });

    internal static void Execute(BattleMatch match, Intent[] orders, Dictionary<string, Receipt> last)
    {
        foreach (var order in orders) match.Submit(order.Player, order.Action);
        match.Tick();
        foreach (var order in orders)
            last[order.Player] = new(match.Elapsed, order.Action, match.LastRefusal(order.Player));
    }

    public Task Stop() => _queue.SoftStop();
}
