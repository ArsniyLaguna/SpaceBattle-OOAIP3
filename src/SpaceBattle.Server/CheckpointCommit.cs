using System.Security.Cryptography;
using System.Text.Json;

namespace SpaceBattle.Server;

internal sealed record CheckpointCommit(int Version, int Slot, string Digest,
    CommandJournal? Journal = null, string? Checksum = null)
{
    internal string? PreviousDigest() => Journal?.PreviousDigest;

    internal CheckpointCommit WithJournal(CommandJournal journal)
    {
        var next = new CheckpointCommit(2, Slot, Digest, journal);
        return next.Seal();
    }

    internal CheckpointCommit Seal() => this with { Checksum = ComputeChecksum() };

    private string ComputeChecksum() =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(this with { Checksum = null })));

    internal static CheckpointCommit? Read(string path) =>
        OptionalFile.Read<byte[], CheckpointCommit?>(path, File.ReadAllBytes, bytes =>
        {
            var commit = JsonSerializer.Deserialize<CheckpointCommit>(bytes);
            if (commit is { Version: 2, Journal: null } ||
                commit is { Version: 2, Checksum: null } ||
                commit?.Checksum != null && commit.Checksum != commit.ComputeChecksum())
                throw new JsonException("Invalid journal checksum");
            Guard.Data(commit is { Version: 1 or 2, Slot: >= 0 and <= 1, Digest: not null } &&
                (commit.Digest.Length == 64 && commit.Digest.All(Uri.IsHexDigit) ||
                 commit.Version == 1 && commit.Digest.Length == 0) &&
                (commit.Version != 1 || commit.Journal == null),
                "Invalid checkpoint commit marker");
            return commit;
        }, () => null);
}
