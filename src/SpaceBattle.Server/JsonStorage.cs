using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SpaceBattle.Server;

internal static class AtomicJson
{
    internal static void Write<T>(string path, T data, bool flushToDisk = true)
    {
        var temp = path + ".tmp";
        using (var file = File.Create(temp))
        {
            JsonSerializer.Serialize(file, data);
            file.Flush(flushToDisk);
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
public sealed class JsonUsers(string directory) : IUserRepository
{
    // Совместимость с вызовами старого сервера. Общий лимит больше не вытесняет итоги.
    public JsonUsers(string directory, int recentResults) : this(directory) =>
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(recentResults);

    private sealed record Data(ImmutableDictionary<string, Profile> Users, Dictionary<Guid, MatchResult> Results,
        HashSet<Guid>? Aborted = null, HashSet<Guid>? PendingCleanup = null,
        ImmutableDictionary<Guid, ImmutableArray<string>>? Active = null, HashSet<Guid>? Settled = null, long Revision = 0)
    {
        // У старых файлов может отсутствовать список ожидающих очистки матчей.
        internal bool NeedsRecheck { get; init; }
        internal HashSet<Guid> Pending => PendingCleanup ?? [];
    }
    private readonly object _writer = new();
    private readonly string _path = Path.Combine(directory, "users.json");
    private volatile Data _data = Read(Path.Combine(directory, "users.json"));

    public IReadOnlyDictionary<Guid, ImmutableArray<string>> ActiveGames => _data.Active ?? ImmutableDictionary<Guid, ImmutableArray<string>>.Empty;

    public void Begin(Guid game, string[] players)
    {
        lock (_writer)
        {
            Recheck();
            var active = _data.Active ?? ImmutableDictionary<Guid, ImmutableArray<string>>.Empty;
            Guard.Data(!Closed(game) && !active.Values.SelectMany(p => p).Intersect(players).Any(), "Conflicting game");
            Commit(_data with { Active = active.Add(game, [.. players]) });
        }
    }

    private static Data Read(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var data = ReadSnapshot(file);
        if (data.NeedsRecheck)
            Console.Error.WriteLine("User database repair deferred until both copies are accessible.");
        return WithRegistrations(file, data);
    }

    private static Data WithRegistrations(string file, Data data)
    {
        foreach (var path in Registrations(file))
        {
            try
            {
                var entry = ReadPair(path, registration: true);
                var (key, profile) = entry.Users.Single();
                if (data.Users.TryGetValue(key, out var existing))
                    Guard.Data(existing.Id == profile.Id, "Conflicting registration");
                else data = data with { Users = data.Users.Add(key, profile) };
            }
            catch (Exception ex) when (ex is InvalidDataException or JsonException || StorageError.IsTransient(ex))
            {
                Console.Error.WriteLine($"Registration unavailable ({ex.GetType().Name})");
            }
        }
        Validate(data);
        return data;
    }

    private static IEnumerable<string> Registrations(string file) =>
        Directory.EnumerateFiles(Path.GetDirectoryName(file)!, "registration-*.json*")
            .Where(p => p.EndsWith(".json") || p.EndsWith(".json.bak"))
            .Select(p => p.EndsWith(".bak") ? p[..^4] : p).Distinct();

    private sealed record Copy(Data Data, JsonElement Content, bool Verified);

    private static void CheckUniqueFields(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array)
            foreach (var item in value.EnumerateArray()) CheckUniqueFields(item);
        if (value.ValueKind != JsonValueKind.Object) return;
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in value.EnumerateObject())
        {
            Guard.Data(names.Add(field.Name), "Duplicate JSON field");
            CheckUniqueFields(field.Value);
        }
    }

    private static Copy? ReadCopy(string path, string? registrationName)
    {
        string text;
        try { text = File.ReadAllText(path); }
        catch (FileNotFoundException) { return null; }
        try
        {
            using var json = JsonDocument.Parse(text);
            var root = json.RootElement;
            Guard.Data(root.ValueKind == JsonValueKind.Object, "Expected user database");
            CheckUniqueFields(root);
            var verified = root.TryGetProperty("Checksum", out var checksum);
            if (verified)
            {
                var fields = JsonObject.Create(root)!;
                fields.Remove("Checksum");
                Guard.Data(checksum.ValueKind == JsonValueKind.String &&
                    checksum.GetString() == Digest(fields.ToJsonString()), "Invalid checksum");
            }
            else Guard.Data(!root.TryGetProperty("Revision", out _), "Missing checksum");

            var data = root.Deserialize<Data>() ?? throw new InvalidDataException();
            Validate(data);
            if (registrationName != null)
                Guard.Data(data.Users.Count == 1 && data.Results.Count == 0 &&
                    registrationName == $"registration-{data.Users.Single().Value.Id}.json", "Invalid registration");
            return new(data, root.Clone(), verified);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or ArgumentException or InvalidOperationException)
        { return null; }
    }

    private static Data ReadPair(string file, bool registration = false)
    {
        var name = registration ? Path.GetFileName(file) : null;
        Exception? unavailable = null;
        Copy? TryRead(string path)
        {
            try { return ReadCopy(path, name); }
            catch (Exception ex) when (StorageError.IsTransient(ex))
            {
                unavailable = ex;
                return null;
            }
        }

        var primary = TryRead(file);
        var backup = TryRead(file + ".bak");
        if (unavailable != null)
        {
            var readable = primary ?? backup ?? throw new IOException("Both copies unavailable", unavailable);
            // Не заменяем занятую копию, пока не проверили её версию.
            return readable.Data with { NeedsRecheck = true };
        }
        if (primary == null && backup == null)
        {
            if (!File.Exists(file) && !File.Exists(file + ".bak")) throw new FileNotFoundException();
            throw new InvalidDataException("No valid user database copy");
        }

        var selected = primary ?? backup!;
        if (primary != null && backup != null)
        {
            if (primary.Data.Revision != backup.Data.Revision)
                selected = primary.Data.Revision > backup.Data.Revision ? primary : backup;
            else if (primary.Verified != backup.Verified)
                selected = primary.Verified ? primary : backup;
            else if (JsonNode.DeepEquals(JsonObject.Create(primary.Content), JsonObject.Create(backup.Content)))
                return primary.Data;
            else if (!primary.Verified && (primary.Data.Users.Count == 0) != (backup.Data.Users.Count == 0))
                selected = primary.Data.Users.Count > 0 ? primary : backup;
            else throw new InvalidDataException("Conflicting user database copies");
        }

        // Не трогаем единственный проверенный экземпляр при восстановлении второго.
        try { AtomicJson.Write(ReferenceEquals(selected, primary) ? file + ".bak" : file, selected.Content); }
        catch (Exception ex) when (StorageError.IsTransient(ex))
        {
            return selected.Data with { NeedsRecheck = true };
        }
        return selected.Data;
    }

    private static string Digest(string json) => Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(json)));

    private static Data ReadSnapshot(string file)
    {
        try
        {
            var data = ReadPair(file);
            var normalized = Normalize(data);
            if (!data.NeedsRecheck && (data.Aborted != null || data.Results.Count != normalized.Results.Count))
            {
                normalized = normalized with { Revision = checked(data.Revision + 1) };
                WritePair(file, normalized);
            }
            return normalized;
        }
        catch (FileNotFoundException)
        {
            var matches = Path.Combine(Path.GetDirectoryName(file)!, "matches");
            Guard.Data(!Registrations(file).Any() && !(Directory.Exists(matches) && Directory.EnumerateFiles(matches, "*.json").Any()), "Missing users.json for active games");
            return new(ImmutableDictionary<string, Profile>.Empty, [], PendingCleanup: []);
        }
    }

    private static Data Normalize(Data data)
    {
        // Старый формат хранил все результаты и отдельный список отмен.
        var pending = new HashSet<Guid>(data.Pending);
        pending.UnionWith(data.Aborted ?? []);
        pending.UnionWith(data.Results.Keys);
        var users = data.Users.ToImmutableDictionary(p => p.Key, p => RetainedProfile(Normalized(p.Value), data.Results));
        return new Data(users, LastResults(users.Values, data.Results), PendingCleanup: pending, Active: data.Active, Settled: data.Settled, Revision: data.Revision) { NeedsRecheck = data.NeedsRecheck };
    }

    // Один общий итог нужен, пока хотя бы один профиль ссылается на него.
    private static Dictionary<Guid, MatchResult> LastResults(IEnumerable<Profile> profiles,
        Dictionary<Guid, MatchResult> results)
    {
        var ids = profiles.Select(p => p.LastGame).ToHashSet();
        return results.Where(pair => ids.Contains(pair.Key)).ToDictionary();
    }

    private static Profile RetainedProfile(Profile profile, IReadOnlyDictionary<Guid, MatchResult> results) =>
        profile.LastGame is Guid last && !results.ContainsKey(last) ? profile with { LastGame = null } : profile;

    // Старые профили не содержат имени. Оно выводится из идентификатора, чтобы ничего не выдумывать.
    private static Profile Normalized(Profile profile) =>
        string.IsNullOrEmpty(profile.Name) ? profile with { Name = DisplayName.Default(profile.Id) } : profile;

    private static void Validate(Data data)
    {
        Guard.Data(data is { Users: not null, Results: not null, Revision: >= 0 and < long.MaxValue }, "Missing users or results");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (hash, profile) in data.Users)
        {
            const string invalid = "Invalid user profile";
            Guard.Data(hash.Length == 64 && hash.All(Uri.IsHexDigit), invalid);
            Guard.Data(profile is { Rating: >= 0 }, invalid);
            Guard.Data(Guid.TryParseExact(profile.Id, "N", out _) && ids.Add(profile.Id), invalid);
            Guard.Data(string.IsNullOrEmpty(profile.Name) || DisplayName.IsValid(profile.Name), invalid);
        }
        var assigned = new HashSet<string>();
        foreach (var (game, players) in data.Active ?? ImmutableDictionary<Guid, ImmutableArray<string>>.Empty)
            Guard.Data(game != Guid.Empty && !players.IsDefaultOrEmpty &&
                players.All(player => ids.Contains(player) && assigned.Add(player)), "Invalid active roster");
        foreach (var (id, result) in data.Results)
        {
            Guard.Data(id != Guid.Empty && result is { Players: not null, ScoreA: >= 0, ScoreB: >= 0 },
                "Invalid match result");
            Guard.Data(result.Players.All(p => p is { Kills: >= 0, Deaths: >= 0 } && ids.Contains(p.Player)),
                "Invalid match result");
        }
    }

    public (Profile Profile, MatchResult? Result) LastMatch(string tokenHash)
    {
        // Один снимок данных для рейтинга, идентификатора матча и его результата.
        var data = _data;
        var profile = data.Users[tokenHash];
        return (profile, data.Results.GetValueOrDefault(profile.LastGame.GetValueOrDefault()));
    }

    public Profile? Find(string tokenHash) => _data.Users.GetValueOrDefault(tokenHash);
    public bool ContainsPlayer(string id) => _data.Users.Values.Any(p => p.Id == id);
    public MatchResult? Result(Guid game) => _data.Results.GetValueOrDefault(game);

    public Profile Register(string tokenHash, int initialRating, string? name = null)
    {
        lock (_writer)
        {
            if (_data.Users.Count == 0) Recheck();
            var id = Guid.NewGuid().ToString("N");
            var profile = new Profile(id, initialRating, Name: DisplayName.For(id, name));
            var entry = new Data(ImmutableDictionary<string, Profile>.Empty.Add(tokenHash, profile), []);
            Validate(entry);
            Guard.Data(!_data.Users.ContainsKey(tokenHash), "Duplicate token");
            var next = _data with { Users = _data.Users.Add(tokenHash, profile) };
            if (_data.Users.Count == 0) Commit(next);
            else
            {
                WritePair(Path.Combine(directory, $"registration-{id}.json"), entry);
                _data = next;
            }
            return profile;
        }
    }

    public Profile? Rename(string tokenHash, string name)
    {
        lock (_writer)
        {
            Recheck();
            return this.WithProfile(tokenHash, current =>
            {
                var renamed = current with { Name = DisplayName.For(current.Id, name) };
                Commit(_data with { Users = _data.Users.SetItem(tokenHash, renamed) });
                return renamed;
            });
        }
    }

    public bool Closed(Guid game)
    {
        var data = _data;
        return data.Settled?.Contains(game) == true || data.Results.ContainsKey(game) || data.Pending.Contains(game);
    }

    public void Abort(Guid game) => CloseOnce(game, static data => data);

    private void CloseOnce(Guid game, Func<Data, Data> finish)
    {
        lock (_writer)
        {
            Recheck();
            this.ProcessGame(game, open: () =>
            {
                var next = finish(_data);
                Commit(next with
                {
                    Active = next.Active?.Remove(game),
                    Settled = new(next.Settled ?? []) { game },
                    PendingCleanup = new(_data.Pending) { game }
                });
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
            var participants = result.Players.Select(p => p.Player).ToHashSet();
            Guard.Data(participants.SetEquals(changes.Keys), "Invalid rating recipients");
            Guard.Data(data.Active != null && data.Active.TryGetValue(game, out var roster) &&
                participants.SetEquals(roster), "Wrong game roster");
            var scores = new Dictionary<string, int>(changes);
            var users = data.Users.ToImmutableDictionary(pair => pair.Key, pair => Update(pair.Value));
            Guard.Data(scores.Count == 0, "Unknown player");
            var results = LastResults(users.Values, data.Results);
            results.Add(game, result);
            return data with { Users = users, Results = results };

            Profile Update(Profile profile) => scores.Remove(profile.Id, out var delta)
                ? profile with { Rating = (int)Math.Clamp((long)profile.Rating + delta, 0, int.MaxValue), LastGame = game }
                : profile;
        });

    // Под блокировкой писателя, до расчёта изменений и проверки повторного завершения матча.
    private void Recheck()
    {
        if (!_data.NeedsRecheck) return;
        var current = ReadPair(_path);
        if (current.NeedsRecheck)
            throw new IOException("Cannot safely update the user database until copies agree");

        var latest = WithRegistrations(_path, Normalize(current));
        var active = latest.Active ?? ImmutableDictionary<Guid, ImmutableArray<string>>.Empty;
        if (latest.Revision < _data.Revision ||
            active.Count != ActiveGames.Count ||
            ActiveGames.Any(pair => !active.TryGetValue(pair.Key, out var roster) || !pair.Value.SequenceEqual(roster)) ||
            _data.Users.Any(pair => latest.Users.GetValueOrDefault(pair.Key)?.Id != pair.Value.Id) ||
            !(_data.Settled ?? []).IsSubsetOf(latest.Settled ?? []))
            throw new IOException("User database conflicts with live server state. Restart after checking storage.");

        _data = latest;
    }

    private void Commit(Data next)
    {
        next = next with { Revision = checked(_data.Revision + 1), NeedsRecheck = false };
        Validate(next);
        WritePair(_path, next);
        _data = next;
        // Повторное чтение уже объединённых записей безопасно после сбоя очистки.
        try
        {
            var included = next.Users.Values.Select(p => $"registration-{p.Id}.json").ToHashSet();
            foreach (var path in Registrations(_path).Where(p => included.Contains(Path.GetFileName(p))))
            {
                File.Delete(path + ".bak");
                File.Delete(path);
            }
        }
        catch (Exception ex) when (StorageError.IsTransient(ex)) { Console.Error.WriteLine($"Registration cleanup deferred ({ex.GetType().Name})"); }
    }

    private static void WritePair(string path, Data data)
    {
        // Устаревшая копия не должна воскресить уже начисленный рейтинг.
        var staged = path + ".next";
        var fields = JsonSerializer.SerializeToNode(data)!.AsObject();
        fields["Checksum"] = Digest(fields.ToJsonString());
        AtomicJson.Write(staged, fields);
        AtomicJson.Write(path + ".bak.next", fields);
        File.Delete(path + ".bak");
        File.Move(staged, path, true);
        try { File.Move(path + ".bak.next", path + ".bak", true); }
        catch (Exception ex) when (StorageError.IsTransient(ex))
        { Console.Error.WriteLine($"Missing database backup ({ex.GetType().Name})"); }
    }
}
