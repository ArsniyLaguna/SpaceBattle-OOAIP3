namespace SpaceBattle.Server;

// Пока Complete не подтвердил запись, финальный снимок остаётся заданием на публикацию.
internal sealed class ResultPublisher(IUserRepository users, int ratingStep, ILogger logger)
{
    internal async Task Publish(Guid id, MatchResult result, CancellationToken stopping)
    {
        var changes = Rating.Changes(result, ratingStep);
        await Persist(id, () => users.Complete(id, result, changes), stopping);
        logger.LogInformation("Game {Game} finished {A}:{B}", id, result.ScoreA, result.ScoreB);
    }

    internal Task Abort(Guid id, CancellationToken stopping) =>
        Persist(id, () => users.Abort(id), stopping);

    private async Task Persist(Guid id, Action write, CancellationToken stopping)
    {
        var delay = TimeSpan.FromSeconds(1);
        while (true)
        {
            try
            {
                write();
                return;
            }
            catch (Exception ex) when (StorageError.IsTransient(ex))
            {
                logger.LogWarning(ex, "Game closure {Game} pending, retry in {Delay}", id, delay);
                await Task.Delay(delay, stopping);
                delay = TimeSpan.FromSeconds(Math.Min(30, delay.TotalSeconds * 2));
            }
        }
    }
}
