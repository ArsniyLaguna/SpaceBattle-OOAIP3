using System.Security.Cryptography;
using System.Text;

namespace SpaceBattle.Server;

public sealed class Connection(string player, string tokenHash)
{
    public string Player { get; } = player;
    internal string TokenHash { get; } = tokenHash;
    private volatile bool _closed;
    internal bool Closed => _closed;
    internal void Close() => _closed = true;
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

    internal Connection? Connect(string token, out Connection? previous)
    {
        previous = null;
        var hash = Hash(token);
        var user = users.Find(hash);
        if (user == null) return null;
        previous = _active.GetValueOrDefault(user.Id);
        previous?.Close();
        return _active[user.Id] = new Connection(user.Id, hash);
    }

    internal bool Current(Connection link) => _active.GetValueOrDefault(link.Player) == link;

    internal bool Disconnect(Connection link)
    {
        // Удаляем только эту связь, даже если игрок уже успел подключиться заново.
        ICollection<KeyValuePair<string, Connection>> entries = _active;
        return entries.Remove(new(link.Player, link));
    }
}
