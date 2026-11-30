namespace SpaceBattle.Game.Match;

/// <summary>Создаёт взаимосвязанные объекты одной игровой сессии.</summary>
internal static class MatchComposition
{
    internal sealed record Components(MatchWorld World, ProjectileService Projectiles, MeteorService Meteors, MatchActionFactory Actions);

    public static Components Create(MatchRules rules, IEnumerable<Cell> obstacles)
    {
        var world = new MatchWorld(rules, obstacles);
        var damage = new DamageService(world);
        var projectiles = new ProjectileService(world, damage);
        var meteors = new MeteorService(world, damage);
        var scope = new Scope(MatchActionFactory.Shared());
        scope.Register("world", world);
        scope.Register("projectiles", projectiles);
        scope.Register("movement", new MovementService(world, damage));
        scope.Seal();
        return new Components(world, projectiles, meteors, new MatchActionFactory(scope));
    }
}
