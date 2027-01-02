using System.Collections.Immutable;
using Microsoft.Extensions.Logging.Abstractions;
using SpaceBattle.Game.Match;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests
{
    private sealed class FailingPublication(JsonUsers inner, Guid target, bool afterCommit) : IUserRepository
    {
        public readonly TaskCompletionSource Failed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public volatile bool Available;
        public void Complete(Guid id, MatchResult result, IReadOnlyDictionary<string, int> changes)
        {
            if (id == target && !Available)
            {
                if (afterCommit) inner.Complete(id, result, changes);
                Failed.TrySetResult();
                throw new IOException("Simulated interruption");
            }
            inner.Complete(id, result, changes);
        }
        public Profile Register(string hash, int rating, string? name = null) => inner.Register(hash, rating, name);
        public Profile? Find(string hash) => inner.Find(hash);
        public MatchResult? Result(Guid game) => inner.Result(game);
        public IReadOnlyDictionary<Guid, ImmutableArray<string>> ActiveGames => inner.ActiveGames;
        public void Begin(Guid game, string[] players) => inner.Begin(game, players);
        public void Abort(Guid game) => inner.Abort(game);
        public bool Closed(Guid game) => inner.Closed(game);
        public void Cleaned(Guid game) => inner.Cleaned(game);
        public void ReconcileSnapshots(IReadOnlySet<Guid> remaining) => inner.ReconcileSnapshots(remaining);
        public bool ContainsPlayer(string id) => inner.ContainsPlayer(id);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task PublicationSurvivesWriteFailure(bool restart, bool afterCommit)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var path = _dir.FullName;
        var store = new JsonCheckpoints(path);
        var id = Guid.NewGuid();
        var users = new FailingPublication(new(path), id, afterCommit);
        var rules = Rules with { TeamSize = 1, Width = 5, Duration = 1, TorpedoSpeed = 2 };
        string a, b;
        await using (var server = new MatchServer(users, store, new(64, 30, [1, 2], 1000, 15, path),
            new(rules, []), NullLogger<MatchServer>.Instance))
        {
            a = await server.Register();
            b = await server.Register();
            var winner = (await server.Connect(a))!;
            var loser = (await server.Connect(b))!;
            var match = new BattleMatch([winner.Player], [loser.Player], rules, MeteorSequence.Create(rules, 7));
            store.Save(new(id, 7, match.Capture(), [], [new(winner.Player, PlayerAction.Fire)]));
            await server.Restore();
            await users.Failed.Task.WaitAsync(timeout.Token);
            var other = await New(server);
            var otherId = await Start(server, other);
            while ((await Info(server, other)).Game != null) await Task.Delay(10, timeout.Token);
            Assert.Equal(otherId, (await Info(server, other)).Profile.LastGame);
            Assert.Equal(id, (await Info(server, winner)).Game);
            Assert.Equal(1, store.Candidates(id).First().State.Elapsed);
            if (!restart)
            {
                users.Available = true;
                await Verify(server, winner, loser);
            }
        }
        if (restart)
        {
            // После сбоя публикации теряем маркер и один экземпляр финального снимка.
            var folder = Path.Combine(path, "matches");
            File.WriteAllText(CommittedSlot(folder, id), "{");
            File.Delete(Path.Combine(folder, $"{id}.commit.json"));
        }
        await using var recovered = Make();
        await recovered.Restore();
        await Verify(recovered, (await recovered.Connect(a))!, (await recovered.Connect(b))!);

        async Task Verify(MatchServer server, Connection winner, Connection loser)
        {
            while (store.Ids().Contains(id) || (await Info(server, winner)).Game != null)
                await Task.Delay(10, timeout.Token);
            foreach (var (player, rating) in new[] { (winner, 1015), (loser, 985) })
            {
                var info = await Info(server, player);
                Assert.Null(info.Game);
                Assert.Null(info.AbortedGame);
                Assert.Equal(id, info.Profile.LastGame);
                Assert.Equal(1, info.Result!.ScoreA);
                Assert.Equal(0, info.Result.ScoreB);
                Assert.Equal(rating, info.Profile.Rating);
            }
        }
    }
}
