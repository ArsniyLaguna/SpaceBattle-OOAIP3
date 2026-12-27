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

internal static class StorageError
{
    internal static bool IsTransient(Exception error) => error is IOException or UnauthorizedAccessException;

    internal static bool IsRecoveryUnavailable(Exception error) => IsTransient(error) || error is NotSupportedException;
}

// Записи последовательны. Читатели видят только полностью сохранённую версию.
public sealed class JsonUsers(string directory, int recentResults = ServerOptions.DefaultRecentResults) : IUserRepository
{
    private sealed record Data(Dictionary<string, Profile> Users, Dictionary<Guid, MatchResult> Results,
        HashSet<Guid>? Aborted = null, HashSet<Guid>? PendingCleanup = null);
    private readonly object _writer = new();
    private readonly string _path = Path.Combine(directory, "users.json");
    private volatile Data _data = Read(Path.Combine(directory, "users.json"), recentResults);

    private static Data Read(string file, int recentResults)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(recentResults);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        try
        {
            var data = JsonSerializer.Deserialize<Data>(File.ReadAllBytes(file)) ?? throw new InvalidDataException();
            Validate(data);
            // Старый формат хранил все результаты и отдельный список отмен.
            var pending = new HashSet<Guid>(data.PendingCleanup ?? []);
            pending.UnionWith(data.Aborted ?? []);
            pending.UnionWith(data.Results.Keys);
            var recent = data.Results.TakeLast(recentResults).ToDictionary();
            var users = data.Users.ToDictionary(p => p.Key, p => RetainedProfile(p.Value, recent));
            return new(users, recent, PendingCleanup: pending);
        }
        catch (FileNotFoundException)
        {
            var matches = Path.Combine(Path.GetDirectoryName(file)!, "matches");
            if (Directory.Exists(matches) && Directory.EnumerateFiles(matches, "*.json").Any())
                throw new InvalidDataException("Missing users.json for active games");
            return new([], []);
        }
    }

    private static Profile RetainedProfile(Profile profile, IReadOnlyDictionary<Guid, MatchResult> results)
    {
        var named = Normalized(profile);
        return named.LastGame is Guid last && !results.ContainsKey(last) ? named with { LastGame = null } : named;
    }

    // Старые профили не содержат имени. Оно выводится из идентификатора, чтобы ничего не выдумывать.
    private static Profile Normalized(Profile profile) =>
        string.IsNullOrEmpty(profile.Name) ? profile with { Name = DisplayName.Default(profile.Id) } : profile;

    private static void Validate(Data data)
    {
        if (data.Users == null || data.Results == null) throw new InvalidDataException("Missing users or results");
        var ids = new HashSet<string>();
        foreach (var (hash, profile) in data.Users)
            if (hash.Length != 64 || !hash.All(Uri.IsHexDigit) || profile == null || profile.Rating < 0 ||
                !Guid.TryParseExact(profile.Id, "N", out _) || !ids.Add(profile.Id) ||
                (profile.Name is { Length: > 0 } name && !DisplayName.IsValid(name)))
                throw new InvalidDataException("Invalid user profile");
        foreach (var (id, result) in data.Results)
            if (id == Guid.Empty || result?.Players == null || result.ScoreA < 0 || result.ScoreB < 0 ||
                result.Players.Any(p => p == null || !ids.Contains(p.Player) || p.Kills < 0 || p.Deaths < 0))
                throw new InvalidDataException("Invalid match result");
    }

    public Profile? Find(string tokenHash) => _data.Users.GetValueOrDefault(tokenHash);
    public bool ContainsPlayer(string id) => _data.Users.Values.Any(p => p.Id == id);
    public MatchResult? Result(Guid game) => _data.Results.GetValueOrDefault(game);

    public Profile Register(string tokenHash, int initialRating, string? name = null)
    {
        lock (_writer)
        {
            var id = Guid.NewGuid().ToString("N");
            var profile = new Profile(id, initialRating, Name: DisplayName.For(id, name));
            Commit(_data with { Users = new(_data.Users) { { tokenHash, profile } } });
            return profile;
        }
    }

    public Profile? Rename(string tokenHash, string name)
    {
        lock (_writer)
        {
            var current = _data.Users.GetValueOrDefault(tokenHash);
            if (current is null) return null;
            var renamed = Normalized(current) with { Name = DisplayName.For(current.Id, name) };
            Commit(_data with { Users = new(_data.Users) { [tokenHash] = renamed } });
            return renamed;
        }
    }

    public bool Closed(Guid game)
    {
        var data = _data;
        return data.Results.ContainsKey(game) || data.PendingCleanup?.Contains(game) == true;
    }

    public void Abort(Guid game)
    {
        lock (_writer)
            if (!Closed(game)) Commit(_data with { PendingCleanup = new(_data.PendingCleanup ?? []) { game } });
    }

    public void ReconcileSnapshots(IReadOnlySet<Guid> remaining)
    {
        lock (_writer)
            _data = _data with { PendingCleanup = (_data.PendingCleanup ?? []).Where(remaining.Contains).ToHashSet() };
    }

    // После удаления снимков отметка не нужна. На диск изменение попадёт со следующей записью.
    public void Cleaned(Guid game)
    {
        lock (_writer)
        {
            var pending = new HashSet<Guid>(_data.PendingCleanup ?? []);
            pending.Remove(game);
            _data = _data with { PendingCleanup = pending };
        }
    }

    public void Complete(Guid game, MatchResult result, IReadOnlyDictionary<string, int> changes)
    {
        lock (_writer)
        {
            if (Closed(game)) return;
            var users = new Dictionary<string, Profile>(_data.Users);
            var results = _data.Results.TakeLast(recentResults - 1).ToDictionary();
            results.Add(game, result);
            var scores = new Dictionary<string, int>(changes);
            foreach (var (key, profile) in _data.Users)
            {
                if (scores.Remove(profile.Id, out var delta))
                    users[key] = profile with { Rating = Math.Max(0, checked(profile.Rating + delta)), LastGame = game };
                else
                    users[key] = RetainedProfile(profile, results);
            }
            if (scores.Count != 0) throw new InvalidDataException("Unknown player");
            Commit(_data with { Users = users, Results = results, PendingCleanup = new(_data.PendingCleanup ?? []) { game } });
        }
    }

    private void Commit(Data next)
    {
        Validate(next);
        AtomicJson.Write(_path, next);
        _data = next;
    }
}
