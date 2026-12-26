// Generated from Mapping.txt. Do not edit.
#nullable enable
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

internal static class ActionCommands
{
    public static void Register(Scope root)
    {
        root.RegisterFactory<ICommand>("command.Move", (scope, args) => MoveRegistration.Create(InputArgument(args), scope.Resolve<MovementService>(nameof(MovementService))));
        root.RegisterFactory<ICommand>("command.TurnLeft", (scope, args) => TurnLeftRegistration.Create(InputArgument(args), scope.Resolve<MatchWorld>(nameof(MatchWorld))));
        root.RegisterFactory<ICommand>("command.TurnRight", (scope, args) => TurnRightRegistration.Create(InputArgument(args), scope.Resolve<MatchWorld>(nameof(MatchWorld))));
        root.RegisterFactory<ICommand>("command.Fire", (scope, args) => FireRegistration.Create(InputArgument(args), scope.Resolve<ProjectileService>(nameof(ProjectileService))));
        root.RegisterFactory<ICommand>("command.RequestSupply", (scope, args) => RequestSupplyRegistration.Create(InputArgument(args), scope.Resolve<MatchWorld>(nameof(MatchWorld))));
    }

    public static void ValidateDependencies(Scope scope)
    {
        _ = scope.Resolve<MatchWorld>(nameof(MatchWorld));
        _ = scope.Resolve<MovementService>(nameof(MovementService));
        _ = scope.Resolve<ProjectileService>(nameof(ProjectileService));
    }

    public static ICommand Create(Ioc ioc, MatchShip target, PlayerAction action)
        => ioc.Resolve<ICommand>($"command.{action}", target);

    private static MatchShip InputArgument(object?[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Фабрика команды ожидает один аргумент.", nameof(args));
        return Scope.Argument<MatchShip>(args, 0);
    }
}
