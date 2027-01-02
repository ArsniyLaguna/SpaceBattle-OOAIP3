namespace SpaceBattle.Server;

public sealed class MatchServer : IAsyncDisposable
{
    private readonly CommandProcessor _main;
    private readonly Connections _connections;
    private readonly Rooms _rooms = new();
    private readonly GameManager _games;
    private readonly GameRecovery _recovery;
    private readonly CommandRouter.Handler _route;
    private bool _restored;
    private readonly HashSet<Task> _registrations = [];
    private readonly SemaphoreSlim _register = new(1);
    private readonly int _capacity;

    public MatchServer(IUserRepository users, ICheckpoints store, ServerOptions options, Settings defaults,
        ILogger<MatchServer> logger, IHostApplicationLifetime? lifetime = null)
    {
        var modes = RoomModes.Validate(options, defaults);
        _capacity = options.QueueCapacity;
        _main = CommandProcessor.Start(options.QueueCapacity);
        _connections = new(users, options.InitialRating);
        _games = new(_main, users, store, options, logger, lifetime);
        _recovery = new(store, users, _games, logger, _main, _rooms);
        var router = new ServerCommands(_rooms, _games, users, modes, _recovery).CreateRouter();
        _route = CommandRouter.Require((link, _) => _connections.Current(link), "session-expired", router.Route);
    }

    public Task Restore() => _main.EnqueueAsync(() =>
    {
        if (_restored) return false;
        _recovery.Restore();
        return _restored = true;
    });

    public Task<string> Register(string? name = null) => _main.Submit(() =>
    {
        _registrations.RemoveWhere(task => task.IsCompleted);
        QueueUnavailableException.ThrowIfUnavailable(_registrations.Count >= _capacity);
        var write = RegisterOne(name);
        _registrations.Add(write);
        return write;
    }).Unwrap();

    private async Task<string> RegisterOne(string? name)
    {
        await _register.WaitAsync();
        try { return await Task.Run(() => _connections.Register(name)); }
        finally { _register.Release(); }
    }

    public Task<Connection?> Connect(string token) => _main.Submit(async () =>
    {
        var (link, previous) = _connections.Connect(token);
        if (previous != null)
        {
            previous.Close();
            await CancelOrder(previous);
        }
        return link;
    }).Unwrap();

    public Task Disconnect(Connection link) => _main.EnqueueAsync(() =>
    {
        if (!_connections.Disconnect(link)) return Task.CompletedTask;
        link.Close();
        _rooms.Leave(link.Player);
        return CancelOrder(link);
    }).Unwrap();

    private Task CancelOrder(Connection link) =>
        _games.Current(link.Player)?.CancelOrder(link.Player) ?? Task.CompletedTask;

    public Task<object> Send(Connection link, Request request) =>
        _main.Submit(() => _route(link, request)).Unwrap();

    public async ValueTask DisposeAsync()
    {
        await _recovery.Stop();
        await _games.Stop();
        await _main.SoftStop();
        foreach (var task in _registrations)
            await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        _register.Dispose();
    }
}
