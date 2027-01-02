namespace SpaceBattle.Server;

internal sealed class GameSession
{
    private BattleMatch _match;
    private const int EventLimit = 128;
    private readonly Queue<(int Tick, GameEvent Event)> _events = new();
    private readonly ICheckpoints _store;
    private readonly int _seed;
    private readonly CommandProcessor _queue;
    // Старые сохранения могут содержать уже подтверждённые приказы следующего такта.
    private Intent[] _pending;
    private readonly List<(Intent Order, TaskCompletionSource<object> Reply)> _batch = new();
    private bool _ready;
    private const int MaxWriteFailures = 5;
    private int _writeFailures;
    private volatile bool _stopped;
    private Dictionary<string, Receipt> _last;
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
        (static input => input.Session._batch.Any(item => item.Order.Player == input.Link.Player) ||
            input.Session._pending.Any(order => order.Player == input.Link.Player),
            new("limit")));
    public Guid Id { get; }
    public string[] Players { get; }
    public int Elapsed => _match.Elapsed;
    public int TicksPerSecond => _match.TicksPerSecond;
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
        _store.Save(Capture(_pending));
        _ready = true;
        return true;
    });

    private Checkpoint Capture(Intent[] pending) => new(Id, _seed, _match.Capture(), new(_last), pending);

    private void Commit(Intent[] next, Intent[]? completed = null)
    {
        _store.Record(Id, Elapsed, Players, completed, next, () => Capture(next));
        _pending = next;
    }

    internal async Task CancelOrder(string player)
    {
        try
        {
            await _queue.EnqueueAsync(() =>
            {
                var index = _batch.FindIndex(item => item.Order.Player == player);
                if (index >= 0)
                {
                    _batch[index].Reply.SetResult(Inactive.Item2);
                    _batch.RemoveAt(index);
                }
                var remaining = _pending.Where(order => order.Player != player).ToArray();
                if (_ready && remaining.Length != _pending.Length) Commit(remaining);
                return true;
            });
        }
        catch (System.Threading.Channels.ChannelClosedException) { /* Матч уже остановлен. */ }
    }

    public Task<object> Observe(Connection link, Request request) =>
        Dispatch(new(this, link, request), ObservationRules, static input =>
            CommandRouter.Reply(new View(input.Session.Id, input.Session._match.Observe(),
                input.Session._last.GetValueOrDefault(input.Link.Player),
                input.Session.EventsAfter(input.Request.AfterTick))));

    private GameEvent[]? EventsAfter(int? tick) => tick is int after
        ? _events.Where(entry => entry.Tick > after).Select(entry => entry.Event).ToArray()
        : null;

    public Task<object> Act(Connection link, Request request) =>
        Dispatch(new(this, link, request), AdmissionRules, static input => input.Session.QueueOrder(input.Link, input.Request));

    private Task<object> QueueOrder(Connection link, Request request)
    {
        var reply = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        _batch.Add((new(link.Player, request.Action!.Value), reply));
        return reply.Task;
    }

    // Очередь остаётся свободной, пока клиент ждёт фиксации такта.
    private Task<object> Dispatch(Input input, OrderedChecks<Input, Failure> rules, Func<Input, Task<object>> run) =>
        _stopped ? CommandRouter.Reply(Inactive.Item2) :
        _queue.Submit(() => rules.FirstFailure(input) is { } rejection ? CommandRouter.Reply(rejection) : run(input)).Unwrap();

    private void CompleteBatch(object result)
    {
        foreach (var item in _batch) item.Reply.SetResult(result);
        _batch.Clear();
    }

    public Task Advance() => _queue.EnqueueAsync(() =>
    {
        _ready = false;
        var before = Capture(_pending);
        Intent[] orders = [.. _pending, .. _batch.Select(item => item.Order)];
        var events = Execute(_match, orders, _last);
        try
        {
            Commit([], orders);
            // События откатившегося такта не должны попадать в журнал.
            foreach (var item in events)
            {
                _events.Enqueue((Elapsed, item));
                if (_events.Count > EventLimit) _events.Dequeue();
            }
            _writeFailures = 0;
            CompleteBatch(new { queued = Elapsed });
        }
        catch (Exception ex) when (StorageError.IsTransient(ex))
        {
            // Отказ записи не должен менять мир, квитанции или занимать ход.
            _match = BattleMatch.Restore(before.State, MeteorSequence.Create(before.State.Rules, _seed, before.State.Elapsed));
            _last = before.Last;
            CompleteBatch(new Failure("storage-unavailable"));
            if (++_writeFailures >= MaxWriteFailures) throw;
        }
        _ready = true;
        return true;
    });

    internal static IReadOnlyList<GameEvent> Execute(BattleMatch match, Intent[] orders, Dictionary<string, Receipt> last)
    {
        foreach (var order in orders) match.Submit(order.Player, order.Action);
        var events = match.Tick();
        foreach (var order in orders)
            last[order.Player] = new(match.Elapsed, order.Action, match.LastRefusal(order.Player));
        return events;
    }

    public async Task Stop()
    {
        _stopped = true;
        await _queue.SoftStop();
        CompleteBatch(Inactive.Item2);
    }
}
