namespace SpaceBattle.Server;

// Все изменения реестра выполняются владельцем общей очереди.
internal sealed class GameManager(CommandProcessor main, IUserRepository users, ICheckpoints store,
    ServerOptions options, ILogger logger, IHostApplicationLifetime? lifetime)
{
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
        try { Attach(new GameSession(game, store, options.QueueCapacity), started); }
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
        Attach(new GameSession(saved, store, options.QueueCapacity));
    }

    private void CheckAvailable(Guid id, IEnumerable<string> players)
    {
        if (_stop.IsCancellationRequested || _loops.ContainsKey(id) || players.Any(_playing.ContainsKey))
            throw new InvalidOperationException("Conflicting session");
    }

    private void Attach(GameSession game, TaskCompletionSource<bool>? started = null)
    {
        foreach (var player in game.Players)
        {
            _aborted.Remove(player);
            _playing.Add(player, game);
        }
        _loops.Add(game.Id, Task.Run(() => Run(game, started)));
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

    private async Task Run(GameSession game, TaskCompletionSource<bool>? started)
    {
        Exception? failure = null;
        try
        {
            if (started != null)
            {
                await game.Initialize();
                started.TrySetResult(true);
            }
            else if (game.Result == null) await ReconnectWindow();
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(options.TickMilliseconds));
            while (game.Result == null && await timer.WaitForNextTickAsync(_stop.Token))
                await game.Advance();
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
        catch (Exception ex) { failure = ex; }
        finally { await game.Stop(); }

        if (failure == null)
        {
            try
            {
                var result = game.Result!;
                users.Complete(game.Id, result, Rating.Changes(result, options.RatingStep));
                logger.LogInformation("Game {Game} finished {A}:{B}", game.Id, result.ScoreA, result.ScoreB);
            }
            catch (Exception ex) { failure = ex; }
        }
        await main.EnqueueAsync(() =>
        {
            foreach (var player in game.Players)
            {
                _playing.Remove(player);
                if (failure != null) _aborted[player] = game.Id;
            }
            return true;
        });
        started?.TrySetResult(false);
        if (failure != null)
        {
            logger.LogError(failure, "Game {Game} aborted", game.Id);
            try { users.Abort(game.Id); }
            catch (Exception ex) { logger.LogError(ex, "Cannot record abort {Game}", game.Id); }
        }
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
