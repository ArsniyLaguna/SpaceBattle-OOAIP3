using System.Text.Json;
using System.Diagnostics;

namespace SpaceBattle.Server;

public sealed class JsonCheckpoints : ICheckpoints
{
    private readonly string _directory;
    private readonly ILogger<JsonCheckpoints>? _timing;
    public JsonCheckpoints(string directory, ILogger<JsonCheckpoints>? timing = null)
    {
        _timing = timing;
        _directory = Path.Combine(directory, "matches");
        Directory.CreateDirectory(_directory);
    }

    private string Slot(Guid id, int index) => Path.Combine(_directory, $"{id}.{index}.json");

    private string Replica(Guid id) => Path.Combine(_directory, $"{id}.latest.json");

    private string Manifest(Guid id) => Path.Combine(_directory, $"{id}.commit.json");

    private string Backup(Guid id) => Path.Combine(_directory, $"{id}.backup.json");

    private string Roster(Guid id) => Path.Combine(_directory, $"{id}.members");

    public string[] Members(Guid id)
    {
        try
        {
            var members = JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(Roster(id)));
            if (members is { Length: > 0 } && members.All(p => !string.IsNullOrEmpty(p))) return members;
        }
        catch (Exception ex) when (ex is JsonException || StorageError.IsRecoveryUnavailable(ex)) { }
        // Состав неизменен, для него годится и предыдущий снимок.
        return Enumerable.Range(0, 2).Select(ReadLegacySlot).OfType<Checkpoint>().Take(1)
            .SelectMany(saved => saved.State.Players).Select(player => player.Player).ToArray();

        Checkpoint? ReadLegacySlot(int index)
        {
            try { return SnapshotEnvelope.Load(id, Slot(id, index)); }
            catch (Exception ex) when (StorageError.IsRecoveryUnavailable(ex)) { return null; }
        }
    }

    private IEnumerable<string> Files(Guid id) => [Slot(id, 0), Slot(id, 1), Replica(id), Backup(id), Manifest(id)];

    public void Save(Checkpoint checkpoint)
    {
        EnsureRoster(checkpoint);
        var envelope = SnapshotEnvelope.Pack(checkpoint);
        var initial = checkpoint.State.Elapsed % 2;
        var target = ReadCurrent(checkpoint.Id) is { } committed
            ? NextSlot(checkpoint.Id, committed, initial) : Migrate(checkpoint.Id, initial);
        AtomicJson.Write(Slot(checkpoint.Id, target), envelope);
        AtomicJson.Write(Replica(checkpoint.Id), envelope);
        Publish(checkpoint.Id, new CheckpointCommit(1, target, envelope.Digest).Seal());
    }

    public void Record(Guid id, int elapsed, string[] players, Intent[]? completed, Intent[] pending,
        Func<Checkpoint> capture)
    {
        var started = Stopwatch.GetTimestamp();
        var current = ReadCurrent(id);
        if (current == null) { Save(capture()); return; } // Миграция без маркера.
        var start = completed == null ? elapsed : elapsed - 1;
        var journal = current.Journal ?? new CommandJournal(start, start, null, [], []);
        journal = journal.Record(elapsed, players, completed, pending);
        var rotate = elapsed - journal.Active == CommandJournal.Interval;
        if (rotate)
        {
            var slot = NextSlot(id, current, 0);
            var snapshot = SnapshotEnvelope.Pack(capture());
            AtomicJson.Write(Slot(id, slot), snapshot, flushToDisk: false);
            journal = journal.Rotate(current.Digest);
            // До первого оборота второй копией служит реплика начального мира.
            if (current.PreviousDigest() == null) File.Delete(Replica(id));
            current = current with { Slot = slot, Digest = snapshot.Digest };
        }
        // Такт подтверждаем после замены файла. Физическую запись планирует ОС.
        Publish(id, current.WithJournal(journal), flushToDisk: false);
        if (_timing?.IsEnabled(LogLevel.Debug) == true)
            _timing.LogDebug("storage {Kind} {ElapsedUs}", rotate ? "snapshot" : "journal",
                (long)Stopwatch.GetElapsedTime(started).TotalMicroseconds);
    }

    private void Publish(Guid id, CheckpointCommit commit, bool flushToDisk = true)
    {
        // После фиксации нельзя ни откатиться к старому маркеру, ни ответить отказом.
        var backup = Backup(id);
        File.Delete(backup);
        AtomicJson.Write(Manifest(id), commit, flushToDisk);
        try { AtomicJson.Write(backup, commit, flushToDisk); }
        catch (Exception ex) when (StorageError.IsTransient(ex))
        {
            Console.Error.WriteLine($"Checkpoint {id} committed without backup marker: {ex.Message}");
        }
    }

    private SnapshotEnvelope Rebuild(Guid id, CheckpointCommit commit)
    {
        var journal = commit.Journal!;
        var previous = SnapshotEnvelope.Load(id, Slot(id, 1 - commit.Slot), digest: journal.PreviousDigest)
            ?? throw new InvalidDataException("No previous snapshot");
        var recovered = SnapshotEnvelope.Pack(journal.Replay(previous, rebuildActive: true));
        Guard.Data(recovered.Digest == commit.Digest, "Replay differs from committed snapshot");
        return recovered;
    }

    private int NextSlot(Guid id, CheckpointCommit committed, int initial)
    {
        if (committed.Digest.Length == 0) return initial;
        var slot = Slot(id, committed.Slot);
        if (SnapshotEnvelope.ReadAvailable(slot, committed.Digest) is null)
        {
            var replica = committed.PreviousDigest() != null ? Rebuild(id, committed) :
                SnapshotEnvelope.ReadAvailable(Replica(id), committed.Digest) ?? throw new InvalidDataException("No readable committed checkpoint copy");
            // Восстанавливаем подтверждённый слот до замены реплики.
            AtomicJson.Write(slot, replica);
        }
        return 1 - committed.Slot;
    }

    private int Migrate(Guid id, int initial)
    {
        // До замены данных закрепляем лучшую копию старого формата.
        var digest = string.Empty;
        if (FindLegacy(id) is { } old)
        {
            AtomicJson.Write(Slot(id, 0), old);
            digest = old.Digest;
            initial = 1;
        }
        AtomicJson.Write(Manifest(id), new CheckpointCommit(1, 0, digest));
        return initial;
    }

    public IEnumerable<Guid> Ids() => Directory.EnumerateFiles(_directory, "*.json")
        .Select(path => Path.GetFileName(path).Split('.')[0])
        .Where(name => Guid.TryParseExact(name, "D", out _)).Select(Guid.Parse).Distinct();

    public IEnumerable<Checkpoint> Candidates(Guid id)
    {
        IEnumerable<Checkpoint> copies;
        try { copies = ReadCurrent(id) is { } commit ? Confirmed(id, commit) : LegacyCandidates(id); }
        catch (Exception ex) when (ex is JsonException or InvalidDataException) { yield break; }

        foreach (var copy in copies) yield return copy;
    }

    private IEnumerable<Checkpoint> Confirmed(Guid id, CheckpointCommit commit)
    {
        var unavailable = false;
        var previous = commit.PreviousDigest();
        var fallback = previous == null ? Replica(id) : Slot(id, 1 - commit.Slot);
        foreach (var (path, digest) in new[] { (Slot(id, commit.Slot), commit.Digest), (fallback, previous ?? commit.Digest) })
        {
            Checkpoint? copy;
            try { copy = SnapshotEnvelope.Load(id, path, digest: digest); }
            catch (Exception ex) when (StorageError.IsRecoveryUnavailable(ex)) { unavailable = true; continue; }
            if (copy is null)
            {
                unavailable |= digest.Length != 0 && !File.Exists(path);
                continue;
            }
            yield return commit.Journal is { } journal ? journal.Replay(copy) : copy;
            yield break;
        }
        // Временно недоступная копия не доказывает повреждение.
        Guard.Io(!unavailable, "Committed checkpoint is temporarily unreadable");
    }

    private IEnumerable<Checkpoint> LegacyCandidates(Guid id)
    {
        var paths = new (string Path, int? Parity)[]
            { (Slot(id, 0), 0), (Slot(id, 1), 1), (Replica(id), null) };
        // При незавершённой записи основная копия может быть новее в пределах того же такта.
        var valid = paths.Select(slot => SnapshotEnvelope.Load(id, slot.Path, slot.Parity)).OfType<Checkpoint>();
        return valid.OrderByDescending(c => c.State.Elapsed).DistinctBy(c => c.State.Elapsed);
    }

    private SnapshotEnvelope? FindLegacy(Guid id) =>
        new[] { Slot(id, 0), Slot(id, 1), Replica(id) }
            .Select(path => SnapshotEnvelope.ReadAvailable(path)).OfType<SnapshotEnvelope>()
            .Select(entry => new { Entry = entry, Saved = entry.Decode(id) })
            .Where(copy => copy.Saved != null)
            .MaxBy(copy => copy.Saved!.State.Elapsed)?.Entry;

    private void EnsureRoster(Checkpoint checkpoint)
    {
        var path = Roster(checkpoint.Id);
        try { _ = File.GetAttributes(path); return; }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        AtomicJson.Write(path, checkpoint.State.Players.Select(p => p.Player).ToArray());
    }

    private CheckpointCommit? ReadCurrent(Guid id)
    {
        CheckpointCommit? current;
        try { current = CheckpointCommit.Read(Manifest(id)); }
        catch (Exception error) when (error is JsonException or InvalidDataException)
        {
            // Повреждённую отметку нельзя принять за старый формат без маркера.
            if (RestoreBackup(id) is { } restored) return restored;
            throw;
        }
        if ((current ?? RestoreBackup(id)) is { } confirmed) return confirmed;
        foreach (var path in new[] { Replica(id), Slot(id, 0), Slot(id, 1) })
            if (SnapshotEnvelope.ReadAvailable(path)?.RequiresCommit == true)
                throw new IOException($"Missing both commit markers for {id}");
        return null;
    }

    private CheckpointCommit? RestoreBackup(Guid id)
    {
        var backup = CheckpointCommit.Read(Backup(id));
        if (backup != null) AtomicJson.Write(Manifest(id), backup);
        return backup;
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
