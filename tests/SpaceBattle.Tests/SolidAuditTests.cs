using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;
using SpaceBattle.Demo;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class SolidAuditTests
{
    static MatchRules Rules => GameSettings.Load(Path.Combine(AppContext.BaseDirectory, "config", "match.json")).Match with
    {
        TeamSize = 1, Duration = 1, TeamASpawnPoints = [new(1,1)], TeamBSpawnPoints = [new(8,8)]
    };
    static BattleMatch Game(MatchRules rules) => new(["A"], ["B"], rules, _ => new(5,5));

    [Fact]
    public void FinalResultCannotBeRewrittenByObserver()
    {
        var match = Game(Rules);
        match.Tick();
        if (match.Observe().Result!.Players is PlayerResult[] array)
            array[0] = array[0] with { Kills = 999 };
        Assert.Equal(0, match.Result!.Players[0].Kills);
    }

    [Fact]
    public void SharedObservationCollectionsRejectWrites()
    {
        var match = Game(Rules);
        match.Submit("A", PlayerAction.Fire);
        match.Tick();
        var snapshot = match.Observe();
        static void ReadOnly<T>(IReadOnlyList<T> items)
        {
            if (items is IList<T> list)
                Assert.Throws<NotSupportedException>(() => list.Clear());
        }
        ReadOnly(snapshot.Players);
        ReadOnly(snapshot.Result!.Players);
        ReadOnly(snapshot.Torpedoes);
        ReadOnly(snapshot.Obstacles);
        ReadOnly(snapshot.Rules.TeamASpawnPoints!);
        ReadOnly(snapshot.Rules.TeamBSpawnPoints!);
    }

    [Fact]
    public void InputRulesCannotChangeReportedSpawn()
    {
        Cell[] input = [new(1, 1)];
        var rules = Rules with { TeamASpawnPoints = input };
        var match = Game(rules);
        input[0] = new(7,7);
        Assert.Equal(match.Players[0].Spawn, match.Observe().Rules.TeamASpawnPoints![0]);
    }

    [Fact]
    public void TickRejectsReentry()
    {
        BattleMatch? match = null;
        match = new(["A"], ["B"], Rules with { MeteorInterval = 1 }, time =>
        {
            if (time == 1)
            {
                Assert.Throws<InvalidOperationException>(() => match!.Tick());
                Assert.Throws<InvalidOperationException>(() => match!.Submit("A", PlayerAction.Move));
            }
            return new(5,5);
        });
        match.Tick();
        Assert.Equal(1, match.Elapsed);
        Assert.NotNull(match.Result);
    }

    [Fact]
    public void InvalidObstacleRejected()
    {
        Assert.ThrowsAny<ArgumentException>(() => new BattleMatch(["A"], ["B"], Rules, _ => new(5,5), [new(double.NaN, 1)]));
    }

    [Fact]
    public void InvalidMeteorRejected()
    {
        var game = new BattleMatch(["A"], ["B"], Rules with { MeteorInterval = 1 }, _ => new(double.NaN,1));
        Assert.Throws<InvalidOperationException>(() => game.Tick());
    }

    private sealed class Pilot : IPlayerController
    {
        public PlayerAction Decide(string player, MatchObservation observation)
        {
            if (observation.Players is PlayerState[] states) states[1] = states[0];
            return PlayerAction.TurnLeft;
        }
    }

    [Fact]
    public void ControllerCannotChangeRosterUsedByRunner()
    {
        var settings = GameSettings.Load(Path.Combine(AppContext.BaseDirectory, "config", "match.json")) with { Match = Rules };
        var file = Path.GetTempFileName();
        try
        {
            var result = new AutonomousMatchRunner().Run(settings, TextWriter.Null, file, new Pilot());
            Assert.Equal(2, result.Players.Count);
        }
        finally { File.Delete(file); }
    }
}
