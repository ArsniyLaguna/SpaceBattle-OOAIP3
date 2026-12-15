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

    public void Save(Checkpoint checkpoint)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(checkpoint);
        AtomicJson.Write(Slot(checkpoint.Id, checkpoint.State.Elapsed % 2),
            new Envelope(2, bytes, Convert.ToHexString(SHA256.HashData(bytes))));
    }

    public IEnumerable<Guid> Ids() => Directory.EnumerateFiles(_directory, "*.json")
        .Select(path => Path.GetFileName(path).Split('.')[0])
        .Where(name => Guid.TryParseExact(name, "D", out _)).Select(Guid.Parse).Distinct();

    public IEnumerable<Checkpoint> Candidates(Guid id) =>
        new[] { Read(id, 0), Read(id, 1) }.OfType<Checkpoint>()
            .OrderByDescending(c => c.State.Elapsed);

    private Checkpoint? Read(Guid id, int index)
    {
        var path = Slot(id, index);
        if (!File.Exists(path)) return null;
        try
        {
            var entry = JsonSerializer.Deserialize<Envelope>(File.ReadAllBytes(path));
            if (entry?.Payload == null || Convert.ToHexString(SHA256.HashData(entry.Payload)) != entry.Digest)
                return null;
            var checkpoint = entry.Version switch
            {
                1 => LegacyReplay.Import(entry.Payload),
                2 => JsonSerializer.Deserialize<Checkpoint>(entry.Payload),
                _ => null
            };
            return checkpoint is { State: not null, Last: not null } && checkpoint.Id == id &&
                checkpoint.State.Elapsed % 2 == index ? checkpoint : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or ArgumentException
            or InvalidOperationException or KeyNotFoundException or NullReferenceException or OverflowException)
        {
            return null;
        }
    }

    public void Quarantine(Guid id)
    {
        var target = Path.Combine(_directory, "damaged");
        Directory.CreateDirectory(target);
        foreach (var file in new[] { Slot(id, 0), Slot(id, 1) })
            if (File.Exists(file)) File.Move(file, Path.Combine(target, Path.GetFileName(file)), true);
    }

    public void Delete(Guid id)
    {
        File.Delete(Slot(id, 0));
        File.Delete(Slot(id, 1));
    }
}
