using SpaceBattle.Game.Match;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task AllAcknowledgedOrdersSurviveHandoff(bool planned, bool damagedSlot)
    {
        var path = _dir.CreateSubdirectory("standby").FullName;
        var games = new List<(string Token, Guid Id)>();
        await using (var primary = Make(400))
        {
            for (var i = 0; i < 5; i++)
            {
                var token = await primary.Register();
                var player = (await primary.Connect(token))!;
                var id = await Start(primary, player);
                games.Add((token, id));
                Assert.IsNotType<Failure>(await primary.Send(player,
                    new("act", Game: id, Tick: 1, Action: PlayerAction.TurnRight)));
            }
            // При аварии резерв получает только файлы, доступные до DisposeAsync.
            if (!planned) CopyStorage(path);
        }
        if (planned) CopyStorage(path);
        if (damagedSlot)
        {
            foreach (var (_, id) in games)
                File.WriteAllText(CommittedSlot(Path.Combine(path, "matches"), id), "{");
        }

        await using var standby = Make(800, path: path);
        await standby.Restore();
        foreach (var (token, id) in games)
        {
            var player = (await standby.Connect(token))!;
            Assert.Equal(id, (await Info(standby, player)).Game);
            Assert.Equal(new Failure("stale-game-or-tick"), await standby.Send(player,
                new("act", Game: id, Tick: 1, Action: PlayerAction.TurnLeft)));
        }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        while (games.Any(game => new JsonCheckpoints(path).Candidates(game.Id).First().State.Elapsed < 2))
            await Task.Delay(20, timeout.Token);
        foreach (var (_, id) in games)
        {
            var saved = new JsonCheckpoints(path).Candidates(id).First();
            Assert.Empty(saved.Pending!);
            Assert.Equal(new Receipt(1, PlayerAction.TurnRight, null), Assert.Single(saved.Last).Value);
        }
    }

    private void CopyStorage(string target)
    {
        foreach (var entry in Directory.GetFiles(_dir.FullName, "*.json*"))
            File.Copy(entry, Path.Combine(target, Path.GetFileName(entry)));
        var matches = Directory.CreateDirectory(Path.Combine(target, "matches"));
        foreach (var file in Directory.GetFiles(Path.Combine(_dir.FullName, "matches"), "*.json"))
            File.Copy(file, Path.Combine(matches.FullName, Path.GetFileName(file)));
    }

    [Fact]
    public async Task FailedWriteDoesNotAcknowledgeOrReserveTheTurn()
    {
        await using var server = Make(500);
        var player = await New(server);
        var id = await Start(server, player);
        var folder = Path.Combine(_dir.FullName, "matches");
        Directory.Move(folder, folder + "-offline");
        var request = new Request("act", Game: id, Tick: 1, Action: PlayerAction.Fire);
        Assert.Equal(new Failure("storage-unavailable"), await server.Send(player, request));
        var unchanged = await State(server, player);
        Assert.Equal(0, unchanged.State.Elapsed);
        Assert.Null(unchanged.Last);
        Directory.Move(folder + "-offline", folder);
        Assert.IsNotType<Failure>(await server.Send(player, request));
        var saved = new JsonCheckpoints(_dir.FullName).Candidates(id).First();
        Assert.Empty(saved.Pending!);
        Assert.Equal(new Receipt(1, PlayerAction.Fire, null), saved.Last[player.Player]);
    }

    [Fact]
    public async Task DisconnectAndReplacementPersistCancellationWithoutRemovingNewOrders()
    {
        await using var server = Make();
        var token = await server.Register();
        var first = (await server.Connect(token))!;
        var id = await Start(server, first);
        var store = new JsonCheckpoints(_dir.FullName);
        var request = new Request("act", Game: id, Tick: 1, Action: PlayerAction.Fire);
        var original = server.Send(first, request);
        Assert.Equal(new Failure("limit"), await server.Send(first, request));
        var second = (await server.Connect(token))!;
        Assert.Equal(new Failure("inactive"), await original);
        var replacement = server.Send(second, request);
        await server.Disconnect(first);
        Assert.Equal(new Failure("limit"), await server.Send(second, request));
        await server.Disconnect(second);
        Assert.Equal(new Failure("inactive"), await replacement);
        Assert.Empty(store.Candidates(id).First().Pending!);
    }
}
