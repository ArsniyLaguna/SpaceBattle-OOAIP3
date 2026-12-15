using System.Text.Json;

namespace SpaceBattle.Server;

internal static class AtomicJson
{
    internal static void Write<T>(string path, T data)
    {
        var temp = path + ".tmp";
        using (var file = File.Create(temp))
        {
            JsonSerializer.Serialize(file, data);
            file.Flush(true);
        }
        File.Move(temp, path, true);
    }
}

// Доступ сериализован общей очередью сервера. Публикуем копию только после успешной записи.
public sealed class JsonUsers(string directory) : IUserRepository
{
    private sealed record Data(Dictionary<string, Profile> Users, Dictionary<Guid, MatchResult> Results, HashSet<Guid>? Aborted = null);
    private readonly string _path = Path.Combine(directory, "users.json");
    private Data _data = Read(Path.Combine(directory, "users.json"));

    private static Data Read(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return File.Exists(file) ? JsonSerializer.Deserialize<Data>(File.ReadAllBytes(file))
            ?? throw new InvalidDataException() : new([], []);
    }

    public Profile? Find(string tokenHash) => _data.Users.GetValueOrDefault(tokenHash);
    public MatchResult? Result(Guid game) => _data.Results.GetValueOrDefault(game);

    public Profile Register(string tokenHash, int initialRating)
    {
        var profile = new Profile(Guid.NewGuid().ToString("N"), initialRating);
        var users = new Dictionary<string, Profile>(_data.Users) { { tokenHash, profile } };
        Commit(_data with { Users = users });
        return profile;
    }

    public bool Aborted(Guid game) => _data.Aborted?.Contains(game) == true;
    public void Abort(Guid game)
    {
        if (Result(game) == null && !Aborted(game))
            Commit(_data with { Aborted = new HashSet<Guid>(_data.Aborted ?? []) { game } });
    }

    public void Complete(Guid game, MatchResult result, IReadOnlyDictionary<string, int> changes)
    {
        if (Result(game) != null || Aborted(game)) return;
        var users = new Dictionary<string, Profile>(_data.Users);
        var scores = new Dictionary<string, int>(changes);
        foreach (var (key, profile) in _data.Users)
        {
            if (!scores.Remove(profile.Id, out var delta)) continue;
            users[key] = profile with { Rating = Math.Max(0, checked(profile.Rating + delta)), LastGame = game };
        }
        if (scores.Count != 0) throw new InvalidDataException("Unknown player");
        Commit(_data with { Users = users, Results = new(_data.Results) { [game] = result } });
    }

    private void Commit(Data next)
    {
        AtomicJson.Write(_path, next);
        _data = next;
    }
}
