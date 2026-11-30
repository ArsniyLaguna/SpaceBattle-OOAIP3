// Generated from Registration.txt. Do not edit.
namespace SpaceBattle.Game.Generated;

public static class MoveRegistration
{
    public static ICommand Create(IMovable ship) => new MoveCommand(new MoveAdapter(ship));
}
