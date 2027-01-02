namespace SpaceBattle.Game.Match;

public sealed record SavedProjectile(string Owner, Cell Position, double HeadingDegrees, string[] Overlaps);

public sealed record MatchSnapshot(MatchRules Rules, Cell[] Obstacles, int Elapsed, int ScoreA, int ScoreB,
    PlayerState[] Players, SavedProjectile[] Projectiles, MeteorImpact? LastMeteor = null,
    IReadOnlyList<GameEvent>? FinalEvents = null);

public sealed partial class BattleMatch
{
    public MatchSnapshot Capture()
    {
        Guard.State(BetweenTicks && !_components.Orders.HasOrders, "Сохранять можно только на границе тактов.");
        var world = _components.World;
        return new(world.Rules, world.Map.Obstacles.ToArray(), Elapsed, world.ScoreA, world.ScoreB,
            Players.ToArray(), _components.Projectiles.Save(), world.LastMeteor, Result?.FinalEvents);
    }

    public static BattleMatch Restore(MatchSnapshot state, Func<int, Cell> meteorPosition)
    {
        string[] Team(int team) => state.Players.Where(p => p.Team == team).Select(p => p.Player).ToArray();
        var match = new BattleMatch(Team(0), Team(1), state.Rules, meteorPosition, state.Obstacles);
        match._components.World.Restore(state);
        match._components.Projectiles.Restore(state.Projectiles);
        if (match.Elapsed == state.Rules.Ticks(state.Rules.Duration)) match._components.Tick.RecordResult(state.FinalEvents);
        return match;
    }
}
