// Generated from Command.txt. Do not edit.
namespace SpaceBattle.Game.Generated;

public sealed class MoveCommand(IMovable target) : ICommand
{
    public void Execute() => target.Move();
}
