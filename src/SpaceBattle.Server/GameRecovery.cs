namespace SpaceBattle.Server;

internal sealed class GameRecovery(ICheckpoints store, IUserRepository users, GameManager games, ILogger logger)
{
    internal void Restore()
    {
        var ids = store.Ids().ToHashSet();
        users.ReconcileSnapshots(ids);
        foreach (var id in ids)
        {
            try { RestoreOne(id); }
            catch (Exception ex) { logger.LogError(ex, "Could not recover game {Game}", id); }
        }
    }

    private void RestoreOne(Guid id)
    {
        if (users.Closed(id))
        {
            store.Delete(id);
            users.Cleaned(id);
            return;
        }
        foreach (var candidate in store.Candidates(id))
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
