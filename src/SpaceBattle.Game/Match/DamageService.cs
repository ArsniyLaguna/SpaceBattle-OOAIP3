namespace SpaceBattle.Game.Match;

internal interface IDamageService
{
    /// <returns>Погиб ли корабль в результате этого попадания.</returns>
    bool Apply(MatchShip target, int damage, MatchShip? attacker);
}

/// <summary>Применяет урон, фиксирует гибель и её последствия.</summary>
internal sealed class DamageService(MatchWorld world) : IDamageService
{
    public bool Apply(MatchShip target, int damage, MatchShip? attacker)
    {
        var at = target.Position;
        world.Log("hit", target, at);
        target.TakeDamage(damage);
        if (target.Hull > 0) return false;

        target.RegisterDeath(world.Elapsed, world.CurrentTick);
        world.AwardOpponentOf(target);
        if (attacker is not null && attacker.Team != target.Team) attacker.RegisterKill();
        world.Log("destroyed", target, at);
        target.Respawn();
        world.Log("respawn", target);
        return true;
    }
}
