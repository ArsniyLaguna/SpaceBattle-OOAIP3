// Generated from Command.txt. Do not edit.
namespace SpaceBattle.Game.Generated;

public sealed class TurnLeftCommand(ITurnLeft target) : ICommand
{
    public void Execute() => target.TurnLeft();
}
