namespace SpaceBattle.Server;

internal sealed class GameRecovery(ICheckpoints store, IUserRepository users, GameManager games, ILogger logger, CommandProcessor main)
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Dictionary<Guid, (Task Retry, int PlayerCount)> _retries = [];
    private readonly Dictionary<string, Guid> _waiting = new();

    internal Guid? Pending(string player) => _waiting.FindId(player);
    internal bool Reserved(string player) => _waiting.ContainsKey(player) || _retries.Values.Any(retry => retry.PlayerCount == 0);

    internal async Task Stop()
    {
        _stop.Cancel();
        await Task.WhenAll(await main.EnqueueAsync(() => _retries.Values.Select(item => item.Retry).ToArray()));
        _stop.Dispose();
    }

    internal void Restore()
    {
        var ids = store.Ids().ToHashSet();
        users.ReconcileSnapshots(ids);
        foreach (var id in ids)
        {
            try { RestoreOne(id, store.Candidates(id).ToArray()); }
            catch (Exception ex) when (StorageError.IsRecoveryUnavailable(ex))
            {
                logger.LogWarning(ex, "Waiting for storage of {Game}", id);
                string[] players;
                try { players = store.Members(id); }
                catch (Exception error)
                {
                    logger.LogError(error, "Cannot identify players of {Game}", id);
                    players = [];
                }
                foreach (var player in players) _waiting[player] = id;
                _retries.Add(id, (Task.Run(() => Retry(id, players)), players.Length));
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
                    _retries.Remove(id);
                    foreach (var player in players) _waiting.Remove(player);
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

    private void RestoreOne(Guid id, Checkpoint[] candidates) =>
        users.ProcessGame(id, open: () => Resume(id, candidates), closed: () =>
        {
            store.Delete(id);
            users.Cleaned(id);
        });

    private void Resume(Guid id, Checkpoint[] candidates)
    {
        foreach (var candidate in candidates)
        {
            try
            {
                Guard.Data(candidate.State.Players.All(p => users.ContainsPlayer(p.Player)), "Unknown player in checkpoint");
                games.Resume(candidate);
                return;
            }
            catch (Exception ex) { logger.LogWarning(ex, "Rejected checkpoint of game {Game}", id); }
        }
        logger.LogError("No valid checkpoint for {Game}. Isolating files", id);
        store.Quarantine(id);
    }
}
