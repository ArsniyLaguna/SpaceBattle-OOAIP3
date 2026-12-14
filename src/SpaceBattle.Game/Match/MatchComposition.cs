using SpaceBattle.Game.Generated;

namespace SpaceBattle.Game.Match;

/// <summary>Создаёт независимые службы матча под общими фабриками команд.</summary>
internal static class MatchComposition
{
    internal sealed record Components(MatchWorld World, ProjectileService Projectiles, MeteorService Meteors,
        MatchActionFactory Actions, Ioc Ioc, Scope Scope);

    private static readonly Ioc SharedIoc = CreateIoc();

    private static Ioc CreateIoc()
    {
        var root = new Scope();
        ActionCommands.Register(root);
        root.Seal();
        return new Ioc(root);
    }

    public static Components Create(MatchRules rules, IEnumerable<Cell> obstacles)
    {
        var world = new MatchWorld(rules, obstacles);
        var damage = new DamageService(world);
        var projectiles = new ProjectileService(world, damage);
        var meteors = new MeteorService(world, damage);
        var scope = new Scope(SharedIoc.Root);
        scope.Register(nameof(MatchWorld), world);
        scope.Register(nameof(ProjectileService), projectiles);
        scope.Register(nameof(MovementService), new MovementService(world, damage, projectiles));
        scope.Seal();
        ActionCommands.ValidateDependencies(scope);
        return new Components(world, projectiles, meteors, new MatchActionFactory(SharedIoc), SharedIoc, scope);
    }
}
