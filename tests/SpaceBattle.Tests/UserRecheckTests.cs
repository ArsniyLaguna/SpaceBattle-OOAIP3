using SpaceBattle.Game.Match;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RecheckAppliesRenameToLatestRatingAndKeepsNewRegistrations(bool newerBackup)
    {
        var key = new string('A', 64);
        var users = new JsonUsers(_dir.FullName);
        var player = users.Register(key, 1000);
        var file = Path.Combine(_dir.FullName, "users.json");
        var old = File.ReadAllText(file);
        var game = Guid.NewGuid();
        users.Begin(game, [player.Id]);
        users.Complete(game, new MatchResult(1, 0, [new(player.Id, 0, 1, 0)]),
            new Dictionary<string, int> { [player.Id] = 15 });
        File.WriteAllText(newerBackup ? file : file + ".bak", old);

        var second = new string('B', 64);
        JsonUsers loaded;
        using (File.Open(newerBackup ? file + ".bak" : file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            loaded = new JsonUsers(_dir.FullName);
            Assert.Equal(1000, loaded.Find(key)!.Rating);
            loaded.Register(second, 1000);
            Assert.Throws<IOException>(() => loaded.Rename(key, "Пилот"));
        }

        Assert.Equal(1015, loaded.Rename(key, "Пилот")!.Rating);
        var saved = new JsonUsers(_dir.FullName);
        Assert.Equal("Пилот", saved.Find(key)!.Name);
        Assert.Equal(1015, saved.Find(key)!.Rating);
        Assert.Equal(game, saved.Find(key)!.LastGame);
        Assert.Equal(loaded.Find(second)!.Id, saved.Find(second)!.Id);
        Assert.Equal(File.ReadAllText(file), File.ReadAllText(file + ".bak"));
    }

    [Fact]
    public void RecheckBeforeBeginKeepsLatestProfile()
    {
        var key = new string('A', 64);
        var users = new JsonUsers(_dir.FullName);
        var player = users.Register(key, 1000);
        var loaded = LoadBeforeRename(users, key);
        var game = Guid.NewGuid();
        loaded.Begin(game, [player.Id]);

        var saved = new JsonUsers(_dir.FullName);
        Assert.Equal("Пилот", saved.Find(key)!.Name);
        Assert.Equal(player.Id, Assert.Single(saved.ActiveGames[game]));
    }

    [Fact]
    public void RecheckBeforeCompletePreservesRenameAndAppliesRatingOnce()
    {
        var key = new string('A', 64);
        var users = new JsonUsers(_dir.FullName);
        var player = users.Register(key, 1000);
        var game = Guid.NewGuid();
        users.Begin(game, [player.Id]);
        var loaded = LoadBeforeRename(users, key);
        var result = new MatchResult(1, 0, [new(player.Id, 0, 1, 0)]);
        var changes = new Dictionary<string, int> { [player.Id] = 15 };
        loaded.Complete(game, result, changes);
        loaded.Complete(game, result, changes);

        var saved = new JsonUsers(_dir.FullName);
        Assert.Equal("Пилот", saved.Find(key)!.Name);
        Assert.Equal(1015, saved.Find(key)!.Rating);
        Assert.True(saved.Closed(game));
        Assert.Empty(saved.ActiveGames);
    }

    private JsonUsers LoadBeforeRename(JsonUsers users, string key)
    {
        var file = Path.Combine(_dir.FullName, "users.json");
        var old = File.ReadAllText(file);
        users.Rename(key, "Пилот");
        File.WriteAllText(file, old);
        using var locked = File.Open(file + ".bak", FileMode.Open, FileAccess.Read, FileShare.None);
        return new JsonUsers(_dir.FullName);
    }

    [Fact]
    public void RecheckDoesNotReplaceActiveGamesBehindServer()
    {
        var key = new string('A', 64);
        var users = new JsonUsers(_dir.FullName);
        var player = users.Register(key, 1000);
        var file = Path.Combine(_dir.FullName, "users.json");
        var old = File.ReadAllText(file);
        var game = Guid.NewGuid();
        users.Begin(game, [player.Id]);
        File.WriteAllText(file, old);
        JsonUsers loaded;
        using (File.Open(file + ".bak", FileMode.Open, FileAccess.Read, FileShare.None))
            loaded = new JsonUsers(_dir.FullName);

        Assert.Throws<IOException>(() => loaded.Begin(Guid.NewGuid(), [player.Id]));
        Assert.Empty(loaded.ActiveGames);
        Assert.Equal(player.Id, Assert.Single(new JsonUsers(_dir.FullName).ActiveGames[game]));
    }
}
