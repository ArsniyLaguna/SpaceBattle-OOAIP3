// Generated from Adapter.txt. Do not edit.
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

internal sealed class TurnLeftAdapter(MatchShip ship, MatchWorld world) : ITurnLeft
{
    public void TurnLeft()
    {
        ship.TurnLeft();
        world.Log("turn", ship);
    }
}