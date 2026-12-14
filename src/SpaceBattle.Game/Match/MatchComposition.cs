using SpaceBattle.Game.Generated;

namespace SpaceBattle.Game.Match;

/// <summary>Создаёт независимые службы матча под общими фабриками команд.</summary>
internal static class MatchComposition
{
    internal sealed record Components(MatchWorld World, ProjectileService Projectiles, OrderProcessor Orders,
        ObservationFactory Observations, MatchTickContext Tick, Func<IDisposable> EnterScope);

    private static readonly Ioc SharedIoc = CreateIoc();

    private static Ioc CreateIoc()
    {
        var root = new Scope();
        ActionCommands.Register(root);
        root.Seal();
        return new Ioc(root);
    }

    public static Components Create(MatchRules rules, IEnumerable<Cell> obstacles, Func<int, Cell> meteorPosition)
    {
        var world = new MatchWorld(rules, obstacles);
        var damage = new DamageService(world);
        var projectiles = new ProjectileService(world, damage);
        var meteors = new MeteorService(world, damage);
        var scope = new Scope(SharedIoc.Root);
        scope.Register(nameof(MatchWorld), world);
        scope.Register(nameof(ProjectileService), projectiles);
        scope.Register(nameof(MovementService), new MovementService(world, damage, projectiles.Contacts));
        scope.Seal();
        ActionCommands.ValidateDependencies(scope);
        var orders = new OrderProcessor(world, new MatchActionFactory(SharedIoc));
        var tick = new MatchTickContext(world, projectiles, meteors, orders, meteorPosition);
        return new Components(world, projectiles, orders, new ObservationFactory(world, projectiles),
            tick, () => SharedIoc.Enter(scope));
    }
}
