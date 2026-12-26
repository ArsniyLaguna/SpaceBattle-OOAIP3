namespace SpaceBattle.Server;

// Пока Complete не подтвердил запись, финальный снимок остаётся заданием на публикацию.
internal sealed class ResultPublisher(IUserRepository users, int ratingStep, ILogger logger)
{
    internal async Task Publish(Guid id, MatchResult result, CancellationToken stopping)
    {
        var changes = Rating.Changes(result, ratingStep);
        var delay = TimeSpan.FromSeconds(1);
        while (true)
        {
            try
            {
                users.Complete(id, result, changes);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Result {Game} pending, retry in {Delay}", id, delay);
                await Task.Delay(delay, stopping);
                delay = TimeSpan.FromSeconds(Math.Min(30, delay.TotalSeconds * 2));
            }
        }
    }
}
