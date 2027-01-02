using Microsoft.Extensions.Logging.Abstractions;
using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    public async Task ConfiguredSizesStartOnBuiltInMap(int size)
    {
        var path = _dir.FullName;
        await using var server = new MatchServer(new JsonUsers(path), new JsonCheckpoints(path),
            new(64, 60000, [1, 10], 1000, 15, path),
            new(Rules, SettingsFile.BuiltIn<MapSettings>("map.json").Obstacles), NullLogger<MatchServer>.Instance);
        var owner = await New(server);
        await server.Send(owner, new("create", Size: size));
        var room = Assert.Single(await Rooms(server, owner));
        for (int i = 1; i < size * 2; i++)
            Assert.IsNotType<Failure>(await server.Send(await New(server), new("join", room.Id)));
        Assert.Equal(size * 2, (await State(server, owner)).State.Players.Count);
    }

    [Fact]
    public void InvalidDataCannotReplaceValidProfiles()
    {
        var users = new JsonUsers(_dir.FullName);
        var profile = users.Register(new string('A', 64), 1000);
        Assert.Throws<InvalidDataException>(() => users.Register("invalid", 100));
        Assert.Throws<InvalidDataException>(() => users.Register(new string('B', 64), -1));
        Assert.True(new JsonUsers(_dir.FullName).ContainsPlayer(profile.Id));
        var file = Path.Combine(_dir.FullName, "users.json");
        File.WriteAllText(file, "{}");
        Assert.True(new JsonUsers(_dir.FullName).ContainsPlayer(profile.Id));
        File.WriteAllText(file, "{}");
        File.WriteAllText(file + ".bak", "{}");
        Assert.Throws<InvalidDataException>(() => new JsonUsers(_dir.FullName));
        Assert.Equal("{}", File.ReadAllText(file));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(2)]
    public void OnlyLastResultRemainsAndUnremovedFilesCannotRepeatRating(int recentResults)
    {
        var users = new JsonUsers(_dir.FullName, recentResults);
        var key = new string('A', 64);
        var a = users.Register(key, 1000);
        var b = users.Register(new string('B', 64), 1000);
        var result = new MatchResult(1, 0, [new(a.Id, 0, 1, 0), new(b.Id, 1, 0, 1)]);
        var ids = Enumerable.Range(0, 7).Select(_ => Guid.NewGuid()).ToArray();
        foreach (var id in ids)
        {
            users.Begin(id, result.Players.Select(p => p.Player).ToArray());
            users.Complete(id, result, Rating.Changes(result, 15));
            if (id != ids[0]) users.Cleaned(id);
        }
        users = new JsonUsers(_dir.FullName, recentResults);
        Assert.Equal(ids[^1], Assert.Single(ids.Where(id => users.Result(id) != null)));
        Assert.True(users.Closed(ids[0]));
        users.Complete(ids[0], result, Rating.Changes(result, 15));
        Assert.Equal(1105, users.Find(key)!.Rating);
    }

    [Fact]
    public void LastResultsAreSharedUntilEveryParticipantFinishesAgain()
    {
        var users = new JsonUsers(_dir.FullName);
        var keys = "ABCD".Select(letter => new string(letter, 64)).ToArray();
        var players = keys.Select(key => users.Register(key, 1000)).ToArray();
        Guid Finish(int a, int b)
        {
            var id = Guid.NewGuid();
            var result = new MatchResult(1, 0, [new(players[a].Id, 0, 1, 0), new(players[b].Id, 1, 0, 1)]);
            users.Begin(id, result.Players.Select(p => p.Player).ToArray());
            users.Complete(id, result, Rating.Changes(result, 15));
            users.Cleaned(id);
            return id;
        }

        Assert.Null(users.LastMatch(keys[0]).Result);
        var first = Finish(0, 1);
        for (int i = 0; i < 7; i++) Finish(2, 3);
        var second = Finish(0, 2);
        users.Abort(Guid.NewGuid());
        users = new JsonUsers(_dir.FullName);
        Assert.Equal(second, users.LastMatch(keys[0]).Profile.LastGame);
        var (profile, result) = users.LastMatch(keys[1]);
        Assert.Equal(first, profile.LastGame);
        Assert.Equal(985, profile.Rating);
        Assert.Equal(players[0].Id, result!.Players[0].Player);
        Finish(1, 3);
        Assert.Null(users.Result(first));
        Assert.NotNull(users.Result(second));
    }

    [Fact]
    public async Task MeShowsPreviousResultDuringNextGameAndAfterAbort()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        string token;
        Guid first;
        await using (var server = Make(20, 1))
        {
            token = await server.Register();
            var player = (await server.Connect(token))!;
            first = await Start(server, player);
            while ((await Info(server, player)).Game != null)
                await Task.Delay(10, limit.Token);
        }
        await using var next = Make(500);
        await next.Restore();
        var owner = (await next.Connect(token))!;
        var second = await Start(next, owner);
        var active = await Info(next, owner);
        Assert.Equal(second, active.Game);
        Assert.Equal(first, active.Profile.LastGame);
        Assert.NotNull(active.Result);
        Directory.Move(Path.Combine(_dir.FullName, "matches"), Path.Combine(_dir.FullName, "offline"));
        while ((await Info(next, owner)).Game != null) await Task.Delay(10, limit.Token);
        var aborted = await Info(next, owner);
        Assert.Equal(second, aborted.AbortedGame);
        Assert.Equal(first, aborted.Profile.LastGame);
        Assert.Equal(active.Result, aborted.Result);
    }

    [Fact]
    public async Task RecoveryReservesPlayersUntilTick55IsReadable()
    {
        string token;
        Guid id;
        var store = new JsonCheckpoints(_dir.FullName);
        await using (var primary = Make())
        {
            token = await primary.Register();
            id = await Start(primary, (await primary.Connect(token))!);
        }
        var original = store.Candidates(id).First();
        foreach (var tick in new[] {54, 55})
            store.Save(original with { State = original.State with { Elapsed = tick } });
        var slot = CommittedSlot(Path.Combine(_dir.FullName, "matches"), id);
        File.Move(slot, slot + ".offline");
        Directory.CreateDirectory(slot);
        await using var standby = Make();
        await standby.Restore();
        var user = (await standby.Connect(token))!;
        Assert.Equal(id, (await Info(standby, user)).Game);
        Assert.IsType<Failure>(await standby.Send(user, new("create", Size: 2)));
        var other = await New(standby);
        Assert.IsNotType<Failure>(await standby.Send(other, new("create", Size: 2)));
        Directory.Delete(slot);
        File.Move(slot + ".offline", slot);
        await WaitForRecovery(standby, user, new("state"));
        Assert.Equal(55, (await State(standby, user)).State.Elapsed);
    }

    [Fact]
    public async Task UnreadableSlotUsesCommittedReplicaWithoutRollback()
    {
        Guid id;
        await using (var server = Make()) id = await Start(server, await New(server));
        var folder = Path.Combine(_dir.FullName, "matches");
        var slot = CommittedSlot(folder, id);
        File.Delete(slot);
        Directory.CreateDirectory(slot);
        // Копия совпадает с отметкой commit, поэтому восстановление не откатывается назад.
        Assert.Equal(0, Assert.Single(new JsonCheckpoints(_dir.FullName).Candidates(id)).State.Elapsed);
    }

    [Fact]
    public async Task UnreadableCommittedCopiesWaitInsteadOfQuarantining()
    {
        string token, other;
        Guid id, healthy;
        await using (var server = Make())
        {
            token = await server.Register();
            id = await Start(server, (await server.Connect(token))!);
            other = await server.Register();
            healthy = await Start(server, (await server.Connect(other))!);
        }
        var folder = Path.Combine(_dir.FullName, "matches");
        var slot = CommittedSlot(folder, id);
        var replica = Path.Combine(folder, $"{id}.latest.json");
        File.Move(slot, slot + ".offline");
        Directory.CreateDirectory(slot);
        File.Move(replica, replica + ".offline");
        await using var standby = Make();
        await standby.Restore();
        var user = (await standby.Connect(token))!;
        Assert.Equal(id, (await Info(standby, user)).Game);
        Assert.Null((await Info(standby, user)).AbortedGame);
        Assert.Equal(healthy, (await Info(standby, (await standby.Connect(other))!)).Game);
        Assert.False(Directory.Exists(Path.Combine(folder, "damaged")));
        Directory.Delete(slot);
        File.Move(slot + ".offline", slot);
        File.Move(replica + ".offline", replica);
        await WaitForRecovery(standby, user, new("state"));
        Assert.Equal(0, (await State(standby, user)).State.Elapsed);
    }

    [Fact]
    public async Task InvalidCommitMarkerUsesBackupButNeverUnconfirmedSlots()
    {
        Guid id;
        await using (var server = Make()) id = await Start(server, await New(server));
        var store = new JsonCheckpoints(_dir.FullName);
        var original = Assert.Single(store.Candidates(id));
        var marker = Path.Combine(_dir.FullName, "matches", $"{id}.commit.json");
        const string invalidMarker = """{"Version":1,"Slot":2,"Digest":""}""";
        File.WriteAllText(marker, invalidMarker);
        Assert.Equal(id, Assert.Single(store.Candidates(id)).Id);
        Assert.Equal(File.ReadAllText(Path.Combine(_dir.FullName, "matches", $"{id}.backup.json")), File.ReadAllText(marker));
        File.WriteAllText(marker, invalidMarker);
        File.WriteAllText(Path.Combine(_dir.FullName, "matches", $"{id}.backup.json"), invalidMarker);

        Assert.Empty(store.Candidates(id));
        Assert.Throws<InvalidDataException>(() => store.Save(original));
        Assert.Equal(invalidMarker, File.ReadAllText(marker));
    }

    [Fact]
    public async Task InterruptedFirstSaveCanBeRetriedWithoutRestoringUncommittedCopy()
    {
        Guid id;
        await using (var server = Make()) id = await Start(server, await New(server));
        var store = new JsonCheckpoints(_dir.FullName);
        var original = Assert.Single(store.Candidates(id));
        var marker = Path.Combine(_dir.FullName, "matches", $"{id}.commit.json");
        // Слоты могли быть уже записаны, пока отметка всё ещё не подтверждает ни одного из них.
        File.WriteAllText(marker, """{"Version":1,"Slot":0,"Digest":""}""");

        Assert.Empty(store.Candidates(id));
        store.Save(original with { State = original.State with { Elapsed = 1 } });
        Assert.Equal(1, Assert.Single(store.Candidates(id)).State.Elapsed);
    }

    [Fact]
    public async Task ConfiguredRecentResultsOutsideLimitAreRejected()
    {
        var path = _dir.FullName;
        Assert.Throws<InvalidDataException>(() => new MatchServer(new JsonUsers(path), new JsonCheckpoints(path),
            new(64, 60000, [2], 1000, 15, path, RecentResults: 0), new(Rules, []), NullLogger<MatchServer>.Instance));
        await Task.CompletedTask;
    }

    [Fact]
    public void UpgradeKeepsReferencedResultEvenOutsideOldWindow()
    {
        var path = Path.Combine(_dir.FullName, "users.json");
        var key = new string('A', 64);
        var ids = Enumerable.Range(0, 7).Select(_ => Guid.NewGuid()).ToArray();
        var profile = new Profile(Guid.NewGuid().ToString("N"), 1015, ids[0]);
        var old = new
        {
            Users = new Dictionary<string, Profile> { [key] = profile },
            Results = ids.ToDictionary(id => id, _ => new MatchResult(0, 0, [new(profile.Id, 0, 0, 0)])),
            Aborted = new[] { Guid.NewGuid() }
        };
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(old));
        var users = new JsonUsers(_dir.FullName);
        users.ReconcileSnapshots(new HashSet<Guid> { ids[0] });
        Assert.True(users.Closed(ids[0]));
        Assert.False(users.Closed(ids[1]));
        Assert.Equal(ids[0], users.Find(key)!.LastGame);
        users.Register(new string('B', 64), 1000);
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal(ids[0].ToString(), Assert.Single(json.RootElement.GetProperty("Results").EnumerateObject()).Name);
        Assert.Equal(1015, new JsonUsers(_dir.FullName).Find(key)!.Rating);
    }

    [Fact]
    public async Task ReconnectWindowPreservesTickAndAcceptsNextOrder()
    {
        string token;
        Guid id;
        await using (var server = Make())
        {
            token = await server.Register();
            id = await Start(server, (await server.Connect(token))!);
        }
        var path = _dir.FullName;
        await using var resumed = new MatchServer(new JsonUsers(path), new JsonCheckpoints(path),
            new(64, 50, [2], 1000, 15, path, ReconnectSeconds: 1), new(Rules, []), NullLogger<MatchServer>.Instance);
        await resumed.Restore();
        var user = (await resumed.Connect(token))!;
        await Task.Delay(150);
        Assert.Equal(0, (await State(resumed, user)).State.Elapsed);
        Assert.IsNotType<Failure>(await resumed.Send(user, new("act", Action: PlayerAction.Move, Game: id, Tick: 1)));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        while ((await State(resumed, user)).State.Elapsed == 0) await Task.Delay(20, timeout.Token);
        Assert.Equal(1, (await State(resumed, user)).Last!.Tick);
    }

    private sealed class SlowStore(int pauseAt = 0) : ICheckpoints
    {
        public readonly List<Checkpoint> Writes = [];
        public readonly TaskCompletionSource Waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Save(Checkpoint checkpoint)
        {
            Writes.Add(checkpoint);
            if (checkpoint.State.Elapsed != pauseAt) return;
            Waiting.TrySetResult();
            Release.Task.Wait(TimeSpan.FromSeconds(10));
        }
        public IEnumerable<Guid> Ids() => [];
        public IEnumerable<Checkpoint> Candidates(Guid id) => [];
        public void Delete(Guid id) { }
        public void Quarantine(Guid id) { }
    }

    [Fact]
    public async Task FourOrdersWaitForOneDurableTick()
    {
        var store = new SlowStore(1);
        await using var server = new MatchServer(new JsonUsers(_dir.FullName), store,
            new(64, 500, [2], 1000, 15, _dir.FullName), new(Rules, []), NullLogger<MatchServer>.Instance);
        var players = new[] { await New(server), await New(server), await New(server), await New(server) };
        await server.Send(players[0], new("create", Size: 2));
        var id = Assert.Single(await Rooms(server, players[0])).Id;
        foreach (var player in players.Skip(1)) await server.Send(player, new("join", id));
        var replies = players.Select(p => server.Send(p, new("act", Game: id, Tick: 1,
            Action: PlayerAction.TurnRight))).ToArray();
        try
        {
            await store.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.All(replies, reply => Assert.False(reply.IsCompleted));
            Assert.Equal(2, store.Writes.Count); // Инициализация и один такт.
            Assert.Equal(4, store.Writes[1].Last.Count);
            Assert.Empty(store.Writes[1].Pending!);
        }
        finally { store.Release.TrySetResult(); }
        Assert.All(await Task.WhenAll(replies), reply => Assert.IsNotType<Failure>(reply));
    }

    [Fact]
    public async Task SlowInitialSaveDoesNotBlockOtherRooms()
    {
        var store = new SlowStore();
        await using var server = new MatchServer(new JsonUsers(_dir.FullName), store,
            new(64, 60000, [2], 1000, 15, _dir.FullName), new(Rules, []), NullLogger<MatchServer>.Instance);
        var outsider = await New(server);
        var starting = Start(server, await New(server));
        try
        {
            await store.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.False(starting.IsCompleted);
            Assert.IsNotType<Failure>(await server.Send(outsider, new("create", Size: 2)).WaitAsync(TimeSpan.FromSeconds(2)));
        }
        finally { store.Release.TrySetResult(); }
        await starting;
    }
}
