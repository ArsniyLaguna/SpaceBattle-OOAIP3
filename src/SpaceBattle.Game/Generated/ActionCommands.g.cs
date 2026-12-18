// Generated from Mapping.txt. Do not edit.
#nullable enable
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

internal static class ActionCommands
{
    public static void Register(Scope root)
    {
        root.RegisterFactory<ICommand>("command.Move", (scope, args) => MoveRegistration.Create(ShipArgument(args), scope.Resolve<MovementService>(nameof(MovementService))));
        root.RegisterFactory<ICommand>("command.TurnLeft", (scope, args) => TurnLeftRegistration.Create(ShipArgument(args), scope.Resolve<MatchWorld>(nameof(MatchWorld))));
        root.RegisterFactory<ICommand>("command.TurnRight", (scope, args) => TurnRightRegistration.Create(ShipArgument(args), scope.Resolve<MatchWorld>(nameof(MatchWorld))));
        root.RegisterFactory<ICommand>("command.Fire", (scope, args) => FireRegistration.Create(ShipArgument(args), scope.Resolve<ProjectileService>(nameof(ProjectileService))));
        root.RegisterFactory<ICommand>("command.RequestSupply", (scope, args) => RequestSupplyRegistration.Create(ShipArgument(args), scope.Resolve<MatchWorld>(nameof(MatchWorld))));
    }

    public static void ValidateDependencies(Scope scope)
    {
        _ = scope.Resolve<MatchWorld>(nameof(MatchWorld));
        _ = scope.Resolve<MovementService>(nameof(MovementService));
        _ = scope.Resolve<ProjectileService>(nameof(ProjectileService));
    }

    public static ICommand Create(Ioc ioc, MatchShip ship, PlayerAction action)
    {
        if (!Enum.IsDefined(action)) throw new ArgumentOutOfRangeException(nameof(action));
        return ioc.Resolve<ICommand>($"command.{action}", ship);
    }

    private static MatchShip ShipArgument(object?[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Фабрика команды ожидает один корабль.", nameof(args));
        return Scope.Argument<MatchShip>(args, 0);
    }
}
