// Generated from Pipeline.txt. Do not edit.
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

internal static class MatchPipeline
{
    public static void Run(MatchTickContext tick)
    {
        tick.ExecuteOrders();
        tick.AdvanceProjectiles();
        tick.TickClock();
        if (tick.Elapsed % tick.Rules.MeteorInterval == 0) tick.ApplyMeteor();
        tick.DeliverSupplies();
        if (tick.Elapsed == tick.Rules.Duration) tick.RecordResult();
    }
}
