// Generated from Mapping.txt. Do not edit.
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

internal static class ActionCommands
{
    public static ICommand Create(PlayerAction action, MatchShip ship, MatchWorld world, MovementService movement, ProjectileService projectiles) => action switch
    {
        PlayerAction.Move => MoveRegistration.Create(ship, movement),
        PlayerAction.TurnLeft => TurnLeftRegistration.Create(ship, world),
        PlayerAction.TurnRight => TurnRightRegistration.Create(ship, world),
        PlayerAction.Fire => FireRegistration.Create(ship, projectiles),
        PlayerAction.RequestSupply => RequestSupplyRegistration.Create(ship, world),
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Неизвестное действие.")
    };
}