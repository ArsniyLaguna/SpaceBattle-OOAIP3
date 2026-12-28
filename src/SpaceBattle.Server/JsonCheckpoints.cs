using System.Security.Cryptography;
using System.Text.Json;

namespace SpaceBattle.Server;

public sealed class JsonCheckpoints : ICheckpoints
{
    private sealed record Envelope(int Version, byte[] Payload, string Digest);
    private sealed record Commit(int Version, int Slot, string Digest);
    private readonly string _directory;
    public JsonCheckpoints(string directory)
    {
        _directory = Path.Combine(directory, "matches");
        Directory.CreateDirectory(_directory);
    }

    private string Slot(Guid id, int index) => Path.Combine(_directory, $"{id}.{index}.json");

    private string Replica(Guid id) => Path.Combine(_directory, $"{id}.latest.json");

    private string Manifest(Guid id) => Path.Combine(_directory, $"{id}.commit.json");

    private string Roster(Guid id) => Path.Combine(_directory, $"{id}.members");

    public string[] Members(Guid id)
    {
        try { return JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(Roster(id))) ?? []; }
        catch (FileNotFoundException)
        {
            // Старое хранилище может не содержать отдельного состава.
            var saved = Enumerable.Range(0, 2).Select(ReadLegacySlot).OfType<Checkpoint>().FirstOrDefault();
            return saved?.State.Players.Select(player => player.Player).ToArray() ?? [];
        }

        Checkpoint? ReadLegacySlot(int index)
        {
            try { return Read(id, Slot(id, index), index); }
            catch (Exception ex) when (StorageError.IsRecoveryUnavailable(ex)) { return null; }
        }
    }

    private IEnumerable<string> Files(Guid id) => [Slot(id, 0), Slot(id, 1), Replica(id), Manifest(id)];

    public void Save(Checkpoint checkpoint)
    {
        EnsureRoster(checkpoint);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(checkpoint);
        var envelope = new Envelope(2, bytes, Convert.ToHexString(SHA256.HashData(bytes)));
        var manifestPath = Manifest(checkpoint.Id);
        var initial = checkpoint.State.Elapsed % 2;
        var target = ReadCommit(manifestPath,
            committed => NextSlot(checkpoint.Id, committed, initial),
            () => Migrate(checkpoint.Id, initial));
        AtomicJson.Write(Slot(checkpoint.Id, target), envelope);
        AtomicJson.Write(Replica(checkpoint.Id), envelope);
        // The manifest is the commit point; no fallible IO follows it.
        AtomicJson.Write(manifestPath, new Commit(1, target, envelope.Digest));
    }

    private int NextSlot(Guid id, Commit committed, int initial)
    {
        if (committed.Digest.Length == 0) return initial;
        var slot = Slot(id, committed.Slot);
        if (ReadAvailableEnvelope(slot, committed.Digest) is null)
        {
            var replica = ReadAvailableEnvelope(Replica(id), committed.Digest)
                ?? throw new InvalidDataException("No readable committed checkpoint copy");
            // Восстанавливаем подтверждённый слот до замены реплики.
            AtomicJson.Write(slot, replica);
        }
        return 1 - committed.Slot;
    }

    private int Migrate(Guid id, int initial)
    {
        // До замены данных закрепляем лучшую копию старого формата.
        var old = FindLegacy(id);
        if (old is not null)
        {
            AtomicJson.Write(Slot(id, 0), old.Envelope);
            initial = 1;
        }
        AtomicJson.Write(Manifest(id), new Commit(1, 0, old?.Envelope.Digest ?? string.Empty));
        return initial;
    }

    public IEnumerable<Guid> Ids() => Directory.EnumerateFiles(_directory, "*.json")
        .Select(path => Path.GetFileName(path).Split('.')[0])
        .Where(name => Guid.TryParseExact(name, "D", out _)).Select(Guid.Parse).Distinct();

    public IEnumerable<Checkpoint> Candidates(Guid id)
    {
        IEnumerable<Checkpoint> copies;
        try { copies = ReadCommit(Manifest(id), commit => Confirmed(id, commit), () => LegacyCandidates(id)); }
        catch (Exception ex) when (ex is JsonException or InvalidDataException) { yield break; }

        foreach (var copy in copies) yield return copy;
    }

    private IEnumerable<Checkpoint> Confirmed(Guid id, Commit commit)
    {
        var unavailable = false;
        foreach (var path in new[] { Slot(id, commit.Slot), Replica(id) })
        {
            Checkpoint? copy;
            try { copy = Read(id, path, null, commit.Digest); }
            catch (Exception ex) when (StorageError.IsRecoveryUnavailable(ex)) { unavailable = true; continue; }
            if (copy is { } saved) { yield return saved; yield break; }
        }
        // Временно недоступная копия не доказывает повреждение.
        Guard.Io(!unavailable, "Committed checkpoint is temporarily unreadable");
    }

    private IEnumerable<Checkpoint> LegacyCandidates(Guid id)
    {
        var paths = new (string Path, int? Parity)[]
            { (Slot(id, 0), 0), (Slot(id, 1), 1), (Replica(id), null) };
        // При незавершённой записи основная копия может быть новее в пределах того же такта.
        var valid = paths.Select(slot => Read(id, slot.Path, slot.Parity)).OfType<Checkpoint>();
        return valid.OrderByDescending(c => c.State.Elapsed).DistinctBy(c => c.State.Elapsed);
    }

    private sealed record LegacyCopy(Envelope Envelope, int Elapsed);

    private LegacyCopy? FindLegacy(Guid id)
    {
        return new[] { Slot(id, 0), Slot(id, 1), Replica(id) }
            .Select(ReadLegacy).OfType<LegacyCopy>().MaxBy(copy => copy.Elapsed);

        LegacyCopy? ReadLegacy(string path) =>
            Decode(id, ReadAvailableEnvelope(path), null,
                static (entry, saved) => new LegacyCopy(entry, saved.State.Elapsed));
    }

    private void EnsureRoster(Checkpoint checkpoint)
    {
        var path = Roster(checkpoint.Id);
        try { _ = File.GetAttributes(path); return; }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        AtomicJson.Write(path, checkpoint.State.Players.Select(p => p.Player).ToArray());
    }

    private static T ReadCommit<T>(string path, Func<Commit, T> found, Func<T> missing) =>
        OptionalFile.Read(path, File.ReadAllBytes, bytes =>
        {
            var commit = JsonSerializer.Deserialize<Commit>(bytes);
            Guard.Data(commit is { Version: 1, Slot: >= 0 and <= 1, Digest: not null },
                "Invalid checkpoint commit marker");
            return found(commit);
        }, missing);

    private static Envelope? ReadEnvelope(string path, string? digest = null)
    {
        try
        {
            var entry = JsonSerializer.Deserialize<Envelope>(File.ReadAllBytes(path));
            if (entry is not { Payload: not null } || (digest is not null && entry.Digest != digest))
                return null;
            return Convert.ToHexString(SHA256.HashData(entry.Payload)) == entry.Digest ? entry : null;
        }
        catch (FileNotFoundException) { return null; }
        catch (JsonException) { return null; }
    }

    private static Envelope? ReadAvailableEnvelope(string path, string? digest = null)
    {
        try { return ReadEnvelope(path, digest); }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static Checkpoint? Read(Guid id, string path, int? parity, string? digest = null) =>
        Decode(id, ReadEnvelope(path, digest), parity, static (_, saved) => saved);

    // При миграции нужен исходный конверт, при восстановлении — сам снимок.
    private static T? Decode<T>(Guid id, Envelope? entry, int? parity,
        Func<Envelope, Checkpoint, T> select) where T : class
    {
        try
        {
            var checkpoint = entry is null ? null : entry.Version switch
            {
                1 => LegacyReplay.Import(entry.Payload),
                2 => JsonSerializer.Deserialize<Checkpoint>(entry.Payload),
                _ => throw new NotSupportedException($"Unsupported checkpoint version {entry.Version}")
            };
            return checkpoint is { State: not null, Last: not null } && checkpoint.Id == id &&
                (parity is null || checkpoint.State.Elapsed % 2 == parity) ? select(entry!, checkpoint) : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or ArgumentException
            or InvalidOperationException or KeyNotFoundException or NullReferenceException or OverflowException)
        {
            return null;
        }
    }

    public void Quarantine(Guid id)
    {
        File.Delete(Roster(id));
        var target = Path.Combine(_directory, "damaged");
        Directory.CreateDirectory(target);
        foreach (var file in Files(id).Where(File.Exists))
            File.Move(file, Path.Combine(target, Path.GetFileName(file)), true);
    }

    public void Delete(Guid id)
    {
        foreach (var file in Files(id)) File.Delete(file);
        File.Delete(Roster(id));
    }
}
