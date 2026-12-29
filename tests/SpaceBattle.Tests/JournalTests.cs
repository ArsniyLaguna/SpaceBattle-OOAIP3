using System.Text.Json;
using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests
{
    [Fact]
    public void FiveTicksPerSecondPreserveClockSupplyMeteorsAndProjectileSpeed()
    {
        var config = SettingsFile.Read<ServerOptions>(Path.Combine(Config, "server.json"));
        Assert.Equal(200, config.TickMilliseconds);
        Assert.Equal(5, config.TicksPerSecond);
        var rules = Rules with
        {
            TeamSize = 1, TicksPerSecond = config.TicksPerSecond,
            TeamASpawnPoints = [new(1, 4)], TeamBSpawnPoints = [new(29, 5)]
        };
        var match = new BattleMatch(["a"], ["b"], rules, _ => new(0, 0));
        match.Submit("a", PlayerAction.RequestSupply);
        match.Submit("b", PlayerAction.Fire);
        var start = match.Players[1].Position;
        var meteors = new List<double>();
        for (var tick = 1; tick <= 600; tick++)
        {
            Assert.Null(match.Result);
            var events = match.Tick();
            meteors.AddRange(events.Where(e => e.Kind == "meteor").Select(e => e.Second));
            if (tick == 5) Assert.Equal(start.Step(180, 10), Assert.Single(match.Observe().Torpedoes).Position);
            if (tick == 29) Assert.Equal(30, match.Players[0].DeliveryAt);
            if (tick == 30)
            {
                Assert.Null(match.Players[0].DeliveryAt);
                Assert.Equal(130, match.Players[0].SupplyReadyAt);
                Assert.Equal(6, Assert.Single(events, e => e.Kind == "supply-delivered").Second);
            }
            if (tick == 600) Assert.Equal(120, Assert.Single(events, e => e.Kind == "match-ended").Second);
        }
        Assert.NotNull(match.Result);
        Assert.Equal(Enumerable.Range(1, 12).Select(i => i * 10d), meteors);
    }

    [Fact]
    public void FailedRotationLeavesPendingCommandAtThePreviousBoundary()
    {
        var store = new JsonCheckpoints(_dir.FullName);
        var id = Guid.NewGuid();
        var match = new BattleMatch(["a"], ["b"], Rules with { TeamSize = 1 }, _ => default);
        string[] players = ["a", "b"];
        Checkpoint Capture() => new(id, 7, match.Capture(), [], []);
        store.Save(Capture());
        for (var tick = 1; tick <= 4; tick++)
        {
            match.Tick();
            store.Record(id, tick, players, [], [], Capture);
        }
        Intent[] pending = [new("a", PlayerAction.Fire)];
        store.Record(id, 4, players, null, pending, Capture);
        match.Submit("a", PlayerAction.Fire);
        match.Tick();
        var marker = Path.Combine(_dir.FullName, "matches", $"{id}.commit.json");
        Directory.CreateDirectory(marker + ".tmp");
        var error = Record.Exception(() => store.Record(id, 5, players, pending, [], Capture));
        Assert.True(error is IOException or UnauthorizedAccessException);
        var saved = Assert.Single(store.Candidates(id));
        Assert.Equal(4, saved.State.Elapsed);
        Assert.Equal(pending, saved.Pending);
        Assert.Empty(saved.State.Projectiles);
    }

    [Fact]
    public void JournalReplaysFromOlderSnapshotAndRotatesAfterDamage()
    {
        var id = Guid.NewGuid();
        var store = new JsonCheckpoints(_dir.FullName);
        var rules = Rules with { TeamSize = 1, TicksPerSecond = 5, MeteorInterval = 1 };
        var match = new BattleMatch(["a"], ["b"], rules, MeteorSequence.Create(rules, 7));
        string[] players = ["a", "b"];
        var last = new Dictionary<string, Receipt>();
        Checkpoint Capture() => new(id, 7, match.Capture(), new(last), []);
        store.Save(Capture());
        var folder = Path.Combine(_dir.FullName, "matches");
        var marker = Path.Combine(folder, $"{id}.commit.json");
        var captures = 0;
        for (var tick = 1; tick <= 34; tick++)
        {
            Intent[] orders = tick % 3 == 0 ? [] :
                [new("b", PlayerAction.Fire), new("a", PlayerAction.RequestSupply)];
            store.Record(id, tick - 1, players, null, orders, () => throw new Exception("Unexpected snapshot"));
            foreach (var order in orders) match.Submit(order.Player, order.Action);
            match.Tick();
            foreach (var order in orders)
                last[order.Player] = new(tick, order.Action, match.LastRefusal(order.Player));
            store.Record(id, tick, players, orders, [], () => { captures++; return Capture(); });
            if (tick < 5) continue;
            using var json = JsonDocument.Parse(File.ReadAllText(marker));
            var log = json.RootElement.GetProperty("Journal");
            Assert.InRange(log.GetProperty("Turns").GetArrayLength(), 5, 9);
            Assert.Equal(2, Directory.GetFiles(folder, "*.?.json").Length);
            Assert.False(File.Exists(Path.Combine(folder, $"{id}.latest.json")));
            if (tick % 5 == 4)
            {
                File.WriteAllText(CommittedSlot(folder, id), "{");
                File.WriteAllText(marker, "{");
            }
            Assert.Equal(JsonSerializer.Serialize(Capture()), JsonSerializer.Serialize(Assert.Single(store.Candidates(id))));
        }
        Assert.Equal(6, captures);
    }
}
