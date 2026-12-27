// Generated from Pipeline.txt. Do not edit.
using SpaceBattle.Game.Match;

namespace SpaceBattle.Game.Generated;

internal static class MatchPipeline
{
    private static readonly Action<MatchTickContext>[] Steps =
    [
        static tick => tick.ExecuteOrders(),
        static tick => tick.AdvanceProjectiles(),
        static tick => tick.TickClock(),
        When(static tick => tick.Elapsed % tick.Rules.MeteorInterval == 0, static tick => tick.ApplyMeteor()),
        static tick => tick.DeliverSupplies(),
        When(static tick => tick.Elapsed == tick.Rules.Duration, static tick => tick.RecordResult())
    ];

    public static void Run(MatchTickContext tick)
    {
        foreach (var step in Steps) step(tick);
    }

    private static Action<MatchTickContext> When(
        Func<MatchTickContext, bool> condition, Action<MatchTickContext> run) => tick =>
    {
        if (condition(tick)) run(tick);
    };
}
