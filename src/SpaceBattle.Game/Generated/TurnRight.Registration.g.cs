// Generated from Registration.txt. Do not edit.
namespace SpaceBattle.Game.Generated;

public static class TurnRightRegistration
{
    public static ICommand Create(ITurnRight ship) => new TurnRightCommand(new TurnRightAdapter(ship));
}
