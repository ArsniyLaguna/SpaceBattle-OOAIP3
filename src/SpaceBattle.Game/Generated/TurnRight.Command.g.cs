// Generated from Command.txt. Do not edit.
namespace SpaceBattle.Game.Generated;

public sealed class TurnRightCommand(ITurnRight target) : ICommand
{
    public void Execute() => target.TurnRight();
}
