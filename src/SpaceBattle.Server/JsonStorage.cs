using System.Text.Json;
using System.Security.Cryptography;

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
    private sealed record Data(Dictionary<string, Profile> Users, Dictionary<Guid, MatchResult> Results);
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
        Commit(new(users, _data.Results));
        return profile;
    }

    public void Complete(Guid game, MatchResult result, int step)
    {
        if (Result(game) != null) return;
        var users = new Dictionary<string, Profile>(_data.Users);
        var scores = result.Players.ToDictionary(p => p.Player);
        foreach (var (key, profile) in _data.Users)
        {
            if (!scores.Remove(profile.Id, out var player)) continue;
            var delta = result.Winner == null ? 0 : result.Winner == player.Team ? step : -step;
            users[key] = profile with { Rating = Math.Max(0, checked(profile.Rating + delta)), LastGame = game };
        }
        if (scores.Count != 0) throw new InvalidDataException("Unknown player");
        Commit(new(users, new(_data.Results) { [game] = result }));
    }

    private void Commit(Data next)
    {
        AtomicJson.Write(_path, next);
        _data = next;
    }
}

public sealed class JsonCheckpoints : ICheckpoints
{
    private sealed record Envelope(int Version, byte[] Payload, string Digest);
    private readonly string _directory;
    public JsonCheckpoints(string directory)
    {
        _directory = Path.Combine(directory, "matches");
        Directory.CreateDirectory(_directory);
    }

    private string Slot(Guid id, int index) => Path.Combine(_directory, $"{id}.{index}.json");

    public void Save(Replay replay)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(replay);
        AtomicJson.Write(Slot(replay.Id, replay.Ticks.Count % 2),
            new Envelope(1, bytes, Convert.ToHexString(SHA256.HashData(bytes))));
    }

    private static Replay? Read(string file)
    {
        try
        {
            var entry = JsonSerializer.Deserialize<Envelope>(File.ReadAllBytes(file));
            if (entry is not { Version: 1, Payload: not null } ||
                Convert.ToHexString(SHA256.HashData(entry.Payload)) != entry.Digest) return null;
            return JsonSerializer.Deserialize<Replay>(entry.Payload);
        }
        catch (JsonException) { return null; }
    }

    public IEnumerable<Replay> Load()
    {
        foreach (var group in Directory.GetFiles(_directory, "*.json").GroupBy(f => Path.GetFileName(f).Split('.')[0]))
            yield return group.Select(Read).OfType<Replay>().Where(r => r.Id.ToString() == group.Key)
                .MaxBy(r => r.Ticks.Count) ?? throw new InvalidDataException($"No valid checkpoint for {group.Key}");
    }

    public void Delete(Guid id)
    {
        File.Delete(Slot(id, 0));
        File.Delete(Slot(id, 1));
    }
}
