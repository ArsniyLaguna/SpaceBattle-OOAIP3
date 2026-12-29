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

    private static async Task WaitForRecovery(MatchServer server, Connection user, Request request)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        while (await server.Send(user, request) is Failure) await Task.Delay(20, limit.Token);
    }

    [Fact]
    public async Task MissingRosterIsRebuiltWithoutReplacingExistingRoster()
    {
        Guid id;
        string token;
        await using (var primary = Make())
        {
            token = await primary.Register();
            id = await Start(primary, (await primary.Connect(token))!);
        }
        var store = new JsonCheckpoints(_dir.FullName);
        var saved = Assert.Single(store.Candidates(id));
        var roster = Path.Combine(_dir.FullName, "matches", $"{id}.members");
        File.Delete(roster);
        store.Save(saved);
        Assert.Equal(saved.State.Players.Select(p => p.Player), store.Members(id));
        var prior = File.ReadAllText(roster) + " ";
        File.WriteAllText(roster, prior);
        store.Save(saved);
        Assert.Equal(prior, File.ReadAllText(roster));
    }

    [Fact]
    public async Task LobbyFileOverridesServerModesAndInvalidFileIsRejected()
    {
        var config = _dir.FullName;
        var path = Path.Combine(config, "lobby.json");
        var args = new[] { "--configDir", config, "--urls", "http://127.0.0.1:0" };
        File.WriteAllText(Path.Combine(config, "server.json"),
            JsonSerializer.Serialize(new ServerOptions(16, 100, [2], 1000, 15, config)));
        File.WriteAllText(path, "{");
        await Assert.ThrowsAsync<JsonException>(() => ServerHost.Build(args));
        File.WriteAllText(path, JsonSerializer.Serialize(new LobbyOptions([5])));
        await using var app = await ServerHost.Build(args);
        var server = (MatchServer)app.Services.GetService(typeof(MatchServer))!;
        var user = await New(server);
        Assert.Equal([5], Assert.IsType<int[]>(await server.Send(user, new("modes"))));
    }

    [Fact]
    public async Task LastMemberLeavingRemovesOnlyTheirRoom()
    {
        await using var server = Make();
        var owner = await New(server);
        var member = await New(server);
        var other = await New(server);
        await server.Send(owner, new("create", Size: 2));
        var id = Assert.Single(await Rooms(server, owner)).Id;
        await server.Send(member, new("join", id));
        await server.Send(other, new("create", Size: 5));
        var second = (await Info(server, other)).Room;
        await server.Disconnect(owner);
        Assert.Equal(id, (await Info(server, member)).Room);
        Assert.Equal(1, (await Rooms(server, member)).Single(r => r.Id == id).Count);
        Assert.True(JsonSerializer.SerializeToElement(await server.Send(member, new("leave"))).GetProperty("left").GetBoolean());
        Assert.False(JsonSerializer.SerializeToElement(await server.Send(member, new("leave"))).GetProperty("left").GetBoolean());
        Assert.Equal(second, Assert.Single(await Rooms(server, other)).Id);
        Assert.Equal(new Failure("room-unavailable"), await server.Send(member, new("join", id)));
    }

    [Fact]
    public async Task MissingRosterDoesNotBlockOtherPlayers()
    {
        Guid id;
        string token;
        await using (var primary = Make())
        {
            token = await primary.Register();
            id = await Start(primary, (await primary.Connect(token))!);
        }
        var folder = Path.Combine(_dir.FullName, "matches");
        var marker = Path.Combine(folder, $"{id}.commit.json");
        var roster = Path.Combine(folder, $"{id}.members");
        File.Move(marker, marker + ".offline");
        Directory.CreateDirectory(marker);
        File.WriteAllText(roster, "[]");
        await using var standby = Make();
        await standby.Restore();
        var player = await New(standby);
        var create = new Request("create", Size: 2);
        Assert.IsNotType<Failure>(await standby.Send(player, create));
        var owner = (await standby.Connect(token))!;
        Assert.Equal(new Failure("already-participating"), await standby.Send(owner, create));
        Directory.Delete(marker);
        File.Move(marker + ".offline", marker);
        await WaitForRecovery(standby, owner, new("state"));
        Assert.Single(await Rooms(standby, player));
    }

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
        using var cleanup = new CancellationTokenSource(3000);
        while (Directory.EnumerateFiles(path).Any()) await Task.Delay(20, cleanup.Token);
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
        foreach (var i in new[]{"0","1","latest"}) File.WriteAllText(Path.Combine(dir, $"{broken}.{i}.json"), "{");
        await using var restored = Make();
        await restored.Restore();
        var first = (await restored.Connect(a))!;
        Assert.Null((await Info(restored, first)).Game);
        Assert.IsNotType<Failure>(await restored.Send(first, new("create", Size: 2)));
        Assert.Equal(valid, (await State(restored, (await restored.Connect(b))!)).Game);
        var damaged = Path.Combine(dir, "damaged");
        using var cleanup = new CancellationTokenSource(3000);
        while (!Directory.Exists(damaged) || Directory.GetFiles(damaged).Length < 5)
            await Task.Delay(20, cleanup.Token);
        Assert.Equal(5, Directory.GetFiles(damaged).Length);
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

    [Fact]
    public async Task InitialWriteFailureClosesRoomAndKeepsConnections()
    {
        await using var server = Make();
        var owner = await New(server);
        await server.Send(owner, new("create", Size: 2));
        var join = new Request("join", (await Info(server, owner)).Room);
        await server.Send(await New(server), join);
        await server.Send(await New(server), join);
        var last = await New(server);
        Directory.Move(Path.Combine(_dir.FullName, "matches"), Path.Combine(_dir.FullName, "offline"));
        Assert.Equal(new Failure("match-aborted"), await server.Send(last, join));
        Assert.Empty(await Rooms(server, owner));
        Assert.Null((await Info(server, owner)).Room);
        Assert.Null((await Info(server, last)).Game);
    }

    [Fact]
    public void ReadsV1AndWritesOnlyCurrentStateInV2()
    {
        var store = new JsonCheckpoints(_dir.FullName);
        var id = Guid.NewGuid();
        var old = new
        {
            Id = id, Settings = new Settings(Rules with { TeamSize = 2 }, []),
            Players = new[] { "a", "b", "c", "d" }, Seed = 123,
            Ticks = new Intent[][] { [new("a", PlayerAction.Move)] }
        };
        var payload = JsonSerializer.SerializeToUtf8Bytes(old);
        var legacy = new { Version = 1, Payload = payload,
            Digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)) };
        var path = Path.Combine(_dir.FullName, "matches", $"{id}.1.json");
        File.WriteAllText(path, JsonSerializer.Serialize(legacy));
        var saved = Assert.Single(store.Candidates(id));
        Assert.Equal(1, saved.State.Elapsed);
        Assert.Equal(48, saved.State.Players.Single(p => p.Player == "a").Fuel);
        store.Save(saved);
        using var envelope = JsonDocument.Parse(File.ReadAllText(Path.Combine(_dir.FullName, "matches", $"{id}.latest.json")));
        Assert.Equal(2, envelope.RootElement.GetProperty("Version").GetInt32());
        using var current = JsonDocument.Parse(envelope.RootElement.GetProperty("Payload").GetBytesFromBase64());
        Assert.False(current.RootElement.TryGetProperty("Ticks", out _));
    }

    [Fact]
    public void FailedReplicaWriteCannotRecoverAnUnacknowledgedSameTickOrder()
    {
        var store = new JsonCheckpoints(_dir.FullName);
        var id = Guid.NewGuid();
        var rules = Rules with { TeamSize = 1 };
        var match = new BattleMatch(["a"], ["b"], rules, MeteorSequence.Create(rules, 7));
        var confirmed = new Checkpoint(id, 7, match.Capture(), [], []);
        store.Save(confirmed);

        var replica = Path.Combine(_dir.FullName, "matches", $"{id}.latest.json");
        File.Delete(replica);
        Directory.CreateDirectory(replica); // Atomic replacement of the second copy now fails.
        var refused = confirmed with { Pending = [new Intent("a", PlayerAction.Fire)] };
        Assert.ThrowsAny<IOException>(() => store.Save(refused));

        var recovered = Assert.Single(store.Candidates(id));
        Assert.Empty(recovered.Pending!);
    }

    [Fact]
    public void CommittedSnapshotSurvivesCorruptionOfEitherDataCopy()
    {
        var store = new JsonCheckpoints(_dir.FullName);
        var id = Guid.NewGuid();
        var rules = Rules with { TeamSize = 1 };
        var match = new BattleMatch(["a"], ["b"], rules, MeteorSequence.Create(rules, 8));
        var saved = new Checkpoint(id, 8, match.Capture(), [], []);
        store.Save(saved);
        var folder = Path.Combine(_dir.FullName, "matches");
        var marker = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, $"{id}.commit.json")));
        var slot = marker.RootElement.GetProperty("Slot").GetInt32();
        marker.Dispose();
        File.WriteAllText(Path.Combine(folder, $"{id}.{slot}.json"), "{");
        Assert.Equal(saved.State.Elapsed, Assert.Single(store.Candidates(id)).State.Elapsed);
    }
}
