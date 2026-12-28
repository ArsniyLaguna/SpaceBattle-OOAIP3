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

internal static class OptionalFile
{
    // Только отсутствие файла разрешает резервный путь. Ошибки обработки идут вызывающему коду.
    internal static TResult Read<T, TResult>(string path, Func<string, T> read,
        Func<T, TResult> found, Func<TResult> missing)
    {
        T data;
        try { data = read(path); }
        catch (FileNotFoundException) { return missing(); }
        catch (DirectoryNotFoundException) { return missing(); }
        return found(data);
    }
}

internal static class StorageError
{
    internal static bool IsTransient(Exception error) => error is IOException or UnauthorizedAccessException;

    internal static bool IsRecoveryUnavailable(Exception error) => IsTransient(error) || error is NotSupportedException;
}

// Решение об обработке матча принимает владелец очереди либо писатель под блокировкой.
internal static class GameStatus
{
    internal static void ProcessGame(this IUserRepository users, Guid id, Action open, Action closed)
    {
        if (users.Closed(id))
        {
            closed();
            return;
        }
        open();
    }
}

// Записи последовательны. Читатели видят только полностью сохранённую версию.
public sealed class JsonUsers(string directory, int recentResults = ServerOptions.DefaultRecentResults) : IUserRepository
{
    private sealed record Data(Dictionary<string, Profile> Users, Dictionary<Guid, MatchResult> Results,
        HashSet<Guid>? Aborted = null, HashSet<Guid>? PendingCleanup = null)
    {
        // У старых файлов может отсутствовать список ожидающих очистки матчей.
        internal HashSet<Guid> Pending => PendingCleanup ?? [];
    }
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
            var pending = new HashSet<Guid>(data.Pending);
            pending.UnionWith(data.Aborted ?? []);
            pending.UnionWith(data.Results.Keys);
            var recent = data.Results.TakeLast(recentResults).ToDictionary();
            var users = data.Users.ToDictionary(p => p.Key, p => RetainedProfile(Normalized(p.Value), recent));
            return new(users, recent, PendingCleanup: pending);
        }
        catch (FileNotFoundException)
        {
            var matches = Path.Combine(Path.GetDirectoryName(file)!, "matches");
            Guard.Data(!(Directory.Exists(matches) && Directory.EnumerateFiles(matches, "*.json").Any()), "Missing users.json for active games");
            return new([], [], PendingCleanup: []);
        }
    }

    private static Profile RetainedProfile(Profile profile, IReadOnlyDictionary<Guid, MatchResult> results) =>
        profile.LastGame is Guid last && !results.ContainsKey(last) ? profile with { LastGame = null } : profile;

    // Старые профили не содержат имени. Оно выводится из идентификатора, чтобы ничего не выдумывать.
    private static Profile Normalized(Profile profile) =>
        string.IsNullOrEmpty(profile.Name) ? profile with { Name = DisplayName.Default(profile.Id) } : profile;

    private static void Validate(Data data)
    {
        Guard.Data(data is { Users: not null, Results: not null }, "Missing users or results");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (hash, profile) in data.Users)
        {
            const string invalid = "Invalid user profile";
            Guard.Data(hash.Length == 64 && hash.All(Uri.IsHexDigit), invalid);
            Guard.Data(profile is { Rating: >= 0 }, invalid);
            Guard.Data(Guid.TryParseExact(profile.Id, "N", out _) && ids.Add(profile.Id), invalid);
            Guard.Data(string.IsNullOrEmpty(profile.Name) || DisplayName.IsValid(profile.Name), invalid);
        }
        foreach (var (id, result) in data.Results)
        {
            Guard.Data(id != Guid.Empty && result is { Players: not null, ScoreA: >= 0, ScoreB: >= 0 },
                "Invalid match result");
            Guard.Data(result.Players.All(p => p is { Kills: >= 0, Deaths: >= 0 } && ids.Contains(p.Player)),
                "Invalid match result");
        }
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
            return this.WithProfile(tokenHash, current =>
            {
                var renamed = current with { Name = DisplayName.For(current.Id, name) };
                Commit(_data with { Users = new(_data.Users) { [tokenHash] = renamed } });
                return renamed;
            });
        }
    }

    public bool Closed(Guid game)
    {
        var data = _data;
        return data.Results.ContainsKey(game) || data.Pending.Contains(game);
    }

    public void Abort(Guid game) => CloseOnce(game, static data => data);

    private void CloseOnce(Guid game, Func<Data, Data> finish)
    {
        lock (_writer)
        {
            this.ProcessGame(game, open: () =>
            {
                var next = finish(_data);
                Commit(next with { PendingCleanup = new(_data.Pending) { game } });
            }, closed: static () => { });
        }
    }

    public void ReconcileSnapshots(IReadOnlySet<Guid> remaining)
    {
        lock (_writer)
            _data = _data with { PendingCleanup = _data.Pending.Where(remaining.Contains).ToHashSet() };
    }

    // После удаления снимков отметка не нужна. На диск изменение попадёт со следующей записью.
    public void Cleaned(Guid game)
    {
        lock (_writer)
        {
            var pending = new HashSet<Guid>(_data.Pending);
            pending.Remove(game);
            _data = _data with { PendingCleanup = pending };
        }
    }

    public void Complete(Guid game, MatchResult result, IReadOnlyDictionary<string, int> changes) =>
        CloseOnce(game, data =>
        {
            var results = data.Results.TakeLast(recentResults - 1).ToDictionary();
            results.Add(game, result);
            var scores = new Dictionary<string, int>(changes);
            var users = data.Users.ToDictionary(pair => pair.Key, pair => Update(pair.Value));
            Guard.Data(scores.Count == 0, "Unknown player");
            return data with { Users = users, Results = results };

            Profile Update(Profile profile) => scores.Remove(profile.Id, out var delta)
                ? profile with { Rating = Math.Max(0, checked(profile.Rating + delta)), LastGame = game }
                : RetainedProfile(profile, results);
        });

    private void Commit(Data next)
    {
        Validate(next);
        AtomicJson.Write(_path, next);
        _data = next;
    }
}
