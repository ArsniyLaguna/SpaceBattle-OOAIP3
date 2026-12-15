using System.Security.Cryptography;

namespace SpaceBattle.Server;

public sealed class MatchServer : IAsyncDisposable
{
    private readonly IUserRepository _users;
    private readonly ICheckpoints _store;
    private readonly ServerOptions _options;
    private readonly Dictionary<int, Settings> _settings = [];
    private readonly CommandProcessor _main;
    private readonly Rooms _rooms = new();
    private readonly Dictionary<string, Connection> _connections = [];
    private readonly Dictionary<string, GameSession> _playing = [];
    private readonly Dictionary<Guid, Task> _loops = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly ILogger<MatchServer> _logger;

    public MatchServer(IUserRepository users, ICheckpoints store, ServerOptions options, Settings defaults,
        ILogger<MatchServer> logger)
    {
        _users = users;
        _store = store;
        _options = options;
        _logger = logger;
        if (options.TickMilliseconds <= 0 || options.InitialRating < 0 || options.RatingStep < 0 ||
            options.TeamSizes is not { Length: > 0 }) throw new InvalidDataException("Invalid server configuration");
        foreach (var size in options.TeamSizes)
        {
            var rules = defaults.Rules with { TeamSize = size };
            rules.Validate();
            _settings.Add(size, defaults with { Rules = rules });
        }
        _main = CommandProcessor.Start(options.QueueCapacity);
    }

    public Task Restore() => _main.EnqueueAsync(() =>
    {
        foreach (var log in _store.Load().ToArray())
        {
            if (_users.Result(log.Id) != null) _store.Delete(log.Id);
            else Start(log);
        }
        return true;
    });

    private void Start(Replay log)
    {
        if (_stop.IsCancellationRequested || log.Players.Any(_playing.ContainsKey))
            throw new InvalidOperationException("Conflicting session");
        var game = new GameSession(log, _store, _options.QueueCapacity);
        foreach (var player in game.Players) _playing.Add(player, game);
        _loops.Add(game.Id, Run(game));
        _logger.LogInformation("Game {Game} started at tick {Tick}", game.Id, log.Ticks.Count);
    }

    private async Task Run(GameSession game)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(_options.TickMilliseconds));
            while (game.Result == null && await timer.WaitForNextTickAsync(_stop.Token))
                if (await game.Advance()) break;
            await _main.EnqueueAsync(() =>
            {
                _users.Complete(game.Id, game.Result!, Rating.Changes(game.Result!, _options.RatingStep));
                foreach (var player in game.Players) _playing.Remove(player);
                _loops.Remove(game.Id);
                _store.Delete(game.Id);
                _logger.LogInformation("Game {Game} finished {A}:{B}", game.Id, game.Result!.ScoreA, game.Result.ScoreB);
                return true;
            });
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch (Exception ex) { _logger.LogError(ex, "Game {Game} suspended until recovery", game.Id); }
        finally { await game.Stop(); }
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));

    public Task<string> Register() => _main.Submit(() =>
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _users.Register(Hash(token), _options.InitialRating);
        return token;
    });

    public Task<Connection?> Connect(string token) => _main.Submit(() =>
    {
        var user = _users.Find(Hash(token));
        if (user == null) return null;
        if (_connections.Remove(user.Id, out var previous)) previous.Close();
        return _connections[user.Id] = new Connection(user.Id, Hash(token));
    });

    public Task Disconnect(Connection link) => _main.EnqueueAsync(() =>
    {
        if (_connections.GetValueOrDefault(link.Player) != link) return false;
        link.Close();
        _connections.Remove(link.Player);
        _rooms.Leave(link.Player);
        return true;
    });

    public Task<object> Send(Connection link, Request request) =>
        _main.Submit(() => Route(link, request)).Unwrap();

    private Task<object> Route(Connection link, Request request)
    {
        var player = link.Player;
        if (_connections.GetValueOrDefault(player) != link) return Reply(new Failure("session-expired"));
        var game = _playing.GetValueOrDefault(player);
        if (request.Op is "state" or "act")
            return game == null ? Reply(new Failure("no-game")) : game.Route(link, request);
        if (request.Op == "me")
        {
            var profile = _users.Find(link.TokenHash)!;
            return Reply(new { profile, game = game?.Id,
                result = profile.LastGame is Guid idOfLast ? _users.Result(idOfLast) : null });
        }
        if (request.Op == "rooms") return Reply(_rooms.List());
        if (request.Op == "leave") return Reply(new { left = _rooms.Leave(player) });
        if (game != null || _rooms.Contains(player)) return Reply(new Failure("already-participating"));
        return Reply(request.Op switch
        {
            "create" when request.Size is int size && _settings.TryGetValue(size, out var settings)
                => new { room = _rooms.Create(player, settings) },
            "join" when request.Room is Guid id => _rooms.Join(id, player, Start),
            _ => new Failure("invalid-request")
        });
    }

    private static Task<object> Reply(object value) => Task.FromResult(value);

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        var loops = await _main.EnqueueAsync(() => _loops.Values.ToArray());
        await Task.WhenAll(loops);
        await _main.SoftStop();
        _stop.Dispose();
    }
}
