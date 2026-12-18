// Generated from Registration.txt. Do not edit.
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

public static class TurnLeftRegistration
{
    public static ICommand Create(ITurnLeft target) => new TurnLeftCommand(target);
    internal static ICommand Create(MatchShip ship, MatchWorld world) => Create(new TurnLeftAdapter(ship, world));
}
