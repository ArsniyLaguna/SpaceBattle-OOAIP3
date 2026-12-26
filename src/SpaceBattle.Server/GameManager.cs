namespace SpaceBattle.Server;

// Все изменения реестра выполняются владельцем общей очереди.
internal sealed class GameManager(CommandProcessor main, IUserRepository users, ICheckpoints store,
    ServerOptions options, ILogger logger, IHostApplicationLifetime? lifetime)
{
    private readonly ResultPublisher _publisher = new(users, options.RatingStep, logger);
    private readonly Dictionary<string, GameSession> _playing = [];
    private readonly Dictionary<string, Guid> _aborted = [];
    private readonly Dictionary<Guid, Task> _loops = [];
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(
        lifetime?.ApplicationStopping ?? CancellationToken.None);

    internal GameSession? Current(string player) => _playing.GetValueOrDefault(player);
    internal Guid? Aborted(string player) => _aborted.TryGetValue(player, out var game) ? game : null;

    internal Task<bool> Start(NewGame game)
    {
        CheckAvailable(game.Id, game.Players);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var session = new GameSession(game, store, options.QueueCapacity);
            Attach(session, () => StartNew(session, started));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Cannot create game {Game}", game.Id);
            foreach (var player in game.Players) _aborted[player] = game.Id;
            return Task.FromResult(false);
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
        if (_stop.IsCancellationRequested || _loops.ContainsKey(id) || players.Any(_playing.ContainsKey))
            throw new InvalidOperationException("Conflicting session");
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
        if (lifetime != null)
        {
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = lifetime.ApplicationStarted.Register(() => ready.TrySetResult());
            await ready.Task.WaitAsync(_stop.Token);
        }
        await Task.Delay(TimeSpan.FromSeconds(options.ReconnectSeconds), _stop.Token);
    }

    private static Task Ready() => Task.CompletedTask;

    private async Task StartNew(GameSession game, TaskCompletionSource<bool> started)
    {
        try
        {
            await Run(game, async () =>
            {
                await game.Initialize();
                started.TrySetResult(true);
            });
        }
        finally { started.TrySetResult(false); }
    }

    private async Task Play(GameSession game)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(options.TickMilliseconds));
        while (game.Result == null && await timer.WaitForNextTickAsync(_stop.Token))
            await game.Advance();
    }

    private async Task PrepareAndPlay(GameSession game, Func<Task> prepare)
    {
        try
        {
            await prepare();
            await Play(game);
        }
        finally { await game.Stop(); }
    }

    private async Task Run(GameSession game, Func<Task> prepare)
    {
        try { await PrepareAndPlay(game, prepare); }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
        catch (Exception ex)
        {
            logger.LogError(ex, "Game {Game} aborted", game.Id);
            try { users.Abort(game.Id); }
            catch (Exception error) { logger.LogError(error, "Cannot record abort {Game}", game.Id); }
            await Release(game, player => _aborted[player] = game.Id);
            return;
        }

        try { await _publisher.Publish(game.Id, game.Result!, _stop.Token); }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
        catch (Exception ex)
        {
            // До восстановления нельзя перезаписать последний результат участников новым матчем.
            logger.LogError(ex, "Result {Game} pending until restart", game.Id);
            return;
        }
        logger.LogInformation("Game {Game} finished {A}:{B}", game.Id, game.Result!.ScoreA, game.Result.ScoreB);
        await Release(game);
    }

    private async Task Release(GameSession game, Action<string>? onAbort = null)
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
        _stop.Cancel();
        var loops = await main.EnqueueAsync(() => _loops.Values.ToArray());
        await Task.WhenAll(loops);
        _stop.Dispose();
    }
}
