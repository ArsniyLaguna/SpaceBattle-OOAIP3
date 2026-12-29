using System.Text.Json;
using SpaceBattle.Client;
using SpaceBattle.Game.Match;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests
{
    [Fact]
    public void RegistrationIsIncrementalAndBothCopiesRecoverBeforeAndAfterCompaction()
    {
        var path = Path.Combine(_dir.FullName, "users.json");
        var users = new JsonUsers(_dir.FullName);
        var key = new string('A', 64);
        var other = new string('B', 64);
        var winner = users.Register(key, int.MaxValue - 1);
        var before = File.ReadAllBytes(path);
        var loser = users.Register(other, 1);
        Assert.Equal(before, File.ReadAllBytes(path));
        File.Delete(path);
        File.WriteAllText(Assert.Single(Directory.GetFiles(_dir.FullName, "registration-*.json")), "{");
        users = new JsonUsers(_dir.FullName);
        Assert.Equal(loser, users.Find(other));
        var result = new MatchResult(1, 0, [new(winner.Id, 0, 1, 0), new(loser.Id, 1, 0, 1)]);
        var id = Guid.NewGuid();
        users.Begin(id, [winner.Id, loser.Id]);
        users.Complete(id, result, Rating.Changes(result, 15));
        Assert.Empty(Directory.GetFiles(_dir.FullName, "registration-*"));
        File.WriteAllText(path, "{}");
        users = new JsonUsers(_dir.FullName);
        Assert.Equal(int.MaxValue, users.Find(key)!.Rating);
        Assert.Equal(0, users.Find(other)!.Rating);
        Assert.Equal(id, users.Find(key)!.LastGame);
        Assert.True(users.Closed(id));
    }

    [Fact]
    public async Task EmptyTickRetriesAfterTemporaryFailure()
    {
        await using var server = Make(200);
        var owner = await New(server);
        var id = await Start(server, owner);
        var marker = Path.Combine(_dir.FullName, "matches", $"{id}.commit.json.tmp");
        Directory.CreateDirectory(marker);
        await Task.Delay(350);
        Assert.Equal(0, (await State(server, owner)).State.Elapsed);
        Directory.Delete(marker);
        using var limit = new CancellationTokenSource(3000);
        while ((await State(server, owner)).State.Elapsed == 0) await Task.Delay(20, limit.Token);
        Assert.Equal(id, (await Info(server, owner)).Game);
    }

    [Fact]
    public async Task StandbyFailsPromptlyWhenStorageIsAFile()
    {
        var path = Path.Combine(_dir.FullName, "file");
        File.WriteAllText(path, "");
        using var limit = new CancellationTokenSource(1000);
        await Assert.ThrowsAnyAsync<IOException>(() => StorageLease.Acquire(path, 10, limit.Token));
    }

    [Fact]
    public void VerifyEnforcesAllPerformanceThresholds()
    {
        var good = new NetworkReport(4, 1, 4, 95, 91, 0, 0, 500, 7, 100, 250, 4, 5, 0,
            100, 20, 200, 5.25, 30, 4, 5);
        Assert.True(good.Pass);
        Assert.False((good with { ActP95Ms = 201 }).Pass);
        Assert.False((good with { Accepted = 94 }).Pass);
        Assert.False((good with { MatchSeconds = 5.26 }).Pass);
        Assert.False((good with { ResultsRechecked = 3 }).Pass);
        Assert.False((good with { Controlled = 3 }).Pass);
    }

    [Fact]
    public void ClientRejectsForeignResultsAndMismatchedReceipts()
    {
        var game = Guid.NewGuid();
        var order = new OrderConfirmation(game, 4, "Fire");
        JsonElement ViewOf(Guid id, int tick, string action) => JsonSerializer.SerializeToElement(new
        {
            game = id, state = new { elapsed = 4 }, last = new { tick, action, refusal = (string?)null }
        });
        JsonElement Final(Guid lastGame) => JsonSerializer.SerializeToElement(new
        {
            game = (Guid?)null, abortedGame = (Guid?)null, profile = new { lastGame }, result = new { scoreA = 1 }
        });
        Assert.Throws<InvalidDataException>(() => order.Queued(JsonSerializer.SerializeToElement(new { queued = 3 })));
        Assert.Throws<InvalidDataException>(() => order.Receipt(ViewOf(Guid.NewGuid(), 4, "Fire")));
        Assert.Throws<InvalidDataException>(() => order.Receipt(ViewOf(game, 3, "Fire")));
        Assert.Throws<InvalidDataException>(() => order.Receipt(ViewOf(game, 4, "Move")));
        Assert.NotNull(order.Receipt(ViewOf(game, 4, "Fire")));
        Assert.False(order.HasResult(Final(Guid.NewGuid())));
        Assert.True(order.HasResult(Final(game)));
    }
}
