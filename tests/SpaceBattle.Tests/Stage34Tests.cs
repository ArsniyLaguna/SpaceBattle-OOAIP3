using Microsoft.Extensions.Logging.Abstractions;
using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class Stage34Tests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory();
    private static MatchRules Rules => GameSettings.Load(Path.Combine(AppContext.BaseDirectory, "config", "match.json")).Match;
    public void Dispose() => _dir.Delete(true);

    [Fact]
    public void ProfileKeepsNameAcrossReloadAndOldProfilesGetDefault()
    {
        var users = new JsonUsers(_dir.FullName);
        var key = new string('A', 64);
        var named = users.Register(key, 1000, "Командир");
        Assert.Equal("Командир", named.Name);
        var anonymous = users.Register(new string('B', 64), 1000);
        Assert.Equal(DisplayName.Default(anonymous.Id), anonymous.Name);
        Assert.Throws<ArgumentException>(() => users.Register(new string('C', 64), 1000, "x"));
        Assert.Throws<ArgumentException>(() => users.Register(new string('D', 64), 1000, "двадцать один символ!!"));
        var reloaded = new JsonUsers(_dir.FullName);
        Assert.Equal("Командир", reloaded.Find(key)!.Name);
        Assert.Equal(anonymous.Id, new JsonUsers(_dir.FullName).Find(new string('B', 64))!.Id);

        var legacy = Path.Combine(_dir.FullName, "legacy");
        Directory.CreateDirectory(legacy);
        var profile = new Profile(Guid.NewGuid().ToString("N"), 1015);
        var hash = new string('E', 64);
        File.WriteAllText(Path.Combine(legacy, "users.json"),
            System.Text.Json.JsonSerializer.Serialize(new
            {
                Users = new Dictionary<string, Profile> { [hash] = profile },
                Results = new Dictionary<Guid, MatchResult>()
            }));
        Assert.Equal(DisplayName.Default(profile.Id), new JsonUsers(legacy).Find(hash)!.Name);
    }

    [Fact]
    public async Task ServerRegisterStoresRequestedName()
    {
        var path = _dir.FullName;
        await using var server = new MatchServer(new JsonUsers(path), new JsonCheckpoints(path),
            new(64, 60000, [2], 1000, 15, path), new(Rules, []), NullLogger<MatchServer>.Instance);
        var token = await server.Register("Пилот");
        var link = (await server.Connect(token))!;
        Assert.Equal("Пилот", ((PlayerInfo)await server.Send(link, new("me"))).Profile.Name);
        await Assert.ThrowsAsync<ArgumentException>(() => server.Register(" "));
    }

    [Fact]
    public void OffAxisShotIsRefusedWithoutSpendingAmmo()
    {
        var rules = Rules with
        {
            TeamSize = 1, Duration = 5, TurnDegrees = 45,
            TeamASpawnPoints = [new(1, 1)], TeamBSpawnPoints = [new(8, 8)]
        };
        var match = new BattleMatch(["A"], ["B"], rules, _ => new Cell(5, 5));
        match.Submit("A", PlayerAction.TurnLeft);
        match.Tick();
        Assert.Equal(315, match.Players.Single(p => p.Player == "A").HeadingDegrees);
        match.Submit("A", PlayerAction.Fire);
        match.Tick();
        Assert.Equal("heading", match.LastRefusal("A"));
        Assert.Equal(5, match.Players.Single(p => p.Player == "A").Ammo);
        Assert.Equal(0, match.TorpedoCount);
    }

    [Fact]
    public void MapFileKeepsIdentifierAndRejectsUnsafeNames()
    {
        var valid = Path.Combine(_dir.FullName, "valid.json");
        File.WriteAllText(valid, "{\"id\":\"standard\",\"obstacles\":[]}");
        Assert.Equal(MapSettings.DefaultId, MapSettings.Load(valid).Id);
        var invalid = Path.Combine(_dir.FullName, "invalid.json");
        File.WriteAllText(invalid, "{\"id\":\"../evil\",\"obstacles\":[]}");
        Assert.Throws<InvalidDataException>(() => MapSettings.Load(invalid));
        Assert.Equal(11, MapSettings.MaxTeamSize(11));
    }

    [Fact]
    public void MapIdAndCapacityAreValidatedBeforeRooms()
    {
        var path = _dir.FullName;
        var unknown = new Settings(Rules, [], "other");
        Assert.Throws<InvalidDataException>(() => new MatchServer(new JsonUsers(path), new JsonCheckpoints(path),
            new(64, 60000, [2], 1000, 15, path), unknown, NullLogger<MatchServer>.Instance));
        var standard = new Settings(Rules, []);
        Assert.Equal(MapSettings.DefaultId, standard.MapId);
        Assert.Throws<InvalidDataException>(() => new MatchServer(new JsonUsers(path), new JsonCheckpoints(path),
            new(64, 60000, [Rules.Height + 1], 1000, 15, path), standard, NullLogger<MatchServer>.Instance));
        _ = new MatchServer(new JsonUsers(path), new JsonCheckpoints(path),
            new(64, 60000, [Rules.Height], 1000, 15, path), standard, NullLogger<MatchServer>.Instance);
    }
}
