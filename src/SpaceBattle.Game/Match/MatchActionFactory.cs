using SpaceBattle.Game.Generated;

namespace SpaceBattle.Game.Match;

/// <summary>Создаёт команды, используя зависимости конкретной игровой области.</summary>
internal sealed class MatchActionFactory(Scope scope)
{
    private sealed class MoveTarget(MovementService movement, MatchShip ship) : IMovable
    { public void Move() => movement.Move(ship); }
    private sealed class TurnRightTarget(MatchWorld world, MatchShip ship) : ITurnRight
    { public void TurnRight() { ship.Turn(); world.Log("turn", ship); } }
    private sealed class CallbackCommand(Action action) : ICommand
    { public void Execute() => action(); }

    public ICommand Create(MatchShip ship, PlayerAction action)
    {
        var world = scope.Resolve<MatchWorld>("world");
        var projectiles = scope.Resolve<ProjectileService>("projectiles");
        return action switch
        {
            PlayerAction.Move => scope.Resolve<Func<IMovable, ICommand>>("command.move")(new MoveTarget(scope.Resolve<MovementService>("movement"), ship)),
            PlayerAction.TurnRight => scope.Resolve<Func<ITurnRight, ICommand>>("command.turn-right")(new TurnRightTarget(world, ship)),
            PlayerAction.TurnLeft => new CallbackCommand(() => { ship.TurnLeft(); world.Log("turn", ship); }),
            PlayerAction.Fire => new CallbackCommand(() => projectiles.Fire(ship)),
            PlayerAction.RequestSupply => new CallbackCommand(() => { if (ship.RequestSupply(world.Elapsed)) world.Log("supply-requested", ship); }),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }
    public static Scope Shared()
    {
        var shared = new Scope();
        shared.Register<Func<IMovable, ICommand>>("command.move", MoveRegistration.Create);
        shared.Register<Func<ITurnRight, ICommand>>("command.turn-right", TurnRightRegistration.Create);
        shared.Seal();
        return shared;
    }
}
