// Generated from Adapter.txt. Do not edit.
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

internal sealed class TurnRightAdapter(MatchShip ship, MatchWorld world) : ITurnRight
{
    public void TurnRight()
    {
        ship.Turn();
        world.Log("turn", ship);
    }
}