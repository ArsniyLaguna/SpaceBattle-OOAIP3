using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class ProductRegressionTests
{
    private static MatchRules Duel => GameSettings.Load(Path.Combine(AppContext.BaseDirectory, "config", "match.json")).Match with
    {
        TeamSize = 1, TorpedoSpeed = 1, TeamASpawnPoints = [new(1, 5)], TeamBSpawnPoints = [new(3, 5)]
    };

    private static BattleMatch Game(MatchRules rules) => new(["A"], ["B"], rules, _ => new(0, 0));

    [Theory]
    [InlineData(3, 1, 100, 1, 100, 3)]
    [InlineData(5, 4, 100, 1, 100, 5)]
    [InlineData(5, 3.5, 35, 0, 65, 1.5)]
    public void ShipCrossingAnExistingProjectileTakesDamage(int x, double speed, int damage,
        int deaths, int hull, double finalX)
    {
        var match = Game(Duel with { TeamBSpawnPoints = [new(x, 5)], ShipSpeed = speed, TorpedoDamage = damage });
        match.Submit("A", PlayerAction.Fire);
        match.Tick();
        Assert.Equal(new Cell(2, 5), Assert.Single(match.Observe().Torpedoes).Position);
        match.Submit("B", PlayerAction.Move);
        var events = match.Tick();
        Assert.Equal(0, match.TorpedoCount);
        Assert.Single(events, e => e.Kind == "hit" && e.Player == "B");
        Assert.Equal(deaths, match.Players[0].Kills);
        Assert.Equal(deaths, match.Players[1].Deaths);
        Assert.Equal(hull, match.Players[1].Hull);
        Assert.Equal(finalX, match.Players[1].Position.X);
        Assert.Equal(0, match.Players[0].Deaths);
    }

    [Fact]
    public void ObstacleBlocksShipBeforeItReachesTheProjectile()
    {
        var match = new BattleMatch(["A"], ["B"], Duel with
        {
            TeamBSpawnPoints = [new(6, 5)], ShipSpeed = 5
        }, _ => new(0, 0), [new(4, 5)]);
        match.Submit("A", PlayerAction.Fire);
        match.Tick();
        match.Submit("B", PlayerAction.Move);
        match.Tick();
        Assert.Equal(1, match.Players[1].Deaths);
        Assert.Equal(0, match.Players[0].Kills);
        Assert.Equal(new Cell(3, 5), Assert.Single(match.Observe().Torpedoes).Position);
    }

    [Fact]
    public void AShipCannotCatchItsOwnProjectile()
    {
        var match = Game(Duel with { TeamBSpawnPoints = [new(9, 5)] });
        match.Submit("A", PlayerAction.Fire);
        match.Tick();
        match.Submit("A", PlayerAction.Move);
        match.Tick();
        Assert.Equal(0, match.Players[0].Deaths);
        Assert.Equal(1, match.TorpedoCount);
    }

    [Fact]
    public void ProjectileCanTravelAlongWall()
    {
        var match = Game(Duel with { TeamASpawnPoints = [new(1, 0)], TeamBSpawnPoints = [new(2, 0)] });
        match.Submit("A", PlayerAction.Fire);
        match.Tick();
        Assert.Equal(1, match.Players[1].Deaths);
        Assert.Equal(0, match.TorpedoCount);
    }

    [Fact]
    public void ShotFromEdgeTravelsInwardAndDisappearsOnlyAfterLeaving()
    {
        var match = Game(Duel with { Width = 5, TeamASpawnPoints = [new(0, 5)], TeamBSpawnPoints = [new(3, 6)] });
        match.Submit("A", PlayerAction.Fire);
        for (int x = 1; x <= 4; x++)
        {
            match.Tick();
            Assert.Equal(new Cell(x, 5), Assert.Single(match.Observe().Torpedoes).Position);
        }
        match.Tick();
        Assert.Empty(match.Observe().Torpedoes);
    }

    [Fact]
    public void OutwardShotFromEdgeLeavesImmediately()
    {
        var match = Game(Duel with { TeamASpawnPoints = [new(0, 5)], TeamAInitialHeadingDegrees = 180 });
        match.Submit("A", PlayerAction.Fire);
        match.Tick();
        Assert.Empty(match.Observe().Torpedoes);
        Assert.Equal(4, match.Players[0].Ammo);
    }

    [Fact]
    public void FriendlyCrossingConsumesShotWithoutDamage()
    {
        var rules = Duel with
        {
            TeamSize = 2, TeamASpawnPoints = [new(1, 5), new(2, 6)],
            TeamBSpawnPoints = [new(7, 5), new(8, 6)]
        };
        var match = new BattleMatch(["A", "ally"], ["B", "other"], rules, _ => new(0, 0));
        match.Submit("ally", PlayerAction.TurnLeft);
        match.Submit("A", PlayerAction.Fire);
        match.Tick();
        match.Submit("ally", PlayerAction.Move);
        match.Tick();
        Assert.Equal(0, match.TorpedoCount);
        Assert.All(match.Players, p => Assert.Equal(0, p.Deaths));
    }
}
