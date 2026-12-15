namespace SpaceBattle.Server;

public sealed class MatchServer : IAsyncDisposable
{
    private readonly CommandProcessor _main;
    private readonly Connections _connections;
    private readonly Rooms _rooms = new();
    private readonly GameManager _games;
    private readonly GameRecovery _recovery;
    private readonly CommandRouter _router;
    private bool _restored;

    public MatchServer(IUserRepository users, ICheckpoints store, ServerOptions options, Settings defaults,
        ILogger<MatchServer> logger)
    {
        var modes = RoomModes.Validate(options, defaults);
        _main = CommandProcessor.Start(options.QueueCapacity);
        _connections = new(users, options.InitialRating);
        _games = new(_main, users, store, options, logger);
        _recovery = new(store, users, _games, logger);
        _router = new ServerCommands(_rooms, _games, users, modes).CreateRouter();
    }

    public Task Restore() => _main.EnqueueAsync(() =>
    {
        if (_restored) return false;
        _recovery.Restore();
        return _restored = true;
    });

    public Task<string> Register() => _main.Submit(_connections.Register);
    public Task<Connection?> Connect(string token) => _main.Submit(() => _connections.Connect(token));
    public Task Disconnect(Connection link) => _main.EnqueueAsync(() =>
        _connections.Disconnect(link) && _rooms.Leave(link.Player));

    public Task<object> Send(Connection link, Request request) =>
        _main.Submit(() => _connections.Current(link)
            ? _router.Route(link, request) : CommandRouter.Reply(new Failure("session-expired"))).Unwrap();

    public async ValueTask DisposeAsync()
    {
        await _games.Stop();
        await _main.SoftStop();
    }
}
