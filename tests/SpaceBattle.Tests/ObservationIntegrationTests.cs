using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class ObservationIntegrationTests
{
    [Fact]
    public void ObservationIsSnapshotOfTorpedoPosition()
    {
        var rules = GameSettings.Load(Path.Combine(AppContext.BaseDirectory, "config", "match.json")).Match with
        {
            TeamSize = 1, Width = 9, Height = 3, TeamASpawnPoints = [new Cell(1, 1)],
            TeamBSpawnPoints = [new Cell(7, 1)], TorpedoSpeed = 1, MeteorInterval = 1000
        };
        var game = new BattleMatch(["A"], ["B"], rules, _ => new Cell(2, 0));
        game.Submit("A", PlayerAction.Fire); game.Tick();
        var first = game.Observe();
        Assert.Equal(new Cell(2, 1), Assert.Single(first.Torpedoes).Position);
        game.Tick();
        Assert.Equal(new Cell(2, 1), Assert.Single(first.Torpedoes).Position);
        Assert.Equal(new Cell(3, 1), Assert.Single(game.Observe().Torpedoes).Position);
    }
}
