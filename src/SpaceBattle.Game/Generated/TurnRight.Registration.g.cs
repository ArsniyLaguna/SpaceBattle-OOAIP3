// Generated from Registration.txt. Do not edit.
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

public static class TurnRightRegistration
{
    public static ICommand Create(ITurnRight target) => new TurnRightCommand(target);
    internal static ICommand Create(MatchShip ship, MatchWorld world) => Create(new TurnRightAdapter(ship, world));
}
