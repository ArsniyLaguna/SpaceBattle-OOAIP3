using SpaceBattle.Game.Match;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests
{
    [Fact]
    public async Task StateReturnsOnlyEventsAfterRequestedTick()
    {
        await using var server = Make(ms: 200);
        var player = await New(server);
        var id = await Start(server, player);
        var before = await State(server, player);
        Assert.Null(before.Events);
        var tick = before.State.Elapsed + 1;
        Assert.IsNotType<Failure>(await server.Send(player, new("act", Game: id, Tick: tick, Action: PlayerAction.RequestSupply)));
        var next = Assert.IsType<View>(await server.Send(player, new("state", AfterTick: tick - 1)));
        var supply = Assert.Single(next.Events!, e => e.Kind == "supply-requested");
        Assert.Equal(player.Player, supply.Player);
        var repeated = Assert.IsType<View>(await server.Send(player, new("state", AfterTick: next.State.Elapsed)));
        Assert.DoesNotContain(repeated.Events!, e => e.Kind == supply.Kind);
        Assert.IsType<Failure>(await server.Send(player, new("state", AfterTick: -1)));
    }
}
