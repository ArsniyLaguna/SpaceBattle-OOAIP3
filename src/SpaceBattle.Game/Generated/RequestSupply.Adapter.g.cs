// Generated from Adapter.txt. Do not edit.
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

internal sealed class RequestSupplyAdapter(MatchShip ship, MatchWorld world) : ISupplyRequester
{
    public void RequestSupply()
    {
        ship.RequestSupply(world);
    }
}