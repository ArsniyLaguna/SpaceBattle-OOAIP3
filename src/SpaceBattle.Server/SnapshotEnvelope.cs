using System.Security.Cryptography;
using System.Text.Json;

namespace SpaceBattle.Server;

internal sealed record SnapshotEnvelope(int Version, byte[] Payload, string Digest, bool RequiresCommit = false)
{
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    internal static SnapshotEnvelope Pack(Checkpoint checkpoint)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(checkpoint);
        return new(2, bytes, Hash(bytes), RequiresCommit: true);
    }

    internal static Checkpoint? Load(Guid id, string path, int? parity = null, string? digest = null) =>
        Read(path, digest)?.Decode(id, parity);

    private static SnapshotEnvelope? Read(string path, string? digest = null)
    {
        try
        {
            var entry = JsonSerializer.Deserialize<SnapshotEnvelope>(File.ReadAllBytes(path));
            if (entry is not { Payload: not null } || (digest is not null && entry.Digest != digest))
                return null;
            return Hash(entry.Payload) == entry.Digest ? entry : null;
        }
        catch (FileNotFoundException) { return null; }
        catch (JsonException) { return null; }
    }

    internal static SnapshotEnvelope? ReadAvailable(string path, string? digest = null)
    {
        try { return Read(path, digest); }
        catch (DirectoryNotFoundException) { return null; }
    }

    internal Checkpoint? Decode(Guid id, int? parity = null)
    {
        try
        {
            var checkpoint = Version switch
            {
                1 => LegacyReplay.Import(Payload),
                2 => JsonSerializer.Deserialize<Checkpoint>(Payload),
                _ => throw new NotSupportedException($"Unsupported checkpoint version {Version}")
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
}
