namespace SpaceBattle.Server;

internal static class PlayerIndex
{
    internal static Guid? FindId(this IReadOnlyDictionary<string, Guid> index, string player) =>
        index.TryGetValue(player, out var id) ? id : null;
}
