using System.Security.Cryptography;
using System.Text.Json;

namespace SpaceBattle.Server;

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

    private string Replica(Guid id) => Path.Combine(_directory, $"{id}.latest.json");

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
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { }
            }
            return [];
        }
    }

    private IEnumerable<string> Files(Guid id) => [Slot(id, 0), Slot(id, 1), Replica(id)];

    public void Save(Checkpoint checkpoint)
    {
        if (!File.Exists(Roster(checkpoint.Id)))
            AtomicJson.Write(Roster(checkpoint.Id), checkpoint.State.Players.Select(p => p.Player).ToArray());
        var bytes = JsonSerializer.SerializeToUtf8Bytes(checkpoint);
        var envelope = new Envelope(2, bytes, Convert.ToHexString(SHA256.HashData(bytes)));
        AtomicJson.Write(Slot(checkpoint.Id, checkpoint.State.Elapsed % 2), envelope);
        // Успех возвращается после записи обеих копий, включая изменения Pending в том же такте.
        AtomicJson.Write(Replica(checkpoint.Id), envelope);
    }

    public IEnumerable<Guid> Ids() => Directory.EnumerateFiles(_directory, "*.json")
        .Select(path => Path.GetFileName(path).Split('.')[0])
        .Where(name => Guid.TryParseExact(name, "D", out _)).Select(Guid.Parse).Distinct();

    public IEnumerable<Checkpoint> Candidates(Guid id)
    {
        var valid = new List<Checkpoint>(3);
        foreach (var (path, parity) in new (string, int?)[]
            { (Slot(id, 0), 0), (Slot(id, 1), 1), (Replica(id), null) })
        {
            if (Read(id, path, parity) is { } saved) valid.Add(saved);
        }
        // При незавершённой записи основная копия может быть новее в пределах того же такта.
        return valid.OrderByDescending(c => c.State.Elapsed).DistinctBy(c => c.State.Elapsed);
    }

    private static Checkpoint? Read(Guid id, string path, int? parity)
    {
        try
        {
            var entry = JsonSerializer.Deserialize<Envelope>(File.ReadAllBytes(path));
            if (entry?.Payload == null || Convert.ToHexString(SHA256.HashData(entry.Payload)) != entry.Digest)
                return null;
            var checkpoint = entry.Version switch
            {
                1 => LegacyReplay.Import(entry.Payload),
                2 => JsonSerializer.Deserialize<Checkpoint>(entry.Payload),
                _ => throw new NotSupportedException($"Unsupported checkpoint version {entry.Version}")
            };
            return checkpoint is { State: not null, Last: not null } && checkpoint.Id == id &&
                (parity is null || checkpoint.State.Elapsed % 2 == parity) ? checkpoint : null;
        }
        catch (FileNotFoundException) { return null; }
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
