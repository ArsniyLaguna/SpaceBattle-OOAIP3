using System.Security.Cryptography;
using System.Text;

namespace SpaceBattle.Server;

public sealed class Connection(string player, string tokenHash)
{
    public string Player { get; } = player;
    internal string TokenHash { get; } = tokenHash;
    private readonly CancellationTokenSource _closed = new();
    internal CancellationToken ClosedToken => _closed.Token;
    internal bool Closed => _closed.IsCancellationRequested;
    internal void Close() => _closed.Cancel();
}

internal static class ProfileLookup
{
    // Неизвестный токен не должен менять ни профиль, ни активное соединение.
    internal static T? WithProfile<T>(this IUserRepository users, string hash, Func<Profile, T> apply)
    {
        var user = users.Find(hash);
        if (user is null) return default;
        return apply(user);
    }
}

internal sealed class Connections(IUserRepository users, int initialRating)
{
    private readonly Dictionary<string, Connection> _active = [];
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    internal string Register(string? name = null)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        users.Register(Hash(token), initialRating, name);
        return token;
    }

    internal (Connection? Link, Connection? Previous) Connect(string token)
    {
        var hash = Hash(token);
        return users.WithProfile<(Connection?, Connection?)>(hash, user =>
        {
            var previous = _active.GetValueOrDefault(user.Id);
            var link = new Connection(user.Id, hash);
            _active[user.Id] = link;
            return (link, previous);
        });
    }

    internal bool Current(Connection link) => _active.GetValueOrDefault(link.Player) == link;

    internal bool Disconnect(Connection link)
    {
        // Удаляем только эту связь, даже если игрок уже успел подключиться заново.
        ICollection<KeyValuePair<string, Connection>> entries = _active;
        return entries.Remove(new(link.Player, link));
    }
}
