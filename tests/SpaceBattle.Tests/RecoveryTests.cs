using Microsoft.Extensions.Logging.Abstractions;
using SpaceBattle.Game.Match;
using SpaceBattle.Server;
using System.Text.Json;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests
{
    private static async Task<PlayerInfo> Info(MatchServer server, Connection user) =>
        Assert.IsType<PlayerInfo>(await server.Send(user, new("me")));

    [Fact]
    public async Task WaitingRoomVisibleAndClearedOnLeave()
    {
        await using var server = Make();
        var user = await New(server);
        Assert.Equal([2,5], Assert.IsType<int[]>(await server.Send(user, new("modes"))));
        await server.Send(user, new("create", Size: 5));
        Assert.Equal(Assert.Single(await Rooms(server, user)).Id, (await Info(server, user)).Room);
        await server.Send(user, new("leave"));
        Assert.Null((await Info(server, user)).Room);
        Assert.IsType<Failure>(await server.Send(user, new("unknown")));
    }

    [Fact]
    public async Task WriteFailureReleasesEveryoneAndOldFilesCannotReviveCancelledMatch()
    {
        var path = Path.Combine(_dir.FullName, "matches");
        var hidden = path + "-offline";
        Guid id;
        string token;
        await using (var server = Make(100))
        {
            token = await server.Register();
            var players = new[] { (await server.Connect(token))!, await New(server), await New(server), await New(server) };
            await server.Send(players[0], new("create", Size: 2));
            id = (await Info(server, players[0])).Room!.Value;
            foreach (var other in players.Skip(1)) await server.Send(other, new("join", id));
            Directory.Move(path, hidden);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while ((await Info(server, players[0])).Game != null) await Task.Delay(20, timeout.Token);
            foreach (var player in players)
            {
                var info = await Info(server, player);
                Assert.Null(info.Game);
                Assert.Null(info.Room);
                Assert.Null(info.Result);
                Assert.Equal(id, info.AbortedGame);
                Assert.Equal(1000, info.Profile.Rating);
                Assert.IsNotType<Failure>(await server.Send(player, new("create", Size: 2)));
            }
        }
        Directory.Move(hidden, path);
        await using var restarted = Make();
        await restarted.Restore();
        Assert.Null((await Info(restarted, (await restarted.Connect(token))!)).Game);
        Assert.Empty(Directory.GetFiles(path));
    }

    [Fact]
    public async Task DamagedPairDoesNotBlockOtherGames()
    {
        Guid broken, valid;
        string a, b;
        await using (var server = Make())
        {
            a = await server.Register();
            b = await server.Register();
            broken = await Start(server, (await server.Connect(a))!);
            valid = await Start(server, (await server.Connect(b))!);
        }
        var dir = Path.Combine(_dir.FullName, "matches");
        foreach (var i in new[]{0,1}) File.WriteAllText(Path.Combine(dir, $"{broken}.{i}.json"), "{");
        await using var restored = Make();
        await restored.Restore();
        var first = (await restored.Connect(a))!;
        Assert.Null((await Info(restored, first)).Game);
        Assert.IsNotType<Failure>(await restored.Send(first, new("create", Size: 2)));
        Assert.Equal(valid, (await State(restored, (await restored.Connect(b))!)).Game);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(dir, "damaged")).Length);
    }

    [Fact]
    public void SnapshotWithActiveDeliveryAndProjectileContinuesThroughMeteorAndFinalTick()
    {
        var rules = Rules with { TeamSize = 1, Duration = 40, MeteorInterval = 2 };
        var original = new BattleMatch(["a"], ["b"], rules, MeteorSequence.Create(rules, 91));
        original.Tick();
        original.Tick();
        original.Submit("a", PlayerAction.Fire);
        original.Submit("b", PlayerAction.RequestSupply);
        Assert.Throws<InvalidOperationException>(() => original.Capture());
        original.Tick();
        var state = JsonSerializer.Deserialize<MatchSnapshot>(JsonSerializer.Serialize(original.Capture()))!;
        Assert.Single(state.Projectiles);
        Assert.NotNull(state.Players[1].DeliveryAt);
        var copy = BattleMatch.Restore(state, MeteorSequence.Create(rules, 91, state.Elapsed));
        while (original.Result == null)
        {
            Assert.Equal(original.Tick(), copy.Tick());
            Assert.Equal(JsonSerializer.Serialize(original.Observe()), JsonSerializer.Serialize(copy.Observe()));
        }
        var final = BattleMatch.Restore(copy.Capture(), _ => default);
        Assert.Equal(JsonSerializer.Serialize(original.Result), JsonSerializer.Serialize(final.Result));
    }

    [Fact]
    public void RejectsBadMapBeforeFirstRoom()
    {
        Assert.Throws<ArgumentException>(() => new MatchServer(new JsonUsers(_dir.FullName),
            new JsonCheckpoints(_dir.FullName), new(16, 1000, [2,5], 1000, 15, _dir.FullName),
            new(Rules, [new(1,2)]), NullLogger<MatchServer>.Instance));
    }
}
