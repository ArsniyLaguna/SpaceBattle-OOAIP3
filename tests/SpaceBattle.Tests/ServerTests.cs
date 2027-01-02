using Microsoft.Extensions.Logging.Abstractions;
using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;
using SpaceBattle.Server;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests : IDisposable
{
    [Theory]
    [InlineData(2, 1, 0, 15)]
    [InlineData(1, 2, 1, -15)]
    [InlineData(3, 3, null, 0)]
    public void WinnerAndRatingAgreeForBothTeams(int a, int b, int? winner, int changeA)
    {
        var result = new MatchResult(a, b, [new("B", 1, 0, 0), new("A", 0, 0, 0)]);
        Assert.Equal(winner, result.Winner);
        var changes = Rating.Changes(result, 15);
        Assert.Equal(changeA, changes["A"]);
        Assert.Equal(-changeA, changes["B"]);
    }

    private static string CommittedSlot(string folder, Guid id)
    {
        using var marker = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, $"{id}.commit.json")));
        var slot = marker.RootElement.GetProperty("Slot").GetInt32();
        return Path.Combine(folder, $"{id}.{slot}.json");
    }

    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory();
    private static string Config => Path.Combine(AppContext.BaseDirectory, "config");
    private static MatchRules Rules => GameSettings.Load(Path.Combine(Config, "match.json")).Match;
    private MatchServer Make(int ms = 60000, int duration = 120, string? path = null)
    {
        path ??= _dir.FullName;
        return new(new JsonUsers(path), new JsonCheckpoints(path), new(64, ms, [2, 5], 1000, 15, path),
            new(Rules with { Duration = duration }, []), NullLogger<MatchServer>.Instance);
    }
    public void Dispose() => _dir.Delete(true);
    private static async Task<Connection> New(MatchServer server) => (await server.Connect(await server.Register()))!;
    private static async Task<RoomInfo[]> Rooms(MatchServer server, Connection user) =>
        Assert.IsType<RoomInfo[]>(await server.Send(user, new("rooms")));
    private static async Task<View> State(MatchServer server, Connection user) =>
        Assert.IsType<View>(await server.Send(user, new("state")));

    private static async Task<Guid> Start(MatchServer server, Connection first)
    {
        await server.Send(first, new("create", Size: 2));
        var room = Assert.Single(await Rooms(server, first));
        for (int i = 0; i < 3; i++) await server.Send(await New(server), new("join", room.Id));
        return room.Id;
    }

    [Fact]
    public async Task RouterPreservesErrorPriorityAndDoesNotMutateRoomsOnFailure()
    {
        await using var server = Make();
        var token = await server.Register();
        var link = (await server.Connect(token))!;
        async Task<string> Error(Request request) =>
            Assert.IsType<Failure>(await server.Send(link, request)).Error;

        Assert.Equal("invalid-request", await Error(new(null!)));
        Assert.Equal("invalid-request", await Error(new("create")));
        Assert.Equal("invalid-request", await Error(new("create", Size: 0)));
        Assert.Equal("invalid-request", await Error(new("join")));
        Assert.Equal("room-unavailable", await Error(new("join", Guid.Empty)));
        Assert.Equal("no-game", await Error(new("act")));
        Assert.Null(Assert.IsType<PlayerInfo>(await server.Send(link, new("me"))).Result);
        Assert.Empty(await Rooms(server, link));

        await server.Send(link, new("create", Size: 2));
        Assert.Equal("already-participating", await Error(new("join")));
        Assert.Equal("already-participating", await Error(new("create")));
        var replacement = (await server.Connect(token))!;
        Assert.Equal("session-expired", await Error(new("join")));
        Assert.Equal("session-expired", await Error(new(null!)));
        Assert.Single(await Rooms(server, replacement));
    }

    [Fact]
    public void RenameDoesNotWriteForUnknownTokenAndPersistsForKnownToken()
    {
        var users = new JsonUsers(_dir.FullName);
        var hash = new string('A', 64);
        Assert.Null(users.Rename(hash, ""));
        Assert.False(File.Exists(Path.Combine(_dir.FullName, "users.json")));
        var profile = users.Register(hash, 1000);
        Assert.Equal(profile.Id, users.Rename(hash, "Пилот")!.Id);
        Assert.Throws<ArgumentException>(() => users.Rename(hash, ""));
        Assert.Equal("Пилот", new JsonUsers(_dir.FullName).Find(hash)!.Name);
    }

    [Fact]
    public async Task LastSeatIsExclusiveAndStaleDisconnectCannotRemoveNewConnection()
    {
        await using var server = Make();
        Assert.Null(await server.Connect("unknown"));
        var token = await server.Register();
        var old = (await server.Connect(token))!;
        Assert.IsType<Failure>(await server.Send(old, new("create", Size: 3)));
        await server.Send(old, new("create", Size: 2));
        var owner = (await server.Connect(token))!;
        await server.Disconnect(old);
        Assert.IsType<Failure>(await server.Send(old, new("rooms")));
        var id = Assert.Single(await Rooms(server, owner)).Id;
        var a = await New(server);
        await server.Send(a, new("join", id));
        await server.Disconnect(owner);
        Assert.Equal(1, Assert.Single(await Rooms(server, a)).Count);
        await server.Send(a, new("leave"));
        Assert.Empty(await Rooms(server, a));
        await server.Send(a, new("create", Size: 2));
        id = Assert.Single(await Rooms(server, a)).Id;
        var join = new Request("join", id);
        await server.Send(await New(server), join);
        await server.Send(await New(server), join);
        var b = await New(server);
        var c = await New(server);
        var replies = await Task.WhenAll(server.Send(b, join), server.Send(c, join));
        Assert.IsNotType<Failure>(replies[0]);
        Assert.IsType<Failure>(replies[1]);
        Assert.Empty(await Rooms(server, a));
        Assert.Equal(4, (await State(server, b)).State.Players.Count);
        Assert.IsType<Failure>(await server.Send(c, new("state")));
        Assert.IsType<Failure>(await server.Send(b, new("create", Size: 5)));
    }

    [Fact]
    public async Task ParallelMatchesRejectWrongTargetsAndCancelPendingOrdersOnDisconnect()
    {
        await using var server = Make(300);
        var token = await server.Register();
        var a = (await server.Connect(token))!;
        var b = await New(server);
        var id = await Start(server, a);
        var other = await Start(server, b);
        var state = await State(server, a);
        var turn = new Request("act", Action: PlayerAction.TurnLeft, Game: id, Tick: state.State.Elapsed + 1);
        Assert.IsType<Failure>(await server.Send(a, turn with { Game = other }));
        Assert.IsType<Failure>(await server.Send(b, turn));
        var pending = server.Send(a, turn);
        Assert.Equal(new Failure("limit"), await server.Send(a, turn));
        await server.Disconnect(a);
        Assert.Equal(new Failure("inactive"), await pending);
        await Task.Delay(650);
        var resumed = (await server.Connect(token))!;
        var next = await State(server, resumed);
        Assert.True(next.State.Elapsed > state.State.Elapsed);
        Assert.True((await State(server, b)).State.Elapsed > 0);
        Assert.Null(next.Last);
        Assert.Equal(state.State.Players, next.State.Players);
        Assert.IsType<Failure>(await server.Send(resumed, turn));
        Assert.IsType<Failure>(await server.Send(resumed, new("create", Size: 2)));
    }

    [Fact]
    public async Task CopyToAnotherDirectoryRestoresExactCompletedTickAndRecoversFromCorruption()
    {
        var target = _dir.CreateSubdirectory("copy").FullName;
        string token;
        Guid id;
        View expected;
        string player;
        await using (var server = Make(500))
        {
            token = await server.Register();
            var a = (await server.Connect(token))!;
            player = a.Player;
            id = await Start(server, a);
            await server.Send(a, new("act", Game: id, Action: PlayerAction.RequestSupply, Tick: 1));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            while ((await State(server, a)).State.Elapsed < 1) await Task.Delay(10, timeout.Token);
            await server.Send(a, new("act", Game: id, Action: PlayerAction.RequestSupply, Tick: 2));
            while ((await State(server, a)).State.Elapsed < 2) await Task.Delay(10, timeout.Token);
            expected = await State(server, a);
            Assert.Equal("delivering", expected.Last!.Refusal);
        }
        // Между ответом state и остановкой таймер может завершить ещё один такт.
        // Независимо воспроизводим приказы до последнего зафиксированного такта.
        var saved = new JsonCheckpoints(_dir.FullName).Candidates(id).First();
        Assert.True(saved.State.Elapsed >= expected.State.Elapsed);
        string[] Team(int team) => expected.State.Players.Where(p => p.Team == team).Select(p => p.Player).ToArray();
        var rules = Rules with { TeamSize = 2 };
        var control = new BattleMatch(Team(0), Team(1), rules, MeteorSequence.Create(rules, saved.Seed));
        for (int tick = 1; tick <= saved.State.Elapsed; tick++)
        {
            if (tick <= 2) control.Submit(player, PlayerAction.RequestSupply);
            control.Tick();
        }
        Assert.Equal(JsonSerializer.Serialize(control.Capture()), JsonSerializer.Serialize(saved.State));
        expected = expected with { State = control.Observe() };
        foreach (var entry in Directory.GetFiles(_dir.FullName, "*.json*"))
            File.Copy(entry, Path.Combine(target, Path.GetFileName(entry)));
        Directory.CreateDirectory(Path.Combine(target, "matches"));
        foreach (var f in Directory.GetFiles(Path.Combine(_dir.FullName, "matches")))
            File.Copy(f, Path.Combine(target, "matches", Path.GetFileName(f)));
        await using (var recovered = Make(path: target))
        {
            await recovered.Restore();
            var actual = await State(recovered, (await recovered.Connect(token))!);
            Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));
        }
        File.WriteAllText(CommittedSlot(Path.Combine(target, "matches"), id), "{");
        Assert.Equal(expected.State.Elapsed, new JsonCheckpoints(target).Candidates(id).First().State.Elapsed);
    }

    [Fact]
    public async Task CompletedGameReleasesMembersAndDoesNotApplyRatingTwice()
    {
        await using var server = Make(20, 2);
        var player = await New(server);
        var game = await Start(server, player);
        var users = new JsonUsers(_dir.FullName);
        for (var i = 0; i < 100 && users.Result(game) == null; i++)
        {
            await Task.Delay(20);
            users = new JsonUsers(_dir.FullName);
        }
        Assert.NotNull(users.Result(game));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        while ((await Info(server, player)).Game != null || new JsonCheckpoints(_dir.FullName).Ids().Any())
            await Task.Delay(10, timeout.Token);
        Assert.IsType<Failure>(await server.Send(player, new("state")));
        Assert.IsNotType<Failure>(await server.Send(player, new("create", Size: 2)));
        Assert.Empty(new JsonCheckpoints(_dir.FullName).Ids());
        var a = users.Register(new string('A', 64), 10);
        var b = users.Register(new string('B', 64), 100);
        var result = new MatchResult(0, 1, [new(a.Id, 0, 0, 1), new(b.Id, 1, 1, 0)]);
        var id = Guid.NewGuid();
        Assert.Throws<InvalidDataException>(() => users.Complete(id, result, Rating.Changes(result, 15)));
        users.Begin(id, [a.Id, b.Id]);
        users.Complete(id, result, Rating.Changes(result, 15));
        users.Complete(id, result, Rating.Changes(result, 15));
        Assert.Equal(0, users.Find(new string('A', 64))!.Rating);
        Assert.Equal(115, users.Find(new string('B', 64))!.Rating);
    }

    [Fact]
    public async Task OnlyOneWriterCanAcquireTheDirectoryAndStandbyCanTakeOverAfterRelease()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Task<StorageLease> waiting;
        using (var primary = new StorageLease(_dir.FullName))
        {
            Assert.Throws<IOException>(() => new StorageLease(_dir.FullName));
            waiting = StorageLease.Acquire(_dir.FullName, 20, timeout.Token);
            Assert.False(waiting.IsCompleted);
        }
        using var standby = await waiting;
    }

    [Fact]
    public async Task RealHttpAndWebSocketValidateIdentityAndRejectForgedPlayer()
    {
        var config = _dir.FullName;
        foreach (var file in new[] { "match.json", "map.json" }) File.Copy(Path.Combine(Config, file), Path.Combine(config, file));
        File.WriteAllText(Path.Combine(config, "server.json"), JsonSerializer.Serialize(new ServerOptions(16, 100, [2], 1000, 15, config)));
        await using var app = await ServerHost.Build(["--configDir", config, "--urls", "http://127.0.0.1:0"]);
        await app.StartAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ct = timeout.Token;
        var address = app.Urls.Single();
        using var client = new HttpClient();
        var response = await client.PostAsync(address + "/register", null, ct);
        var token = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement.GetProperty("token").GetString();
        Assert.DoesNotContain(token!, File.ReadAllText(Path.Combine(config, "users.json")));
        using var named = await client.PostAsync(address + "/register", new StringContent("{\"name\":\"Пилот\"}", Encoding.UTF8, "application/json"), ct);
        Assert.True(named.IsSuccessStatusCode);
        using var rejected = await client.PostAsync(address + "/register", new StringContent("{\"name\":\"x\"}", Encoding.UTF8, "application/json"), ct);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, rejected.StatusCode);
        using var oversized = await client.PostAsync(address + "/register",
            new StringContent(new string(' ', 4097), Encoding.UTF8, "application/json"), ct);
        Assert.Equal(System.Net.HttpStatusCode.RequestEntityTooLarge, oversized.StatusCode);
        using var tooLargeWithName = await client.PostAsync(address + "/register?name=Pilot",
            new StringContent(new string(' ', 4097)), ct);
        Assert.Equal(System.Net.HttpStatusCode.RequestEntityTooLarge, tooLargeWithName.StatusCode);
        using var brokenName = await client.PostAsync(address + "/register",
            new StringContent("""{"name":"\uD800"}"""), ct);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, brokenName.StatusCode);
        var uri = new Uri(address.Replace("http:", "ws:") + "/play");
        using var invalid = new ClientWebSocket();
        await Assert.ThrowsAsync<WebSocketException>(() => invalid.ConnectAsync(uri, ct));
        using var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Authorization", "Bearer " + token);
        await socket.ConnectAsync(uri, ct);
        async Task<string> Call(string json)
        {
            await socket.SendAsync(Encoding.UTF8.GetBytes(json).AsMemory(), WebSocketMessageType.Text, true, ct);
            var buffer = new byte[4096];
            var reply = await socket.ReceiveAsync(buffer.AsMemory(), ct);
            return Encoding.UTF8.GetString(buffer, 0, reply.Count);
        }
        Assert.Contains("invalid-json", await Call("""{"op":"act","player":"someone"}"""));
        Assert.Contains("invalid-json", await Call("""{"op":"act","action":"1"}"""));
        Assert.Contains("invalid-json", await Call("""{"op":"act","action":1}"""));
        Assert.Contains("no-game", await Call("""{"op":"act","action":"fire"}"""));
        Assert.Contains("invalid-json", await Call("""{"op":"act","action":"TurnRight, Fire"}"""));
        Assert.Contains("invalid-json", await Call("""{"op":"create","size":2,"rules":{"meteorShape":"Square, Circle"}}"""));
        Assert.Contains("rating", await Call("""{"op":"me"}"""));
        Assert.Contains("invalid-json", await Call("""{"op":"create","size":2,"rules":{"ticksPerSecond":8}}"""));
        Assert.Contains("invalid-rules", await Call("""{"op":"create","size":2,"rules":{"maxHull":0}}"""));
        Assert.Contains("invalid-rules", await Call("""{"op":"create","size":2,"rules":{"maxAmmo":2,"ammoPerShot":3}}"""));
        Assert.Contains("invalid-request", await Call("""{"op":"join","rules":{"maxHull":500}}"""));
        Assert.Equal("[]", await Call("""{"op":"rooms"}"""));
        Assert.Contains("room", await Call("""{"op":"create","size":2,"rules":{"maxHull":240,"torpedoDamage":35}}"""));
        var rooms = JsonSerializer.Deserialize<JsonElement>(await Call("""{"op":"rooms"}"""));
        var rules = rooms[0].GetProperty("settings").GetProperty("rules");
        Assert.Equal(2, rules.GetProperty("teamSize").GetInt32());
        Assert.Equal(240, rules.GetProperty("maxHull").GetInt32());
        Assert.Equal(35, rules.GetProperty("torpedoDamage").GetInt32());
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, ct);
        await app.StopAsync(ct);
    }
}
