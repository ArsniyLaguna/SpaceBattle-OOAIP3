namespace SpaceBattle.Server;

// Все изменения реестра выполняются владельцем общей очереди.
internal sealed class GameManager(CommandProcessor main, IUserRepository users, ICheckpoints store,
    ServerOptions options, ILogger logger)
{
    private readonly Dictionary<string, GameSession> _playing = [];
    private readonly Dictionary<string, Guid> _aborted = [];
    private readonly Dictionary<Guid, Task> _loops = [];
    private readonly CancellationTokenSource _stop = new();

    internal GameSession? Current(string player) => _playing.GetValueOrDefault(player);
    internal Guid? Aborted(string player) => _aborted.TryGetValue(player, out var game) ? game : null;

    internal bool Start(NewGame game)
    {
        CheckAvailable(game.Id, game.Players);
        GameSession session;
        try { session = new GameSession(game, store, options.QueueCapacity); }
        catch (Exception ex)
        {
            Abort(game.Id, game.Players, ex);
            Delete(game.Id);
            return false;
        }
        Attach(session);
        return true;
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

    private void Attach(GameSession game)
    {
        foreach (var player in game.Players)
        {
            _aborted.Remove(player);
            _playing.Add(player, game);
        }
        _loops.Add(game.Id, Run(game));
        logger.LogInformation("Game {Game} started at tick {Tick}", game.Id, game.Elapsed);
    }

    private async Task Run(GameSession game)
    {
        Exception? failure = null;
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(options.TickMilliseconds));
            while (game.Result == null && await timer.WaitForNextTickAsync(_stop.Token))
                if (await game.Advance()) break;
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
        catch (Exception ex) { failure = ex; }
        finally { await game.Stop(); }
        await main.EnqueueAsync(() =>
        {
            Finish(game, failure);
            return true;
        });
    }

    private void Finish(GameSession game, Exception? failure)
    {
        // Сначала освобождаем всех, даже если отказали оба хранилища.
        foreach (var player in game.Players) _playing.Remove(player);
        _loops.Remove(game.Id);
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
        if (failure != null) Abort(game.Id, game.Players, failure);
        Delete(game.Id);
    }

    private void Abort(Guid id, string[] players, Exception failure)
    {
        logger.LogError(failure, "Game {Game} aborted", id);
        foreach (var player in players) _aborted[player] = id;
        try { users.Abort(id); }
        catch (Exception ex) { logger.LogError(ex, "Cannot record abort {Game}", id); }
    }

    private void Delete(Guid id)
    {
        try { store.Delete(id); }
        catch (Exception ex) { logger.LogError(ex, "Cannot delete checkpoints {Game}", id); }
    }

    internal async Task Stop()
    {
        _stop.Cancel();
        var loops = await main.EnqueueAsync(() => _loops.Values.ToArray());
        await Task.WhenAll(loops);
        _stop.Dispose();
    }
}
