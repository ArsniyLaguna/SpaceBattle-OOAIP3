namespace SpaceBattle.Game.Match;

internal interface IDamageService
{
    void Apply(MatchShip target, int damage, MatchShip? attacker);
}

/// <summary>Применяет урон, фиксирует гибель и её последствия.</summary>
internal sealed class DamageService(MatchWorld world) : IDamageService
{
    public void Apply(MatchShip target, int damage, MatchShip? attacker)
    {
        var at = target.Position;
        world.Log("hit", target, at);
        if (!target.Damage(damage, world.Elapsed)) return;
        world.AwardOpponentOf(target);
        if (attacker is not null && attacker.Team != target.Team) attacker.RegisterKill();
        world.Log("destroyed", target, at);
        target.Respawn();
        world.Log("respawn", target);
    }
}
