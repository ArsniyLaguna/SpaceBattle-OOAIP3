// Generated from Registration.txt. Do not edit.
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

public static class MoveRegistration
{
    public static ICommand Create(IMovable target) => new MoveCommand(target);
    internal static ICommand Create(MatchShip ship, MovementService movement) => Create(new MoveAdapter(ship, movement));
}
