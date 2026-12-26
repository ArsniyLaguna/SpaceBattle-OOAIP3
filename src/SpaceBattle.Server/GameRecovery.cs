namespace SpaceBattle.Server;

internal sealed class GameRecovery(ICheckpoints store, IUserRepository users, GameManager games, ILogger logger, CommandProcessor main)
{
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Task> _retries = [];
    private readonly Dictionary<string, Guid> _waiting = new();
    private readonly HashSet<Guid> _unknown = [];

    internal Guid? Pending(string player) => _waiting.TryGetValue(player, out var id) ? id : null;
    internal bool Reserved(string player) => _unknown.Count > 0 || _waiting.ContainsKey(player);

    internal async Task Stop()
    {
        _stop.Cancel();
        await Task.WhenAll(await main.EnqueueAsync(() => _retries.ToArray()));
        _stop.Dispose();
    }

    internal void Restore()
    {
        var ids = store.Ids().ToHashSet();
        users.ReconcileSnapshots(ids);
        foreach (var id in ids)
        {
            try { RestoreOne(id, store.Candidates(id).ToArray()); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                logger.LogWarning(ex, "Waiting for storage of {Game}", id);
                string[] players;
                try { players = store.Members(id); }
                catch (Exception error)
                {
                    logger.LogError(error, "Cannot identify players of {Game}", id);
                    players = [];
                }
                if (players.Length == 0) _unknown.Add(id);
                foreach (var player in players) _waiting[player] = id;
                _retries.Add(Task.Run(() => Retry(id, players)));
            }
        }
    }

    private async Task Retry(Guid id, string[] players)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), _stop.Token);
                var candidates = store.Candidates(id).ToArray();
                await main.EnqueueAsync(() =>
                {
                    RestoreOne(id, candidates);
                    _unknown.Remove(id);
                    foreach (var player in players) _waiting.Remove(player);
                    return true;
                });
                return;
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                logger.LogDebug(ex, "Still waiting for {Game}", id);
            }
        }
    }

    private void RestoreOne(Guid id, Checkpoint[] candidates)
    {
        if (users.Closed(id))
        {
            store.Delete(id);
            users.Cleaned(id);
            return;
        }
        foreach (var candidate in candidates)
        {
            try
            {
                if (candidate.State.Players.Any(p => !users.ContainsPlayer(p.Player)))
                    throw new InvalidDataException("Unknown player in checkpoint");
                games.Resume(candidate);
                return;
            }
            catch (Exception ex) { logger.LogWarning(ex, "Rejected checkpoint of game {Game}", id); }
        }
        logger.LogError("No valid checkpoint for {Game}. Isolating files", id);
        store.Quarantine(id);
    }
}
