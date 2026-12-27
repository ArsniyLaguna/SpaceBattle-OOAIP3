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
            for (int i = 0; i < 2; i++)
            {
                try
                {
                    if (Read(id, Slot(id, i), i) is {} saved)
                        return saved.State.Players.Select(p => p.Player).ToArray();
                }
                catch (Exception ex) when (StorageError.IsRecoveryUnavailable(ex)) { }
            }
            return [];
        }
    }

    private IEnumerable<string> Files(Guid id) => [Slot(id, 0), Slot(id, 1), Replica(id), Manifest(id)];

    public void Save(Checkpoint checkpoint)
    {
        if (!Exists(Roster(checkpoint.Id)))
            AtomicJson.Write(Roster(checkpoint.Id), checkpoint.State.Players.Select(p => p.Player).ToArray());
        var bytes = JsonSerializer.SerializeToUtf8Bytes(checkpoint);
        var envelope = new Envelope(2, bytes, Convert.ToHexString(SHA256.HashData(bytes)));
        var manifestPath = Manifest(checkpoint.Id);
        var committed = ReadCommit(manifestPath);
        var target = checkpoint.State.Elapsed % 2;
        if (committed is { Digest.Length: > 0 })
        {
            var slot = Slot(checkpoint.Id, committed.Slot);
            if (ReadRepairCopy(slot, committed.Digest) is null)
            {
                var replica = ReadRepairCopy(Replica(checkpoint.Id), committed.Digest)
                    ?? throw new InvalidDataException("No readable committed checkpoint copy");
                // Восстанавливаем подтверждённый слот до замены реплики.
                AtomicJson.Write(slot, replica);
            }
            target = 1 - committed.Slot;
        }
        else if (committed is null)
        {
            // До замены данных закрепляем лучшую копию старого формата.
            var old = FindLegacy(checkpoint.Id);
            if (old is not null)
            {
                AtomicJson.Write(Slot(checkpoint.Id, 0), old.Envelope);
                target = 1;
            }
            AtomicJson.Write(manifestPath, new Commit(1, 0, old?.Envelope.Digest ?? string.Empty));
        }
        AtomicJson.Write(Slot(checkpoint.Id, target), envelope);
        AtomicJson.Write(Replica(checkpoint.Id), envelope);
        // The manifest is the commit point; no fallible IO follows it.
        AtomicJson.Write(manifestPath, new Commit(1, target, envelope.Digest));
    }

    public IEnumerable<Guid> Ids() => Directory.EnumerateFiles(_directory, "*.json")
        .Select(path => Path.GetFileName(path).Split('.')[0])
        .Where(name => Guid.TryParseExact(name, "D", out _)).Select(Guid.Parse).Distinct();

    public IEnumerable<Checkpoint> Candidates(Guid id)
    {
        Commit? commit;
        try { commit = ReadCommit(Manifest(id)); }
        catch (Exception ex) when (ex is JsonException or InvalidDataException) { yield break; }

        if (commit is not null)
        {
            var unavailable = false;
            foreach (var path in new[] { Slot(id, commit.Slot), Replica(id) })
            {
                Checkpoint? copy;
                try { copy = Read(id, path, null, commit.Digest); }
                catch (Exception ex) when (StorageError.IsRecoveryUnavailable(ex)) { unavailable = true; continue; }
                if (copy is { } saved) { yield return saved; yield break; }
            }
            // Временно недоступная копия не доказывает повреждение: матч ждёт повторного чтения.
            if (unavailable) throw new IOException("Committed checkpoint is temporarily unreadable");
            yield break;
        }
        var valid = new List<Checkpoint>(3);
        foreach (var (path, parity) in new (string, int?)[]
            { (Slot(id, 0), 0), (Slot(id, 1), 1), (Replica(id), null) })
        {
            if (Read(id, path, parity) is { } saved) valid.Add(saved);
        }
        // При незавершённой записи основная копия может быть новее в пределах того же такта.
        foreach (var saved in valid.OrderByDescending(c => c.State.Elapsed).DistinctBy(c => c.State.Elapsed))
            yield return saved;
    }

    private sealed record LegacyCopy(Envelope Envelope, int Elapsed);

    private LegacyCopy? FindLegacy(Guid id)
    {
        var copies = new List<LegacyCopy>();
        foreach (var path in new[] { Slot(id, 0), Slot(id, 1), Replica(id) })
        {
            try
            {
                var envelope = ReadEnvelope(path);
                if (envelope is not null && Decode(id, envelope, null) is { } saved)
                    copies.Add(new LegacyCopy(envelope, saved.State.Elapsed));
            }
            catch (DirectoryNotFoundException) { }
        }
        return copies.MaxBy(c => c.Elapsed);
    }

    private static bool Exists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    private static Commit? ReadCommit(string path)
    {
        try
        {
            var commit = JsonSerializer.Deserialize<Commit>(File.ReadAllBytes(path));
            if (commit is not { Version: 1, Slot: >= 0 and <= 1, Digest: not null })
                throw new InvalidDataException("Invalid checkpoint commit marker");
            return commit;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static Envelope? ReadEnvelope(string path, string? digest = null)
    {
        try
        {
            var entry = JsonSerializer.Deserialize<Envelope>(File.ReadAllBytes(path));
            if (entry?.Payload is null || (digest is not null && entry.Digest != digest))
                return null;
            return Convert.ToHexString(SHA256.HashData(entry.Payload)) == entry.Digest ? entry : null;
        }
        catch (FileNotFoundException) { return null; }
        catch (JsonException) { return null; }
    }

    private static Envelope? ReadRepairCopy(string path, string digest)
    {
        try { return ReadEnvelope(path, digest); }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static Checkpoint? Read(Guid id, string path, int? parity, string? digest = null)
    {
        var entry = ReadEnvelope(path, digest);
        return entry is null ? null : Decode(id, entry, parity);
    }

    private static Checkpoint? Decode(Guid id, Envelope entry, int? parity)
    {
        try
        {
            var checkpoint = entry.Version switch
            {
                1 => LegacyReplay.Import(entry.Payload),
                2 => JsonSerializer.Deserialize<Checkpoint>(entry.Payload),
                _ => throw new NotSupportedException($"Unsupported checkpoint version {entry.Version}")
            };
            return checkpoint is { State: not null, Last: not null } && checkpoint.Id == id &&
                (parity is null || checkpoint.State.Elapsed % 2 == parity) ? checkpoint : null;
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
        foreach (var file in Files(id))
            if (File.Exists(file)) File.Move(file, Path.Combine(target, Path.GetFileName(file)), true);
    }

    public void Delete(Guid id)
    {
        foreach (var file in Files(id)) File.Delete(file);
        File.Delete(Roster(id));
    }
}
