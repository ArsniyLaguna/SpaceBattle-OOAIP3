using SpaceBattle.Game.Match;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests
{
    [Theory]
    [InlineData(MeteorShape.Square, 4)]
    [InlineData(MeteorShape.Circle, 5)]
    public void ObservationsKeepActualMeteorBetweenTicksAndAfterRestore(MeteorShape shape, int duration)
    {
        var rules = Rules with { TeamSize = 1, TicksPerSecond = 5, Duration = duration,
            MeteorInterval = 2, MeteorShape = shape };
        var match = new BattleMatch(["a"], ["b"], rules, _ => new(2, 3));
        while (match.Elapsed < 9) match.Tick();
        Assert.Null(match.Observe().LastMeteor);
        var hit = Assert.Single(match.Tick(), e => e.Kind == "meteor");
        var expected = new MeteorImpact(10, hit.Position);
        Assert.Equal(expected, match.Observe().LastMeteor);
        match = BattleMatch.Restore(match.Capture(), _ => new(0, 0));
        match.Tick();
        Assert.Equal(expected, match.Observe().LastMeteor);
        while (match.Result == null) match.Tick();
        var last = new MeteorImpact(20, new(0, 0));
        Assert.Equal(last, match.Observe().LastMeteor);
        Assert.Equal(duration == 4 ? last : null, match.Result.FinalMeteor);
    }
}
