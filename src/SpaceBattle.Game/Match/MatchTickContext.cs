using SpaceBattle.Game.Generated;

namespace SpaceBattle.Game.Match;

/// <summary>Состояние и операции одного такта; последовательность создаётся генератором.</summary>
internal sealed class MatchTickContext(
    MatchWorld world,
    ProjectileService projectiles,
    MeteorService meteors,
    OrderProcessor orders,
    Func<int, Cell> meteorPosition)
{
    public int Elapsed => world.Elapsed;
    public bool MeteorDue => Elapsed % world.Rules.Ticks(world.Rules.MeteorInterval) == 0;
    public bool TimeExpired => Elapsed == world.Rules.Ticks(world.Rules.Duration);
    public MatchResult? Result { get; private set; }

    public void Run() => MatchPipeline.Run(this);

    public void ExecuteOrders() => orders.Execute();

    public void AdvanceProjectiles() => projectiles.Advance();
    public void TickClock() => world.AdvanceTime();
    public void ApplyMeteor() => meteors.Apply(meteorPosition(Elapsed));

    public void DeliverSupplies()
    {
        var due = world.Ships.Where(ship => ship.DeliveryAt <= Elapsed);
        foreach (var ship in due)
        {
            ship.CompleteDelivery(Elapsed);
            world.Log("supply-delivered", ship);
        }
    }

    public void RecordResult(IReadOnlyList<GameEvent>? savedEvents = null)
    {
        world.Log("match-ended", null, default);
        Result = new MatchResult(world.ScoreA, world.ScoreB,
            world.Ships.Select(ship => new PlayerResult(ship.Player, ship.Team, ship.Kills, ship.Deaths, ship.LastDeathPosition)).ToList().AsReadOnly())
        {
            FinalMeteor = world.LastMeteor?.Tick == Elapsed ? world.LastMeteor : null,
            FinalEvents = savedEvents?.ToArray() ?? world.Events()
        };
    }
}
