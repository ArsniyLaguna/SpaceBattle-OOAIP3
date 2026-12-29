namespace SpaceBattle.Server;

// Все изменения реестра выполняются владельцем общей очереди.
internal sealed class GameManager(CommandProcessor main, IUserRepository users, ICheckpoints store,
    ServerOptions options, ILogger logger, IHostApplicationLifetime? lifetime)
{
    private readonly ResultPublisher _publisher = new(users, options.RatingStep, logger);
    private readonly Dictionary<string, GameSession> _playing = [];
    private readonly Dictionary<string, Guid> _aborted = [];
    private readonly Dictionary<Guid, Task> _loops = [];
    private readonly HostSignals _host = new(lifetime);

    // На все восстановленные матчи приходится одна подписка на запуск сервера.
    private sealed class HostSignals : IDisposable
    {
        private readonly CancellationTokenRegistration _registration;
        internal Task Started { get; }
        internal CancellationTokenSource Stop { get; }

        internal HostSignals(IHostApplicationLifetime? host)
        {
            if (host is null)
            {
                Started = Task.CompletedTask;
                Stop = new();
                return;
            }
            Stop = CancellationTokenSource.CreateLinkedTokenSource(host.ApplicationStopping);
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _registration = host.ApplicationStarted.Register(() => ready.TrySetResult());
            Started = ready.Task;
        }

        public void Dispose()
        {
            _registration.Dispose();
            Stop.Dispose();
        }
    }

    internal GameSession? Current(string player) => _playing.GetValueOrDefault(player);
    internal Guid? Aborted(string player) => _aborted.FindId(player);

    internal Task<object> Start(NewGame game)
    {
        CheckAvailable(game.Id, game.Players);
        var started = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var session = new GameSession(game, store, options.QueueCapacity);
            Attach(session, () => StartNew(session, started));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Cannot create game {Game}", game.Id);
            foreach (var player in game.Players) _aborted[player] = game.Id;
            return CommandRouter.Reply(StartFailed);
        }
        return started.Task;
    }

    internal void Resume(Checkpoint saved)
    {
        CheckAvailable(saved.Id, saved.State.Players.Select(p => p.Player));
        var session = new GameSession(saved, store, options.QueueCapacity);
        Attach(session, () => Run(session, session.Result == null ? ReconnectWindow : Ready));
    }

    private void CheckAvailable(Guid id, IEnumerable<string> players)
    {
        Guard.State(!_host.Stop.IsCancellationRequested && !_loops.ContainsKey(id) && !players.Any(_playing.ContainsKey), "Conflicting session");
    }

    private void Attach(GameSession game, Func<Task> run)
    {
        foreach (var player in game.Players)
        {
            _aborted.Remove(player);
            _playing.Add(player, game);
        }
        _loops.Add(game.Id, Task.Run(run));
        logger.LogInformation("Game {Game} started at tick {Tick}", game.Id, game.Elapsed);
    }

    private async Task ReconnectWindow()
    {
        if (options.ReconnectSeconds == 0) return;
        await _host.Started.WaitAsync(_host.Stop.Token);
        await Task.Delay(TimeSpan.FromSeconds(options.ReconnectSeconds), _host.Stop.Token);
    }

    private static Task Ready() => Task.CompletedTask;

    private static readonly Failure StartFailed = new("match-aborted");

    private async Task StartNew(GameSession game, TaskCompletionSource<object> started)
    {
        try
        {
            await Run(game, async () =>
            {
                users.Begin(game.Id, game.Players);
                await game.Initialize();
                started.TrySetResult(new { game = game.Id });
            });
        }
        finally { started.TrySetResult(StartFailed); }
    }

    private async Task Play(GameSession game, Func<Task> prepare)
    {
        try
        {
            await prepare();
            // При переносе сохраняем частоту матча, включая старые игры на 1 Гц.
            var secondMs = (double)options.TickMilliseconds * options.TicksPerSecond;
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(secondMs / game.TicksPerSecond));
            while (game.Result == null && await timer.WaitForNextTickAsync(_host.Stop.Token))
                await game.Advance();
        }
        finally { await game.Stop(); }
    }

    private async Task Run(GameSession game, Func<Task> prepare)
    {
        try { await Play(game, prepare); }
        catch (OperationCanceledException) when (_host.Stop.IsCancellationRequested) { return; }
        catch (Exception ex)
        {
            logger.LogError(ex, "Game {Game} aborted", game.Id);
            await Close(game, _publisher.Abort(game.Id, _host.Stop.Token),
                player => _aborted[player] = game.Id);
            return;
        }

        await Close(game, _publisher.Publish(game.Id, game.Result!, _host.Stop.Token));
    }

    // Участники остаются заняты до подтверждения результата или отмены.
    private async Task Close(GameSession game, Task persistence, Action<string>? onAbort = null)
    {
        try { await persistence; }
        catch (OperationCanceledException) when (_host.Stop.IsCancellationRequested) { return; }
        catch (Exception error)
        {
            logger.LogError(error, "Game closure {Game} pending until restart", game.Id);
            return;
        }
        await Release(game, onAbort);
    }

    private async Task Release(GameSession game, Action<string>? onAbort)
    {
        await main.EnqueueAsync(() =>
        {
            foreach (var player in game.Players)
            {
                _playing.Remove(player);
                onAbort?.Invoke(player);
            }
            return true;
        });
        try { store.Delete(game.Id); users.Cleaned(game.Id); }
        catch (Exception ex) { logger.LogError(ex, "Cannot delete checkpoints {Game}", game.Id); }
        await main.EnqueueAsync(() => _loops.Remove(game.Id));
    }

    internal async Task Stop()
    {
        _host.Stop.Cancel();
        var loops = await main.EnqueueAsync(() => _loops.Values.ToArray());
        await Task.WhenAll(loops);
        _host.Dispose();
    }
}
