using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class MapBoundaryTests
{
    [Theory]
    [InlineData(0, 0, 0, 0, null)]
    [InlineData(0, 2, 0, 4, null)]
    [InlineData(0, 2, 4, 2, null)]
    [InlineData(0, 2, -4, 2, 0d)]
    [InlineData(2, 2, -2, -2, 0.5d)]
    [InlineData(2, 2, -2, -6, 0.25d)]
    [InlineData(28, 8, 30, 10, 1d)]
    public void FindsFirstBoundaryInDirectionOfTravel(int x, int y, int endX, int endY, double? expected)
    {
        var rules = GameSettings.Load(Path.Combine(AppContext.BaseDirectory, "config", "match.json")).Match;
        var map = new MatchMap(rules, []);
        Assert.Equal(expected, map.BoundaryFraction(new Cell(x, y), new Cell(endX, endY)));
    }
}
