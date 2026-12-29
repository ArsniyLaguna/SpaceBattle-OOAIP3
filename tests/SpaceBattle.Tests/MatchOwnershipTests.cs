using SpaceBattle.Game.Match;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests
{
    [Fact]
    public void DamagedRegistrationDoesNotBlockOtherProfiles()
    {
        var path = _dir.FullName;
        var users = new JsonUsers(path);
        var a = new string('A', 64);
        var b = new string('B', 64);
        var first = users.Register(a, 1000);
        var second = users.Register(b, 1000);
        var file = Path.Combine(path, $"registration-{second.Id}.json");
        const string empty = """{"Users":{},"Results":{}}""";
        File.WriteAllText(Path.Combine(path, "users.json"), empty);
        File.WriteAllText(file, empty);
        users = new JsonUsers(path);
        Assert.Equal(first, users.Find(a));
        Assert.Equal(second, users.Find(b));
        File.WriteAllText(file, empty);
        File.WriteAllText(file + ".bak", "{");
        users = new JsonUsers(path);
        Assert.Null(users.Find(b));
        Assert.Equal(first, users.Find(a));
        users.Rename(a, "Пилот");
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void RestoredOldResultCannotReplaceNewerResult()
    {
        var users = new JsonUsers(_dir.FullName);
        var key = new string('A', 64);
        var a = users.Register(key, 1000);
        var b = users.Register(new string('B', 64), 1000);
        var result = new MatchResult(1, 0, [new(a.Id, 0, 1, 0), new(b.Id, 1, 0, 1)]);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        foreach (var id in new[] { first, second })
        {
            users.Begin(id, [a.Id, b.Id]);
            Assert.Throws<InvalidDataException>(() => users.Begin(Guid.NewGuid(), [a.Id, b.Id]));
            users.Complete(id, result, Rating.Changes(result, 15));
            users.Cleaned(id);
        }
        users = new JsonUsers(_dir.FullName);
        users.ReconcileSnapshots(new HashSet<Guid>());
        users.Complete(first, result, Rating.Changes(result, 15));
        Assert.Equal(second, users.Find(key)!.LastGame);
        Assert.Equal(1030, users.Find(key)!.Rating);
        Assert.Null(users.Result(first));
    }

    [Fact]
    public async Task TwentyMinutesIsTheMaximumRoomDuration()
    {
        await using var server = Make();
        var player = await New(server);
        Assert.Equal(new Failure("invalid-rules"), await server.Send(player,
            new("create", Size: 2, Rules: new(Duration: 1201))));
        Assert.IsNotType<Failure>(await server.Send(player, new("create", Size: 2, Rules: new(Duration: 1200))));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingSnapshotsHaveOneRecoveryWindow(bool inTime)
    {
        string token;
        Guid id;
        await using (var primary = Make(300))
        {
            token = await primary.Register();
            var owner = (await primary.Connect(token))!;
            id = await Start(primary, owner);
            Assert.IsNotType<Failure>(await primary.Send(owner, new("act", Game: id, Tick: 1, Action: PlayerAction.Fire)));
        }
        var dir = Path.Combine(_dir.FullName, "matches");
        var files = new[] { CommittedSlot(dir, id), Path.Combine(dir, $"{id}.latest.json") };
        foreach (var file in files) File.Move(file, file + ".offline");
        await using (var backup = Make())
        {
            await backup.Restore();
            var player = (await backup.Connect(token))!;
            Assert.Equal(id, (await Info(backup, player)).Game);
            if (!inTime)
            {
                using var limit = new CancellationTokenSource(22000);
                while ((await Info(backup, player)).Game != null) await Task.Delay(100, limit.Token);
                Assert.IsNotType<Failure>(await backup.Send(player, new("create", Size: 2)));
            }
            foreach (var file in files) File.Move(file + ".offline", file);
            if (inTime)
            {
                await WaitForRecovery(backup, player, new("state"));
                Assert.Equal(PlayerAction.Fire, (await State(backup, player)).Last!.Action);
                return;
            }
        }
        await using var restarted = Make();
        await restarted.Restore();
        var info = await Info(restarted, (await restarted.Connect(token))!);
        Assert.Null(info.Game);
        Assert.Null(info.Result);
        Assert.Equal(1000, info.Profile.Rating);
    }
}
