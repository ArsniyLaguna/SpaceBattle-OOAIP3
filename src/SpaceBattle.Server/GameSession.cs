namespace SpaceBattle.Server;

internal sealed class GameSession
{
    private readonly BattleMatch _match;
    private readonly ICheckpoints _store;
    private readonly int _seed;
    private readonly CommandProcessor _queue;
    private Intent[] _pending;
    private bool _ready;
    private readonly Dictionary<string, Receipt> _last;
    private readonly record struct Input(GameSession Session, Connection Link, Request Request);
    private static readonly (Predicate<Input>, Failure) Inactive = (
        static input => !input.Session._ready || input.Link.Closed || input.Session.Result != null ||
            !input.Session.Players.Contains(input.Link.Player), new("inactive"));
    private static readonly OrderedChecks<Input, Failure> ObservationRules = new(Inactive);
    private static readonly OrderedChecks<Input, Failure> AdmissionRules = new(
        Inactive,
        (static input => input.Request.Game != input.Session.Id || input.Request.Tick != input.Session.Elapsed + 1,
            new("stale-game-or-tick")),
        (static input => input.Request.Action is not { } action || !Enum.IsDefined(action),
            new("invalid-action")),
        (static input => input.Session._pending.Any(order => order.Player == input.Link.Player),
            new("limit")));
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
        : this(game.Id, game.Seed, CreateMatch(game), [], [], store, capacity) { }

    internal GameSession(Checkpoint saved, ICheckpoints store, int capacity)
        : this(saved.Id, saved.Seed, BattleMatch.Restore(saved.State,
            MeteorSequence.Create(saved.State.Rules, saved.Seed, saved.State.Elapsed)), saved.Last, saved.Pending ?? [], store, capacity) { _ready = true; }

    private GameSession(Guid id, int seed, BattleMatch match, Dictionary<string, Receipt> last,
        Intent[] pending, ICheckpoints store, int capacity)
    {
        Id = id;
        _seed = seed;
        _store = store;
        _match = match;
        _last = new(last);
        Players = match.Players.Select(p => p.Player).ToArray();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Guard.Data(pending.Length == 0 || Result is null, "Invalid pending order");
        Guard.Data(pending.All(order => order is not null && Players.Contains(order.Player) &&
            Enum.IsDefined(order.Action) && seen.Add(order.Player)), "Invalid pending order");
        _pending = pending;
        _queue = CommandProcessor.Start(capacity);
    }

    internal Task Initialize() => _queue.EnqueueAsync(() =>
    {
        Commit(_pending);
        _ready = true;
        return true;
    });

    // Один файл фиксирует мир после такта N и упорядоченные команды на N + 1.
    private void Commit(Intent[] next)
    {
        _store.Save(new(Id, _seed, _match.Capture(), new(_last), next));
        _pending = next;
    }

    internal async Task CancelOrder(string player)
    {
        try
        {
            await _queue.EnqueueAsync(() =>
            {
                var remaining = _pending.Where(order => order.Player != player).ToArray();
                if (_ready && remaining.Length != _pending.Length) Commit(remaining);
                return true;
            });
        }
        catch (System.Threading.Channels.ChannelClosedException) { /* Матч уже остановлен. */ }
    }

    public Task<object> Observe(Connection link, Request request) =>
        Dispatch(new(this, link, request), ObservationRules, static input =>
            new View(input.Session.Id, input.Session._match.Observe(), input.Session._last.GetValueOrDefault(input.Link.Player)));

    public Task<object> Act(Connection link, Request request) =>
        Dispatch(new(this, link, request), AdmissionRules, static input => input.Session.QueueOrder(input.Link, input.Request));

    private object QueueOrder(Connection link, Request request)
    {
        try { Commit([.. _pending, new(link.Player, request.Action!.Value)]); }
        catch (Exception ex) when (StorageError.IsTransient(ex))
        {
            return new Failure("storage-unavailable");
        }
        return new { queued = request.Tick };
    }

    private Task<object> Dispatch(Input input, OrderedChecks<Input, Failure> rules, Func<Input, object> run) =>
        _queue.Submit(() => rules.FirstFailure(input) is { } rejection ? rejection : run(input));

    public Task Advance() => _queue.EnqueueAsync(() =>
    {
        // При ошибке такта или записи _ready останется false для запросов в очереди.
        _ready = false;
        Execute(_match, _pending, _last);
        Commit([]);
        _ready = true;
        return true;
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
