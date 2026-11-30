// Generated from Adapter.txt. Do not edit.
namespace SpaceBattle.Game.Generated;

public sealed class TurnRightAdapter(ITurnRight ship) : ITurnRight
{
    public void TurnRight() => ship.TurnRight();
}
