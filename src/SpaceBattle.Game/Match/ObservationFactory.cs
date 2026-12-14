namespace SpaceBattle.Game.Match;

internal sealed class ObservationFactory(MatchWorld world, ProjectileService projectiles)
{
    public IReadOnlyList<PlayerState> Players() =>
        world.Ships.Values.Select(ship => ship.State()).ToList().AsReadOnly();

    public MatchObservation Create(MatchResult? result) => new(
        world.Elapsed, world.Scores[0], world.Scores[1], Players(), projectiles.Snapshot(),
        world.Rules, world.Obstacles.ToList().AsReadOnly(), result);
}
