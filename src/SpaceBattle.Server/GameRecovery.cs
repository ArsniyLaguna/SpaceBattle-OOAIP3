namespace SpaceBattle.Server;

internal sealed class GameRecovery(ICheckpoints store, IUserRepository users, GameManager games, ILogger logger)
{
    internal void Restore()
    {
        foreach (var id in store.Ids().ToArray())
        {
            try { RestoreOne(id); }
            catch (Exception ex) { logger.LogError(ex, "Could not recover game {Game}", id); }
        }
    }

    private void RestoreOne(Guid id)
    {
        if (users.Result(id) != null || users.Aborted(id))
        {
            store.Delete(id);
            return;
        }
        foreach (var candidate in store.Candidates(id))
        {
            try
            {
                games.Resume(candidate);
                return;
            }
            catch (Exception ex) { logger.LogWarning(ex, "Rejected checkpoint of game {Game}", id); }
        }
        logger.LogError("No valid checkpoint for {Game}. Isolating files", id);
        store.Quarantine(id);
    }
}
