using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;
using Xunit;

namespace SpaceBattle.Tests;

/// <summary>Порядок попадания торпеды и касания границы карты.</summary>
public sealed class ProjectileRegressionTests
{
    private static MatchRules Rules => GameSettings.Load(Path.Combine(AppContext.BaseDirectory, "config", "match.json")).Match with
    {
        TeamSize = 1,
        Width = 7,
        Height = 3,
        TeamASpawnPoints = [new Cell(1, 1)],
        TeamBSpawnPoints = [new Cell(6, 1)],
        TorpedoSpeed = 10,
        MeteorInterval = 1000
    };

    private static BattleMatch Create(MatchRules? rules = null, IEnumerable<Cell>? obstacles = null) =>
        new(["A"], ["B"], rules ?? Rules, _ => new Cell(2, 0), obstacles);

    [Fact]
    public void RespawnBlocksTorpedoesAndFiringForTwoSecondsAcrossRestore()
    {
        var game = Create();
        game.Submit("A", PlayerAction.Fire);
        game.Tick();
        var ammunition = game.Players.Single(p => p.Player == "B").Ammo;
        game = BattleMatch.Restore(game.Capture(), _ => new Cell(2, 0));
        for (var tick = 0; tick < 2; tick++)
        {
            game.Submit("A", PlayerAction.Fire);
            game.Submit("B", PlayerAction.Fire);
            game.Tick();
            var target = game.Players.Single(p => p.Player == "B");
            Assert.Equal(1, target.Deaths);
            Assert.Equal(ammunition, target.Ammo);
            Assert.Equal("respawning", game.LastRefusal("B"));
        }
        game.Submit("A", PlayerAction.Fire);
        game.Submit("B", PlayerAction.Fire);
        game.Tick();
        Assert.Null(game.LastRefusal("B"));
        Assert.Equal(2, game.Players.Single(p => p.Player == "B").Deaths);
        Assert.Equal(1, game.Players.Single(p => p.Player == "A").Deaths);
    }

    [Fact]
    public void TargetOnBoundaryReceivesDamageWhenSurfaceIsHitFirst()
    {
        var game = Create();
        game.Submit("A", PlayerAction.Fire);
        var events = game.Tick();

        Assert.Equal(1, game.Players.Single(p => p.Player == "B").Deaths);
        Assert.Equal(1, game.Players.Single(p => p.Player == "A").Kills);
        Assert.Contains(events, e => e.Kind == "destroyed" && e.Player == "B");
        Assert.Equal(0, game.TorpedoCount);
    }

    [Fact]
    public void ObstacleBeforeBoundaryTargetStopsProjectile()
    {
        var game = Create(obstacles: [new Cell(4, 1)]);
        game.Submit("A", PlayerAction.Fire);
        var events = game.Tick();

        Assert.Equal(0, game.Players.Single(p => p.Player == "B").Deaths);
        Assert.Equal(100, game.Players.Single(p => p.Player == "B").Hull);
        Assert.DoesNotContain(events, e => e.Kind == "destroyed");
        Assert.Equal(0, game.TorpedoCount);
    }

    [Fact]
    public void ProjectileAtBoundaryCannotHitShipBehindShooter()
    {
        var rules = Rules with { TeamAInitialHeadingDegrees = 180 };
        var game = Create(rules);
        game.Submit("A", PlayerAction.Fire);
        game.Tick();

        Assert.Equal(0, game.Players.Single(p => p.Player == "B").Deaths);
        Assert.Equal(0, game.TorpedoCount);
    }

    [Fact]
    public void FriendlyTargetOnBoundaryConsumesProjectileWithoutDamage()
    {
        var rules = Rules with
        {
            TeamSize = 2,
            Height = 5,
            TeamASpawnPoints = [new Cell(1, 1), new Cell(6, 1)],
            TeamBSpawnPoints = [new Cell(1, 3), new Cell(5, 3)]
        };
        var game = new BattleMatch(["A1", "A2"], ["B1", "B2"], rules, _ => new Cell(3, 0));
        game.Submit("A1", PlayerAction.Fire);
        var events = game.Tick();

        Assert.Equal(100, game.Players.Single(p => p.Player == "A2").Hull);
        Assert.Equal(0, game.Players.Single(p => p.Player == "A2").Deaths);
        Assert.DoesNotContain(events, e => e.Kind == "hit" && e.Player == "A2");
        Assert.Equal(0, game.TorpedoCount);
    }
    [Fact]
    public void TorpedoFirstLeavesShipsOverlappingAtFireTime()
    {
        var rules = Rules with { Width = 5, TeamASpawnPoints = null, TeamBSpawnPoints = null, MeteorInterval = 5, MeteorRadius = 0, TorpedoSpeed = 1 };
        var game = Create(rules);
        game.Submit("B", PlayerAction.Move); game.Tick();
        game.Submit("B", PlayerAction.TurnRight); game.Tick();
        game.Submit("B", PlayerAction.Move); game.Submit("A", PlayerAction.Move); game.Tick();
        game.Submit("A", PlayerAction.Move); game.Tick();
        game.Tick(); // B погибает от метеорита и появляется на занятой точке.
        Assert.Equal(game.Players.Single(p => p.Player == "A").Position, game.Players.Single(p => p.Player == "B").Position);
        game.Tick(); game.Tick(); // Защита B не должна влиять на проверку выхода торпеды.
        game.Submit("A", PlayerAction.Fire); game.Tick();
        Assert.Equal(1, game.Players.Single(p => p.Player == "B").Deaths);
        Assert.Equal(100, game.Players.Single(p => p.Player == "B").Hull);
    }

    [Fact]
    public void SimultaneousHitDamagesAllEnemiesAtSamePoint()
    {
        var rules = Rules with
        {
            TeamSize = 2, Width = 9, Height = 5, MeteorInterval = 3, MeteorRadius = 0,
            TeamASpawnPoints = [new Cell(1, 1), new Cell(1, 3)],
            TeamBSpawnPoints = [new Cell(5, 1), new Cell(5, 3)]
        };
        var game = new BattleMatch(["A1", "A2"], ["B1", "B2"], rules, _ => new Cell(4, 1));
        game.Submit("B1", PlayerAction.Move); game.Submit("B2", PlayerAction.TurnRight); game.Tick();
        game.Submit("B2", PlayerAction.Move); game.Tick();
        game.Submit("B2", PlayerAction.Move); game.Tick(); // B1 появляется на точке B2
        Assert.Equal(game.Players.Single(p => p.Player == "B1").Position, game.Players.Single(p => p.Player == "B2").Position);
        game.Tick(); game.Tick(); // Ждём окончания двухсекундной защиты B1.
        game.Submit("A1", PlayerAction.Fire); game.Tick();
        Assert.Equal(2, game.Players.Single(p => p.Player == "B1").Deaths);
        Assert.Equal(1, game.Players.Single(p => p.Player == "B2").Deaths);
        Assert.Equal(2, game.Players.Single(p => p.Player == "A1").Kills);
        Assert.Equal(3, game.Players.Where(p => p.Team == 1).Sum(p => p.Deaths)); // один метеорит + два попадания
    }



}
