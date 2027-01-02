using SpaceBattle.Game.Match;
using SpaceBattle.Configuration;
using Xunit;

namespace SpaceBattle.Tests;

public class BattleMatchTests
{
    private static GameSettings Settings => GameSettings.Load(Path.Combine(AppContext.BaseDirectory, "config", "match.json"));
    private static MatchRules Rules => Settings.Match with { TeamSize = 1, Width = 7, Height = 3, MeteorInterval = 1000, TeamASpawnPoints = null, TeamBSpawnPoints = null };
    private static BattleMatch New(MatchRules? rules = null, Func<int, Cell>? meteor = null, IEnumerable<Cell>? walls = null) =>
        new(["A"], ["B"], rules ?? Rules, meteor ?? (_ => new(2, 0)), walls);
    private static PlayerState State(BattleMatch game, string id) => game.Players.Single(s => s.Player == id);
    private static void Act(BattleMatch game, string id, PlayerAction action) { game.Submit(id, action); game.Tick(); }

    [Fact]
    public void RejectedOrdersDoNotEmitSuccessEventsOrChangeResources()
    {
        var game = New(Rules with { InitialAmmoFraction = 0, DeliverySeconds = 5 });
        game.Submit("A", PlayerAction.Fire);
        var events = game.Tick();
        Assert.Equal("no-ammo", game.LastRefusal("A"));
        Assert.Equal(0, State(game, "A").Ammo);
        Assert.Equal(0, game.TorpedoCount);
        Assert.DoesNotContain(events, e => e.Kind == "fire");

        game.Submit("A", PlayerAction.RequestSupply);
        Assert.Single(game.Tick(), e => e.Kind == "supply-requested");
        Assert.Null(game.LastRefusal("A"));
        var due = State(game, "A").DeliveryAt;
        game.Submit("A", PlayerAction.RequestSupply);
        Assert.DoesNotContain(game.Tick(), e => e.Kind == "supply-requested");
        Assert.Equal("delivering", game.LastRefusal("A"));
        Assert.Equal(due, State(game, "A").DeliveryAt);
    }

    [Fact]
    public void DefaultMatchHasTenPlayersAndStopsAt120Seconds()
    {
        var a = Enumerable.Range(1, 5).Select(i => $"A{i}").ToArray();
        var b = Enumerable.Range(1, 5).Select(i => $"B{i}").ToArray();
        var game = new BattleMatch(a, b, Settings.Match, _ => new(15, 0));
        Assert.Equal(10, game.Players.Count);
        for (var i = 0; i < 120; i++) game.Tick();
        Assert.Equal(120, game.Elapsed);
        Assert.NotNull(game.Result);
        Assert.Null(game.Result!.Winner);
        Assert.Throws<InvalidOperationException>(() => game.Tick());
        Assert.Throws<InvalidOperationException>(() => game.Submit("A1", PlayerAction.Fire));
    }

    [Fact]
    public void RejectsInvalidRosterOrdersAndRules()
    {
        Assert.Throws<ArgumentException>(() => new BattleMatch(["same"], ["same"], Rules, _ => new(0, 0)));
        Assert.Throws<ArgumentException>(() => new BattleMatch([], ["B"], Rules, _ => new(0, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => New(Rules with { Duration = 0 }));
        var game = New();
        Assert.Throws<KeyNotFoundException>(() => game.Submit("stranger", PlayerAction.Fire));
        Assert.Throws<ArgumentOutOfRangeException>(() => game.Submit("A", (PlayerAction)100));
        game.Submit("A", PlayerAction.Move);
        Assert.Throws<InvalidOperationException>(() => game.Submit("A", PlayerAction.Fire));
    }

    [Fact]
    public void FuelIsSpentOnlyOnSuccessfulMovementAndTurningIsFree()
    {
        var game = New(Rules with { MaxFuel = 4, FuelPerMove = 2 });
        Assert.Equal(2, State(game, "A").Fuel);
        Act(game, "A", PlayerAction.Move);
        Assert.Equal(new Cell(2, 1), State(game, "A").Position);
        Assert.Equal(0, State(game, "A").Fuel);
        Act(game, "A", PlayerAction.TurnRight);
        Act(game, "A", PlayerAction.Move);
        Assert.Equal(new Cell(2, 1), State(game, "A").Position);
        Assert.Equal(0, State(game, "A").Fuel);
    }

    [Fact]
    public void ShotWithoutAmmoIsRejectedBeforeCheckingHeading()
    {
        var game = New(Rules with { InitialAmmoFraction = 0, TeamAInitialHeadingDegrees = 45 });

        Act(game, "A", PlayerAction.Fire);

        Assert.Equal("no-ammo", game.LastRefusal("A"));
        Assert.Equal(0, game.TorpedoCount);
    }

    [Fact]
    public void BoundaryPreventsMovementWithoutSpendingFuel()
    {
        var game = New();
        Act(game, "A", PlayerAction.TurnRight);
        Act(game, "A", PlayerAction.TurnRight);
        Act(game, "A", PlayerAction.Move);
        Assert.Equal(new Cell(0, 1), State(game, "A").Position);
        Act(game, "A", PlayerAction.Move);
        Assert.Equal(new Cell(0, 1), State(game, "A").Position);
        Assert.Equal(48, State(game, "A").Fuel);
    }

    [Fact]
    public void ObstacleKillsThroughDamageAndAwardsOpponentWithoutPersonalKill()
    {
        var game = New(Rules with { Duration = 2 }, walls: [new Cell(2, 1)]);
        var events = ActAndRead(game, "A", PlayerAction.Move);
        Assert.Contains(events, e => e.Kind == "destroyed" && e.Player == "A");
        Assert.Equal(1, State(game, "A").Deaths);
        Assert.Equal(0, State(game, "B").Kills);
        Assert.Equal(State(game, "A").Spawn, State(game, "A").Position);
        game.Tick();
        Assert.Equal(1, game.Result!.ScoreB);
    }

    [Fact]
    public void ObstacleBeforeBoundaryStillDamagesFastShip()
    {
        var game = New(Rules with { ShipSpeed = 100 }, walls: [new Cell(2, 1)]);
        Act(game, "A", PlayerAction.Move);
        Assert.Equal(1, State(game, "A").Deaths);
        Assert.Equal(0, State(game, "B").Deaths);
    }

    [Fact]
    public void EnemyTorpedoKillsScoresAndRespawns()
    {
        var game = New(Rules with { Width = 5, TorpedoSpeed = 1 });
        Act(game, "A", PlayerAction.Fire);
        var events = game.Tick();
        Assert.Contains(events, e => e.Kind == "destroyed" && e.Player == "B");
        Assert.Equal(1, State(game, "A").Kills);
        Assert.Equal(1, State(game, "B").Deaths);
        Assert.Equal(State(game, "B").Spawn, State(game, "B").Position);
        Assert.Equal(100, State(game, "B").Hull);
        for (var i = game.Elapsed; i < Rules.Duration; i++) game.Tick();
        Assert.Equal(1, game.Result!.ScoreA);
        Assert.Equal(0, game.Result.ScoreB);
        Assert.Equal(0, game.Result.Winner);
    }

    [Fact]
    public void ConfiguredDamageDoesNotAutomaticallyKill()
    {
        var game = New(Rules with { Width = 5, TorpedoDamage = 30 });
        Act(game, "A", PlayerAction.Fire); game.Tick();
        Assert.Equal(70, State(game, "B").Hull);
        Assert.Equal(0, State(game, "A").Kills);
    }

    [Fact]
    public void FireConsumesAmmunitionAndCannotFireWhenEmpty()
    {
        var game = New(Rules with { MaxAmmo = 2 });
        Act(game, "A", PlayerAction.Fire);
        Assert.Equal(0, State(game, "A").Ammo);
        var events = ActAndRead(game, "A", PlayerAction.Fire);
        Assert.DoesNotContain(events, e => e.Kind == "fire");
    }

    [Fact]
    public void CourierFillsToMaximumAfterDelayAndStartsCooldown()
    {
        var game = New();
        Act(game, "A", PlayerAction.Move);
        Act(game, "A", PlayerAction.Fire);
        Act(game, "A", PlayerAction.RequestSupply);
        var pending = State(game, "A");
        Assert.Equal(8, pending.DeliveryAt);
        while (game.Elapsed < 8) game.Tick();
        var delivered = State(game, "A");
        Assert.Equal(100, delivered.Fuel);
        Assert.Equal(10, delivered.Ammo);
        Assert.Null(delivered.DeliveryAt);
        Assert.Equal(28, delivered.SupplyReadyAt);
        Act(game, "A", PlayerAction.RequestSupply);
        Assert.Null(State(game, "A").DeliveryAt);
    }

    [Fact]
    public void MeteorKillsWithoutPersonalKillAndCancelsDelivery()
    {
        var game = New(Rules with { MeteorInterval = 2, MeteorRadius = 0 }, _ => new(1, 1));
        Act(game, "A", PlayerAction.RequestSupply);
        var events = game.Tick();
        Assert.Contains(events, e => e.Kind == "meteor");
        Assert.Equal(1, State(game, "A").Deaths);
        Assert.Equal(0, State(game, "B").Kills);
        Assert.Null(State(game, "A").DeliveryAt);
        Assert.Equal(22, State(game, "A").SupplyReadyAt);
    }

    [Fact]
    public void FriendlyTorpedoDisappearsWithoutDamage()
    {
        var rules = Rules with { TeamSize = 2, Width = 9, Height = 5 };
        var game = new BattleMatch(["A1", "A2"], ["B1", "B2"], rules, _ => new(4, 0));
        Act(game, "A1", PlayerAction.TurnRight);
        Act(game, "A1", PlayerAction.Fire);
        game.Tick();
        Assert.Equal(0, game.TorpedoCount);
        Assert.Equal(100, State(game, "A2").Hull);
    }

    [Fact]
    public void FriendlyCollisionDoesNotCauseDamage()
    {
        var rules = Rules with { TeamSize = 2, Width = 9, Height = 5 };
        var game = new BattleMatch(["A1", "A2"], ["B1", "B2"], rules, _ => new(4, 0));
        Act(game, "A1", PlayerAction.TurnRight);
        Act(game, "A1", PlayerAction.Move);
        var fuel = State(game, "A1").Fuel;
        Act(game, "A1", PlayerAction.Move);
        Assert.Equal(100, State(game, "A1").Hull);
        Assert.Equal(100, State(game, "A2").Hull);
        Assert.Equal(fuel, State(game, "A1").Fuel);
        Assert.Equal(new Cell(1, 2), State(game, "A1").Position);
    }

    [Fact]
    public void RespawnIsImmediateEvenWhenSpawnIsOccupied()
    {
        var rules = Rules with { Width = 5, MeteorInterval = 5, MeteorRadius = 0 };
        var game = New(rules, _ => new Cell(2, 0));
        Act(game, "B", PlayerAction.Move);
        Act(game, "B", PlayerAction.TurnRight);
        game.Submit("B", PlayerAction.Move);
        game.Submit("A", PlayerAction.Move);
        game.Tick();
        Act(game, "A", PlayerAction.Move);
        game.Tick();
        Assert.Equal(1, State(game, "B").Deaths);
        Assert.Equal(State(game, "B").Spawn, State(game, "B").Position);
        Assert.Equal(State(game, "A").Position, State(game, "B").Position);
    }

    [Fact]
    public void ErrorDuringTickStopsMatchToAvoidRepeatingPartialChanges()
    {
        var game = New(Rules with { MeteorInterval = 1 }, _ => new Cell(-1, -1));
        game.Submit("A", PlayerAction.Move);
        Assert.Throws<InvalidOperationException>(() => game.Tick());
        Assert.True(game.Faulted);
        Assert.Throws<InvalidOperationException>(() => game.Tick());
        Assert.Throws<InvalidOperationException>(() => game.Submit("A", PlayerAction.Move));
    }

    [Fact]
    public void EnemyCollisionAppliesConfiguredDamageToBothAndScoresBothDeaths()
    {
        var game = New(Rules with { Width = 5, Duration = 3 });
        Act(game, "A", PlayerAction.Move);
        Act(game, "B", PlayerAction.Move);
        Assert.Equal(1, State(game, "A").Deaths);
        Assert.Equal(1, State(game, "B").Deaths);
        Assert.Equal(1, State(game, "A").Kills);
        Assert.Equal(1, State(game, "B").Kills);
        game.Tick();
        Assert.Equal(1, game.Result!.ScoreA);
        Assert.Equal(1, game.Result.ScoreB);
        Assert.Null(game.Result.Winner);
    }

    [Fact]
    public void CollisionDamageCanBeChangedWithoutChangingMovementCode()
    {
        var game = New(Rules with { Width = 5, CollisionDamage = 35 });
        Act(game, "A", PlayerAction.Move);
        Act(game, "B", PlayerAction.Move);
        Assert.Equal(65, State(game, "A").Hull);
        Assert.Equal(65, State(game, "B").Hull);
        Assert.Equal(0, State(game, "A").Deaths);
        Assert.Equal(0, State(game, "B").Deaths);
    }

    [Fact]
    public void TwoMatchesRunGeneratedMovementInTheirOwnScope()
    {
        var first = New(Rules with { FuelPerMove = 2 });
        var second = New(Rules with { FuelPerMove = 5 });
        Act(first, "A", PlayerAction.Move);
        Assert.Equal(new Cell(2, 1), State(first, "A").Position);
        Assert.Equal(48, State(first, "A").Fuel);
        Assert.Equal(new Cell(1, 1), State(second, "A").Position);
        Act(second, "A", PlayerAction.Move);
        Assert.Equal(45, State(second, "A").Fuel);
        Assert.Equal(48, State(first, "A").Fuel);
    }

    [Fact]
    public void InitialSpawnsCannotOverlapShipsOrObstacles()
    {
        var rules = Rules with { TeamASpawnPoints = [new Cell(1, 1)], TeamBSpawnPoints = [new Cell(1.3, 1)] };
        Assert.Throws<ArgumentException>(() => New(rules));
        Assert.Throws<ArgumentException>(() => New(walls: [new Cell(1.3, 1)]));
    }

    [Fact]
    public void OneOrderPerPlayerIsAnInvariant()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => New(Rules with { MaxActionsPerPlayerPerTick = 2 }));
        var game = New(Rules);
        game.Submit("A", PlayerAction.Move);
        Assert.Throws<InvalidOperationException>(() => game.Submit("A", PlayerAction.TurnLeft));
        game.Tick();
        Act(game, "A", PlayerAction.Move);
        Assert.Equal(new Cell(3, 1), State(game, "A").Position);
    }

    [Fact]
    public void MeteorShapeCanBeChanged()
    {
        var square = New(Rules with { MeteorInterval = 1, MeteorRadius = 1, MeteorShape = MeteorShape.Square }, _ => new Cell(2, 2));
        var circle = New(Rules with { MeteorInterval = 1, MeteorRadius = 1, MeteorShape = MeteorShape.Circle }, _ => new Cell(2, 2));
        square.Tick(); circle.Tick();
        Assert.Equal(1, State(square, "A").Deaths);
        Assert.Equal(0, State(circle, "A").Deaths);
    }

    [Fact]
    public void DefaultTurnLeftAndRightAreOppositeAndDoNotConsumeFuel()
    {
        var game = New();
        Assert.Equal(0, State(game, "A").HeadingDegrees);
        Act(game, "A", PlayerAction.TurnLeft);
        Assert.Equal(270, State(game, "A").HeadingDegrees);
        Assert.Equal(50, State(game, "A").Fuel);
        Act(game, "A", PlayerAction.TurnRight);
        Assert.Equal(0, State(game, "A").HeadingDegrees);
        Assert.Equal(50, State(game, "A").Fuel);
    }

    [Fact]
    public void ArbitraryRotationChangesActualTrajectory()
    {
        var game = New(Rules with { TurnDegrees = 45 });
        Act(game, "A", PlayerAction.TurnRight);
        Assert.Equal(45, State(game, "A").HeadingDegrees);
        Act(game, "A", PlayerAction.Move);
        var position = State(game, "A").Position;
        Assert.Equal(1 + Math.Sqrt(0.5), position.X, 10);
        Assert.Equal(1 + Math.Sqrt(0.5), position.Y, 10);
    }

    [Fact]
    public void FastTorpedoCannotSkipEnemyAlongItsPath()
    {
        var game = New(Rules with { TorpedoSpeed = 5 });
        Act(game, "A", PlayerAction.Fire);
        Assert.Equal(1, State(game, "B").Deaths);
        Assert.Equal(1, State(game, "A").Kills);
    }

    [Fact]
    public void FastShipCannotSkipEnemyOnItsPath()
    {
        var game = New(Rules with { ShipSpeed = 4 });
        Act(game, "A", PlayerAction.Move);
        Assert.Equal(1, State(game, "A").Deaths);
        Assert.Equal(1, State(game, "B").Deaths);
    }

    [Fact]
    public void FastShipStillHitsEnemyBeforeOutOfBounds()
    {
        var game = New(Rules with { ShipSpeed = 100 });
        Act(game, "A", PlayerAction.Move);
        Assert.Equal(1, State(game, "A").Deaths);
        Assert.Equal(1, State(game, "B").Deaths);
    }

    [Fact]
    public void FastProjectileIsStoppedByObstacleBeforeEnemy()
    {
        var game = New(Rules with { TorpedoSpeed = 10 }, walls: [new Cell(3, 1)]);
        Act(game, "A", PlayerAction.Fire);
        Assert.Equal(0, State(game, "B").Deaths);
        Assert.Equal(0, game.TorpedoCount);
    }

    [Fact]
    public void ConfiguredAngleWrapsBeyondFullCircle()
    {
        var game = New(Rules with { TurnDegrees = 110 });
        for (var i = 0; i < 4; i++) Act(game, "A", PlayerAction.TurnRight);
        Assert.Equal(80, State(game, "A").HeadingDegrees);
    }

    [Fact]
    public void ScoreAndAmmoCostAreConfigurable()
    {
        var game = New(Rules with { Width = 5, TorpedoSpeed = 3, ScorePerDeath = 7, AmmoPerShot = 2, Duration = 1 });
        Act(game, "A", PlayerAction.Fire);
        Assert.Equal(3, State(game, "A").Ammo);
        Assert.Equal(7, game.Result!.ScoreA);
    }

    [Fact]
    public void ExplicitSpawnLocationsAreRespected()
    {
        var game = New(Rules with { TeamASpawnPoints = [new Cell(2, 0)], TeamBSpawnPoints = [new Cell(4, 2)] });
        Assert.Equal(new Cell(2, 0), State(game, "A").Spawn);
        Assert.Equal(new Cell(4, 2), State(game, "B").Spawn);
        Assert.Throws<ArgumentException>(() => New(Rules with { TeamASpawnPoints = [new Cell(2, 0)], TeamBSpawnPoints = [new Cell(2, 0)] }));
    }

    private static IReadOnlyList<GameEvent> ActAndRead(BattleMatch game, string id, PlayerAction action)
    { game.Submit(id, action); return game.Tick(); }
}
