using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class MovementContactRegressionTests
{
    [Fact]
    public void TorpedoBeforeWallDestroysMovingShip()
    {
        var game = PrepareCrossing();

        AssertDestroyedByTorpedo(game, Move(game));
    }

    [Fact]
    public void TorpedoBeforeAllyDestroysMovingShip()
    {
        var game = PrepareCrossing(ally: new Cell(1, 5));

        AssertDestroyedByTorpedo(game, Move(game));
    }

    [Fact]
    public void TorpedoBeforeObstacleDoesNotDamageOrSpendFuelAfterRespawn()
    {
        var game = PrepareCrossing(obstacle: new Cell(1, 5));

        AssertDestroyedByTorpedo(game, Move(game));
    }

    [Fact]
    public void EarlierAllyContactTakesPriorityOverTorpedo()
    {
        var game = PrepareCrossing(ally: new Cell(3, 5));
        var before = Player(game, "B");

        Assert.Empty(Move(game));

        Assert.Equal("ally", game.LastRefusal("B"));
        Assert.Equal(before, Player(game, "B"));
        AssertTorpedoAdvanced(game);
    }

    [Fact]
    public void EqualAllyContactTakesPriorityOverTorpedo()
    {
        // Оба контакта на пути B происходят в x=2.25. После приказа торпеда
        // сама движется вниз и попадает в B2.
        var game = PrepareCrossing(ally: new Cell(2.25, 5.5));
        var before = Player(game, "B");

        var events = Move(game);

        Assert.Equal("ally", game.LastRefusal("B"));
        Assert.Equal(before, Player(game, "B"));
        Assert.Equal(new[] { "hit", "destroyed", "respawn" }, events.Select(e => e.Kind));
        Assert.All(events, e => Assert.Equal("B2", e.Player));
        Assert.Equal(0, game.TorpedoCount);
    }

    [Theory]
    [InlineData(null, "wall")]
    [InlineData(1.0, "ally")]
    public void SurvivingShipStillMeetsBlockingContact(double? allyX, string refusal)
    {
        var game = PrepareCrossing(ally: allyX.HasValue ? new Cell(allyX.Value, 5) : null, torpedoDamage: 30);
        var before = Player(game, "B");

        var hit = Assert.Single(Move(game));
        Assert.Equal("hit", hit.Kind);
        Assert.Equal("B", hit.Player);
        Assert.Equal(refusal, game.LastRefusal("B"));
        Assert.Equal(before with { Hull = before.Hull - 30 }, Player(game, "B"));
        Assert.Equal(0, game.Observe().ScoreA);
        Assert.Equal(0, game.TorpedoCount);
    }

    [Fact]
    public void MoveWithoutFuelCannotInterceptTorpedo()
    {
        var game = PrepareCrossing(initialFuelFraction: 0);
        var before = Player(game, "B");

        Assert.Empty(Move(game));

        Assert.Equal("no-fuel", game.LastRefusal("B"));
        Assert.Equal(before, Player(game, "B"));
        AssertTorpedoAdvanced(game);
    }

    [Fact]
    public void WallTakesPriorityOverObstacleAtSameDistance()
    {
        // Траектория касается препятствия в (0,5), где корабль достигает стены.
        var game = PrepareCrossing(obstacle: new Cell(0, 5.5), initialAmmoFraction: 0);
        var before = Player(game, "B");

        Assert.Empty(Move(game));

        Assert.Equal("wall", game.LastRefusal("B"));
        Assert.Equal(before, Player(game, "B"));
    }

    [Fact]
    public void ObstacleTakesPriorityOverAllyAtSameDistance()
    {
        var game = PrepareCrossing(ally: new Cell(3, 5.5), obstacle: new Cell(3, 4.5), initialAmmoFraction: 0);

        var events = Move(game);

        Assert.Contains(events, e => e.Kind == "destroyed" && e.Player == "B");
        Assert.Equal(1, Player(game, "B").Deaths);
        Assert.Equal(0, Player(game, "B2").Deaths);
        Assert.Null(game.LastRefusal("B"));
    }

    private static BattleMatch PrepareCrossing(Cell? ally = null, Cell? obstacle = null, int torpedoDamage = 100,
        double initialFuelFraction = 0.5, double initialAmmoFraction = 0.5)
    {
        var rules = GameSettings.Load(Path.Combine(AppContext.BaseDirectory, "config", "match.json")).Match with
        {
            TeamSize = ally.HasValue ? 2 : 1,
            TeamASpawnPoints = ally.HasValue ? [new Cell(2, 4), new Cell(8, 8)] : [new Cell(2, 4)],
            TeamBSpawnPoints = ally.HasValue ? [new Cell(5, 5), ally.Value] : [new Cell(5, 5)],
            TeamAInitialHeadingDegrees = 90,
            TeamBInitialHeadingDegrees = 180,
            ShipSpeed = 6,
            TorpedoSpeed = 1,
            ShipRadius = 0.25,
            ObstacleRadius = 0.25,
            TorpedoDamage = torpedoDamage,
            InitialFuelFraction = initialFuelFraction,
            InitialAmmoFraction = initialAmmoFraction
        };
        var game = new BattleMatch(ally.HasValue ? ["A", "A2"] : ["A"], ally.HasValue ? ["B", "B2"] : ["B"],
            rules, _ => new Cell(10, 10), obstacle.HasValue ? [obstacle.Value] : []);
        if (initialAmmoFraction > 0)
        {
            game.Submit("A", PlayerAction.Fire);
            game.Tick();
            Assert.Equal(new Cell(2, 5), Assert.Single(game.Observe().Torpedoes).Position);
        }
        return game;
    }

    private static IReadOnlyList<GameEvent> Move(BattleMatch game)
    {
        game.Submit("B", PlayerAction.Move);
        return game.Tick();
    }

    private static PlayerState Player(BattleMatch game, string player) =>
        game.Players.Single(p => p.Player == player);

    private static void AssertDestroyedByTorpedo(BattleMatch game, IReadOnlyList<GameEvent> events)
    {
        Assert.Equal(new[] { "hit", "destroyed", "respawn" }, events.Select(e => e.Kind));
        Assert.All(events, e => Assert.Equal("B", e.Player));
        Assert.Null(game.LastRefusal("B"));
        Assert.Equal(0, game.TorpedoCount);
        Assert.Equal(1, Player(game, "A").Kills);
        Assert.Equal(1, game.Observe().ScoreA);
        var ship = Player(game, "B");
        Assert.Equal(1, ship.Deaths);
        Assert.Equal(ship.Spawn, ship.Position);
        Assert.Equal(100, ship.Hull);
        Assert.Equal(50, ship.Fuel);
    }

    private static void AssertTorpedoAdvanced(BattleMatch game) =>
        Assert.Equal(new Cell(2, 6), Assert.Single(game.Observe().Torpedoes).Position);
}
