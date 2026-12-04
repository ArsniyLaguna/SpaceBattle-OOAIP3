// Generated from Command.txt. Do not edit.
namespace SpaceBattle.Game.Generated;

public sealed class FireCommand(IWeapon target) : ICommand
{
    public void Execute() => target.Fire();
}
