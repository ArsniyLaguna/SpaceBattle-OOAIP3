using SpaceBattle.Client;
using Xunit;
using SpaceBattle.Server;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;
using System.Net;
using System.Net.WebSockets;
namespace SpaceBattle.Tests;
public sealed partial class ServerTests
{

    [Fact]
    public void LockedBackupAllowsReadingProfiles()
    {
        var users = new JsonUsers(_dir.FullName);
        users.Register(new string('A', 64), 1000);
        JsonUsers loaded;
        var key = new string('A', 64);
        using (File.Open(Path.Combine(_dir.FullName, "users.json.bak"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            loaded = new JsonUsers(_dir.FullName);
            Assert.NotNull(loaded.Find(key));
            Assert.Throws<IOException>(() => loaded.Rename(key, "Пилот"));
        }
        loaded.Rename(key, "Пилот");
        Assert.Equal("Пилот", new JsonUsers(_dir.FullName).Find(key)!.Name);
    }

    [Fact]
    public void LockedRegistrationUsesBackup()
    {
        var users = new JsonUsers(_dir.FullName);
        users.Register(new string('A', 64), 1000);
        var b = users.Register(new string('B', 64), 1000);
        using var locked = File.Open(Path.Combine(_dir.FullName, $"registration-{b.Id}.json"), FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.Equal(b, new JsonUsers(_dir.FullName).Find(new string('B', 64)));
        using var other = File.Open(locked.Name + ".bak", FileMode.Open, FileAccess.Read, FileShare.None);
        var isolated = new JsonUsers(_dir.FullName);
        Assert.Null(isolated.Find(new string('B', 64)));
        Assert.NotNull(isolated.Find(new string('A', 64)));
    }

    [Fact]
    public async Task FailedCleanupDoesNotReservePlayers()
    {
        string token; Guid id;
        await using (var first = Make())
        {
            token = await first.Register();
            id = await Start(first, (await first.Connect(token))!);
        }
        var repo = new JsonUsers(_dir.FullName);
        repo.Abort(id);
        var f = Path.Combine(_dir.FullName, "matches", $"{id}.commit.json");
        File.Move(f, f + ".offline");
        Directory.CreateDirectory(f);
        await using var second = Make();
        await second.Restore();
        var owner = (await second.Connect(token))!;
        Assert.Null((await Info(second, owner)).Game);
        Assert.Equal(new Failure("no-game"), await second.Send(owner, new("state")));
        Assert.IsNotType<Failure>(await second.Send(owner, new("create", Size: 2)));
    }

    private sealed class DelayedCleanup(Guid id) : ICheckpoints
    {
        public readonly TaskCompletionSource Waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly ManualResetEventSlim Allow = new(false);
        private int attempts;
        public IEnumerable<Guid> Ids() => [id];
        public void Delete(Guid game)
        {
            if (++attempts == 1) throw new IOException("temporarily unavailable");
            Waiting.TrySetResult();
            Allow.Wait(TimeSpan.FromSeconds(4));
        }
        public string[] Members(Guid game) => [];
        public IEnumerable<Checkpoint> Candidates(Guid game) => [];
        public void Quarantine(Guid game) { }
        public void Save(Checkpoint checkpoint) { }
    }
    [Fact]
    public async Task SlowCleanupDoesNotBlockOtherPlayers()
    {
        var path = _dir.FullName;
        var id = Guid.NewGuid();
        var users = new JsonUsers(path);
        users.Abort(id);
        var store = new DelayedCleanup(id);
        await using var s = new MatchServer(users, store, new(64, 200, [2], 1000, 15, path), new(Rules, []), NullLogger<MatchServer>.Instance);
        var outsider = await New(s);
        await s.Restore();
        await store.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            var response = Info(s, outsider);
            Assert.Equal(outsider.Player, (await response.WaitAsync(TimeSpan.FromSeconds(1))).Profile.Id);
        }
        finally { store.Allow.Set(); }
    }
    [Fact]
    public async Task OfflineRegistrationReturnsServiceUnavailable()
    {
        var dir = _dir.FullName;
        var db = Path.Combine(dir, "db");
        File.WriteAllText(Path.Combine(dir, "server.json"), JsonSerializer.Serialize(new ServerOptions(64, 200, [2], 1000, 15, db)));
        await using var app = await ServerHost.Build(["--configDir", dir, "--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "None"]);
        await app.StartAsync();
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(app.Urls.Single()) };
        Directory.Move(db, db + "-offline");
        try
        {
            using var response = await http.PostAsync("/register", null);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("storage-unavailable", body.RootElement.GetProperty("error").GetString());
        }
        finally { Directory.Move(db + "-offline", db); }
        Assert.Equal(HttpStatusCode.OK, (await http.PostAsync("/register", null)).StatusCode);
        await app.StopAsync();
    }
    [Fact]
    public async Task ReplacementClosesIdleSocket()
    {
        var dir = _dir.FullName;
        File.WriteAllText(Path.Combine(dir, "server.json"), JsonSerializer.Serialize(new ServerOptions(64, 200, [2], 1000, 15, dir, IdleSeconds: 5)));
        await using var app = await ServerHost.Build(["--configDir", dir, "--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "None"]);
        await app.StartAsync();
        var url = new Uri(app.Urls.Single());
        var token = await SpaceBattle.Client.AgentConnection.Register(url, "Игрок");
        using var previous = new ClientWebSocket();
        previous.Options.Proxy = null;
        previous.Options.SetRequestHeader("Authorization", "Bearer " + token);
        await previous.ConnectAsync(new UriBuilder(url) { Scheme = "ws", Path = "/play" }.Uri, CancellationToken.None);
        using var next = new SpaceBattle.Client.AgentConnection();
        await next.Connect(url, token);
        var read = previous.ReceiveAsync(new ArraySegment<byte>(new byte[128]), CancellationToken.None);
        try { Assert.Equal(WebSocketMessageType.Close, (await read.WaitAsync(TimeSpan.FromSeconds(2))).MessageType); }
        catch (WebSocketException) { /* Сокет прерван при замене сессии. */ }
        Assert.True((await next.Call(new { op = "me" })).TryGetProperty("profile", out _));

        await app.StopAsync();
    }

    [Fact]
    public async Task IdleTimeoutDoesNotInterruptAcceptedOrder()
    {
        var dir = _dir.FullName;
        File.WriteAllText(Path.Combine(dir, "server.json"), JsonSerializer.Serialize(new ServerOptions(64, 1300, [2], 1000, 15, dir, IdleSeconds: 2)));
        await using var app = await ServerHost.Build(["--configDir", dir, "--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "None"]);
        await app.StartAsync();
        var url = new Uri(app.Urls.Single());
        var tokens = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => AgentConnection.Register(url, "Игрок" + i)));
        var clients = tokens.Select(_ => new AgentConnection()).ToArray();
        try
        {
            await Task.WhenAll(clients.Select((c, i) => c.Connect(url, tokens[i])));
            var room = (await clients[0].Call(new { op = "create", size = 2 })).GetProperty("room").GetGuid();
            for (int i = 1; i < 4; i++) await clients[i].Call(new { op = "join", room });
            var owner = clients[0];
            var view = await owner.Call(new { op = "state" });
            Assert.Equal(0, view.GetProperty("state").GetProperty("elapsed").GetInt32());
            await Task.Delay(1650);
            var reply = await owner.Call(new { op = "act", game = room, tick = 2, action = "TurnRight" });
            Assert.Equal(2, reply.GetProperty("queued").GetInt32());
            using var back = new AgentConnection();
            await back.Connect(url, tokens[0]);
            var last = (await back.Call(new { op = "state" })).GetProperty("last");
            Assert.Equal(2, last.GetProperty("tick").GetInt32());
            Assert.Equal("TurnRight", last.GetProperty("action").GetString());
        }
        finally { foreach (var c in clients) c.Dispose(); await app.StopAsync(); }
    }
}
