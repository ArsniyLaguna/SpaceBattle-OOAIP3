using SpaceBattle.Game.Generated;

namespace SpaceBattle.Game.Match;

/// <summary>Берёт службы из области конкретной игры и поручает сгенерированному отображению собрать команду.</summary>
internal sealed class MatchActionFactory
{
    private readonly MatchWorld _world;
    private readonly MovementService _movement;
    private readonly ProjectileService _projectiles;

    public MatchActionFactory(Scope scope)
    {
        _world = scope.Resolve<MatchWorld>("world");
        _movement = scope.Resolve<MovementService>("movement");
        _projectiles = scope.Resolve<ProjectileService>("projectiles");
    }

    public ICommand Create(MatchShip ship, PlayerAction action) =>
        ActionCommands.Create(action, ship, _world, _movement, _projectiles);
}
