using SpaceBattle.Game.Generated;

namespace SpaceBattle.Game.Match;

/// <summary>Состояние и операции одного такта; последовательность создаётся генератором.</summary>
internal sealed class MatchTickContext(
    MatchWorld world,
    ProjectileService projectiles,
    MeteorService meteors,
    MatchActionFactory actions,
    List<(string Player, PlayerAction Action)> orders,
    Func<int, Cell> meteorPosition)
{
    public int Elapsed => world.Elapsed;
    public MatchRules Rules => world.Rules;
    public MatchResult? Result { get; private set; }

    public void Run() => MatchPipeline.Run(this);

    public void ExecuteOrders()
    {
        var macro = new MacroCommand(orders.Select(order => actions.Create(world.Ships[order.Player], order.Action)));
        macro.Execute();
        orders.Clear();
    }

    public void AdvanceProjectiles() => projectiles.Advance();
    public void TickClock() => world.Elapsed++;
    public void ApplyMeteor() => meteors.Apply(meteorPosition(Elapsed));

    public void DeliverSupplies()
    {
        foreach (var ship in world.Ships.Values)
            if (ship.Deliver(Elapsed)) world.Log("supply-delivered", ship);
    }

    public void RecordResult()
    {
        Result = new MatchResult(world.Scores[0], world.Scores[1],
            world.Ships.Values.Select(ship => new PlayerResult(ship.Player, ship.Team, ship.Kills, ship.Deaths)).ToList().AsReadOnly());
        world.Log("match-ended", null, default);
    }
}
