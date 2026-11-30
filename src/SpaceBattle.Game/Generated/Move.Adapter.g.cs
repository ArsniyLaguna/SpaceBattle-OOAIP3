// Generated from Adapter.txt. Do not edit.
namespace SpaceBattle.Game.Generated;

public sealed class MoveAdapter(IMovable ship) : IMovable
{
    public void Move() => ship.Move();
}
