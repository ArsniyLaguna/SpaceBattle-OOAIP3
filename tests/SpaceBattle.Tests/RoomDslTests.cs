using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public class RoomDslTests
{
    [Fact]
    public void ReadsOnlySpecifiedSettings()
    {
        var request = RoomDsl.Parse("size = 2\r\ninitialFuelFraction=0.25\nmeteorShape=Circle\nmaxHull=80");
        Assert.Equal("create", request.Op);
        Assert.Equal(2, request.Size);
        Assert.Equal(0.25, request.Rules!.InitialFuelFraction);
        Assert.Equal("Circle", request.Rules.MeteorShape.ToString());
        Assert.Equal(80, request.Rules.MaxHull);
        Assert.Null(request.Rules.Duration);
    }

    [Theory]
    [InlineData("")]
    [InlineData("duration=10")]
    [InlineData("size=2\nsize=5")]
    [InlineData("size=2\nduration=1\nduration=2")]
    [InlineData("size=2\nDuration=1")]
    [InlineData("size=2\nwidth=10")]
    [InlineData("size=2\nmaxAmmo=1.5")]
    [InlineData("size=2\nmaxAmmo=null")]
    [InlineData("size=2\nshipSpeed=NaN")]
    [InlineData("size=2\nshipSpeed=1,5")]
    [InlineData("size=2\nmeteorShape=0")]
    [InlineData("size=2\nmeteorShape=circle")]
    [InlineData("size=2\nmaxHull=1=2")]
    public void RejectsMalformedInput(string text) => Assert.Throws<FormatException>(() => RoomDsl.Parse(text));
}
