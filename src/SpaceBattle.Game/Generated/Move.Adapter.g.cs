// Generated from Adapter.txt. Do not edit.
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

internal sealed class MoveAdapter(MatchShip ship, MovementService movement) : IMovable
{
    public void Move()
    {
        movement.Move(ship);
    }
}