// Generated from Registration.txt. Do not edit.
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

public static class RequestSupplyRegistration
{
    public static ICommand Create(ISupplyRequester target) => new RequestSupplyCommand(target);
    internal static ICommand Create(MatchShip ship, MatchWorld world) => Create(new RequestSupplyAdapter(ship, world));
}
