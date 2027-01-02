namespace SpaceBattle.Server;

internal sealed class GameRecovery(ICheckpoints store, IUserRepository users, GameManager games, ILogger logger, CommandProcessor main, Rooms rooms)
{
    private static readonly TimeSpan RecoveryWindow = TimeSpan.FromSeconds(15);
    private readonly HashSet<string> _claimed = [];
    internal void Claim(string[] players)
    {
        if (_retries.Count > 0) _claimed.UnionWith(players);
    }

    private readonly CancellationTokenSource _stop = new();
    private readonly List<Task> _cleanup = [];
    private readonly Dictionary<Guid, Task> _retries = [];
    private readonly Dictionary<string, Guid> _waiting = new();

    internal Guid? Pending(string player) => _waiting.FindId(player);
    internal bool Reserved(string player) => _waiting.ContainsKey(player);

    internal async Task Stop()
    {
        _stop.Cancel();
        await Task.WhenAll(await main.EnqueueAsync(() => _retries.Values.ToArray()));
        await Task.WhenAll(_cleanup);
        _stop.Dispose();
    }

    internal void Restore()
    {
        var ids = store.Ids().Concat(users.ActiveGames.Keys).ToHashSet();
        users.ReconcileSnapshots(ids);
        foreach (var id in ids)
        {
            if (users.Closed(id))
            {
                _cleanup.Add(Task.Run(() => CleanClosed(id)));
                continue;
            }
            try { Resume(id, ReadOpenGame(id)); }
            catch (Exception ex) when (StorageError.IsRecoveryUnavailable(ex))
            {
                logger.LogWarning(ex, "Waiting for storage of {Game}", id);
                string[] players;
                try
                {
                    players = users.ActiveGames.TryGetValue(id, out var roster)
                        ? roster.ToArray()
                        : store.Members(id).Where(p => !string.IsNullOrEmpty(p)).ToArray();
                }
                catch (Exception error)
                {
                    logger.LogError(error, "Cannot identify players of {Game}", id);
                    players = [];
                }
                foreach (var player in players) _waiting[player] = id;
                _retries.Add(id, Task.Run(() => Retry(id, players)));
            }
        }
    }

    private async Task Retry(Guid id, string[] players)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var expired = false;
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), _stop.Token);
                expired |= clock.Elapsed >= RecoveryWindow;
                var candidates = expired ? [] : ReadOpenGame(id);
                if (!expired)
                    expired = await main.EnqueueAsync(() =>
                    {
                        // Состав мог выясниться после входа игрока в другую комнату.
                        if (clock.Elapsed >= RecoveryWindow || candidates.Any(c => c.State.Players.Any(p =>
                            _claimed.Contains(p.Player) || rooms.Contains(p.Player) || games.Current(p.Player) != null)))
                            return true;
                        Resume(id, candidates);
                        return false;
                    });
                if (expired) users.Abort(id);
                await main.EnqueueAsync(() =>
                {
                    if (expired) ScheduleQuarantine(id);
                    _retries.Remove(id);
                    if (_retries.Count == 0) _claimed.Clear();
                    foreach (var player in players)
                        if (_waiting.GetValueOrDefault(player) == id) _waiting.Remove(player);
                    return true;
                });
                return;
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
            catch (Exception ex) when (StorageError.IsRecoveryUnavailable(ex))
            {
                logger.LogDebug(ex, "Still waiting for {Game}", id);
            }
        }
    }

    // Уже закрытому матчу нужна только очистка, даже если его снимки нечитаемы.
    private Checkpoint[] ReadOpenGame(Guid id)
    {
        if (users.Closed(id)) return [];
        var candidates = store.Candidates(id).ToArray();
        if (candidates.Length == 0 && users.ActiveGames.ContainsKey(id) && !store.Ids().Contains(id))
            throw new IOException("Missing game files");
        return candidates;
    }

    // Закрытый матч не резервирует игроков. Удаление выполняется вне общей очереди.
    private async Task CleanClosed(Guid id, bool quarantine = false)
    {
        var delay = 1;
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                if (quarantine) store.Quarantine(id);
                else store.Delete(id);
                users.Cleaned(id);
                return;
            }
            catch (Exception ex) when (StorageError.IsRecoveryUnavailable(ex))
            {
                logger.LogWarning(ex, "Cleanup of {Game} deferred for {Delay}s", id, delay);
                try { await Task.Delay(TimeSpan.FromSeconds(delay), _stop.Token); }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
                delay = Math.Min(30, delay * 2);
            }
        }
    }

    private void ScheduleQuarantine(Guid id) => _cleanup.Add(Task.Run(() => CleanClosed(id, quarantine: true)));

    private void Resume(Guid id, Checkpoint[] candidates)
    {
        foreach (var candidate in candidates)
        {
            try
            {
                Guard.Data(candidate.State.Players.All(p => users.ContainsPlayer(p.Player)), "Unknown player in checkpoint");
                var roster = candidate.State.Players.Select(p => p.Player).ToHashSet();
                if (users.ActiveGames.TryGetValue(id, out var expected))
                    Guard.Data(roster.SetEquals(expected), "Wrong game roster");
                Guard.Data(!users.ActiveGames.Any(pair => pair.Key != id && roster.Overlaps(pair.Value)), "Conflicting game");
                if (!users.ActiveGames.ContainsKey(id)) users.Begin(id, roster.ToArray());
                games.Resume(candidate);
                Claim(roster.ToArray());
                return;
            }
            catch (Exception ex) when (!StorageError.IsTransient(ex)) { logger.LogWarning(ex, "Rejected checkpoint of game {Game}", id); }
        }
        logger.LogError("No valid checkpoint for {Game}. Isolating files", id);
        users.Abort(id);
        ScheduleQuarantine(id);
    }
}
