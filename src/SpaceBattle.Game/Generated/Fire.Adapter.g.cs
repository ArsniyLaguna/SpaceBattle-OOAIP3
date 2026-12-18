// Generated from Adapter.txt. Do not edit.
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

internal sealed class FireAdapter(MatchShip ship, ProjectileService projectiles) : IWeapon
{
    public void Fire()
    {
        projectiles.Fire(ship);
    }
}