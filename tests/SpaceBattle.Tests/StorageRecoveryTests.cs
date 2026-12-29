using SpaceBattle.Game.Match;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingMarkerKeepsSameTickOrdersAndCancellations(bool damageSlot)
    {
        Guid id;
        string player;
        await using (var server = Make(400))
        {
            var owner = await New(server);
            player = owner.Player;
            id = await Start(server, owner);
            Assert.IsNotType<Failure>(await server.Send(owner, new("act", Game: id, Tick: 1, Action: PlayerAction.Fire)));
        }
        var folder = Path.Combine(_dir.FullName, "matches");
        var marker = Path.Combine(folder, $"{id}.commit.json");
        if (damageSlot) File.WriteAllText(CommittedSlot(folder, id), "{");
        File.Delete(marker);
        var store = new JsonCheckpoints(_dir.FullName);
        var saved = Assert.Single(store.Candidates(id));
        var shot = new Intent(player, PlayerAction.Fire);
        Assert.Empty(saved.Pending!);
        Assert.Equal(new Receipt(1, PlayerAction.Fire, null), saved.Last[player]);
        var second = new Intent(saved.State.Players.First(p => p.Player != player).Player, PlayerAction.Move);
        store.Save(saved with { Pending = [shot, second] });
        File.WriteAllText(marker, "{");
        Assert.Equal(new[] { shot, second }, Assert.Single(store.Candidates(id)).Pending);
        store.Save(saved with { Pending = [second] });
        File.Delete(marker);
        Assert.Equal(second, Assert.Single(Assert.Single(store.Candidates(id)).Pending!));
    }

    [Fact]
    public async Task InterruptedCommitNeverPromotesAnUnacknowledgedOrder()
    {
        Guid id;
        await using (var server = Make()) id = await Start(server, await New(server));
        var store = new JsonCheckpoints(_dir.FullName);
        var saved = Assert.Single(store.Candidates(id));
        var marker = Path.Combine(_dir.FullName, "matches", $"{id}.commit.json");
        Directory.CreateDirectory(marker + ".tmp");
        var shot = new Intent(saved.State.Players.First().Player, PlayerAction.Fire);
        var error = Record.Exception(() => store.Save(saved with { Pending = [shot] }));
        Assert.True(error is IOException or UnauthorizedAccessException);
        Assert.Empty(Assert.Single(store.Candidates(id)).Pending!);
        File.Delete(marker);
        Assert.Throws<IOException>(() => store.Candidates(id).ToArray());
    }

    [Fact]
    public async Task MissingBothMarkersWaitsWithoutGuessingOrOverwriting()
    {
        Guid id;
        string token;
        await using (var server = Make())
        {
            token = await server.Register();
            id = await Start(server, (await server.Connect(token))!);
        }
        var path = Path.Combine(_dir.FullName, "matches", id.ToString());
        var store = new JsonCheckpoints(_dir.FullName);
        var saved = Assert.Single(store.Candidates(id));
        File.Delete(path + ".commit.json");
        File.Move(path + ".backup.json", path + ".offline");
        Assert.Throws<IOException>(() => store.Save(saved));
        await using var standby = Make();
        await standby.Restore();
        var player = (await standby.Connect(token))!;
        Assert.Equal(new Failure("already-participating"), await standby.Send(player, new("create", Size: 2)));
        File.Move(path + ".offline", path + ".backup.json");
        await WaitForRecovery(standby, player, new("state"));
        Assert.Equal(id, (await State(standby, player)).Game);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WholeStorageOutageCannotAnnounceAnUnrecordedAbort(bool stopOffline)
    {
        var path = _dir.FullName;
        var hidden = path + "-offline";
        Guid id;
        string token;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        try
        {
            await using var server = Make(100);
            token = await server.Register();
            var owner = (await server.Connect(token))!;
            id = await Start(server, owner);
            Directory.Move(path, hidden);
            while (await server.Send(owner, new("state")) is not Failure { Error: "inactive" })
                await Task.Delay(20, timeout.Token);
            var pending = await Info(server, owner);
            Assert.Equal(id, pending.Game);
            Assert.Null(pending.AbortedGame);
            Assert.Equal(new Failure("already-participating"), await server.Send(owner, new("create", Size: 2)));
            if (!stopOffline)
            {
                Directory.Move(hidden, path);
                while ((await Info(server, owner)).Game != null) await Task.Delay(20, timeout.Token);
                Assert.Equal(id, (await Info(server, owner)).AbortedGame);
                Assert.IsNotType<Failure>(await server.Send(owner, new("create", Size: 2)));
            }
        }
        finally
        {
            if (Directory.Exists(hidden)) Directory.Move(hidden, path);
        }
        await using var restarted = Make();
        await restarted.Restore();
        var info = await Info(restarted, (await restarted.Connect(token))!);
        Assert.Equal(stopOffline ? id : (Guid?)null, info.Game);
        Assert.Equal(1000, info.Profile.Rating);
        Assert.Null(info.Result);
    }
}
