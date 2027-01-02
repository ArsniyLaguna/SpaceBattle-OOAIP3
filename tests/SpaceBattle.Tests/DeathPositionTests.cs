using SpaceBattle.Game.Match;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests
{
    [Fact]
    public void DeathPositionSurvivesRespawnRestoreAndFinalResult()
    {
        var rules = Rules with { TeamSize = 1, Duration = 2, TicksPerSecond = 1,
            MeteorInterval = 1, MeteorRadius = 0, ShipSpeed = 1, TeamAInitialHeadingDegrees = 0,
            TeamASpawnPoints = [new(1, 5)], TeamBSpawnPoints = [new(6, 5)] };
        var match = new BattleMatch(["a"], ["b"], rules, _ => new(2, 5));
        match.Submit("a", PlayerAction.Move);
        var death = Assert.Single(match.Tick(), e => e.Kind == "destroyed");
        var player = match.Observe().Players[0];
        Assert.Equal(new Cell(2, 5), death.Position);
        Assert.Equal(player.Spawn, player.Position);
        Assert.Equal(death.Position, player.LastDeathPosition);
        Assert.Null(match.Observe().Players[1].LastDeathPosition);
        match = BattleMatch.Restore(match.Capture(), _ => new(0, 0));
        Assert.Equal(death.Position, match.Observe().Players[0].LastDeathPosition);
        match.Tick();
        Assert.Equal(death.Position, match.Result!.Players[0].LastDeathPosition);
    }
}
