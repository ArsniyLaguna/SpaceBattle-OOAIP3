namespace SpaceBattle.Server;

internal static class PlayerIndex
{
    internal static Guid? FindId(this IReadOnlyDictionary<string, Guid> index, string player) =>
        index.FindId(player, static id => id);

    internal static Guid? FindId<T>(this IReadOnlyDictionary<string, T> index, string player, Func<T, Guid> id) =>
        index.TryGetValue(player, out var value) ? id(value) : null;
}
