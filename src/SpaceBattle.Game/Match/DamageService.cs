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
        world.Scores[1 - target.Team] += world.Rules.ScorePerDeath;
        if (attacker is not null && attacker.Team != target.Team) attacker.Kills++;
        world.Log("destroyed", target, at);
        target.Respawn();
        world.Log("respawn", target);
    }
}
