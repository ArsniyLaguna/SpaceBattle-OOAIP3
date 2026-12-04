// Generated from Command.txt. Do not edit.
namespace SpaceBattle.Game.Generated;

public sealed class RequestSupplyCommand(ISupplyRequester target) : ICommand
{
    public void Execute() => target.RequestSupply();
}
