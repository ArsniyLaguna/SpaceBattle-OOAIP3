// Generated from Registration.txt. Do not edit.
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

public static class FireRegistration
{
    public static ICommand Create(IWeapon target) => new FireCommand(target);
    internal static ICommand Create(MatchShip ship, ProjectileService projectiles) => Create(new FireAdapter(ship, projectiles));
}
