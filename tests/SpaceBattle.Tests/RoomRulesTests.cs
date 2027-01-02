using SpaceBattle.Game.Match;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests
{
    [Fact]
    public async Task RoomRulesAreIsolatedAndSurviveRestart()
    {
        string token;
        var custom = new RoomRules(MaxHull: 240, TorpedoDamage: 35, MaxAmmo: 18,
            Duration: 90, InitialFuelFraction: 0.75, MeteorShape: MeteorShape.Circle);
        await using (var server = Make())
        {
            token = await server.Register();
            var owner = (await server.Connect(token))!;
            var other = await New(server);
            await server.Send(owner, new("create", Size: 2, Rules: custom));
            var room = Assert.Single(await Rooms(server, other));
            Assert.Equal(240, room.Settings.Rules.MaxHull);
            Assert.Equal(10, room.Settings.Rules.TorpedoSpeed);
            await server.Send(other, new("create", Size: 2));
            var defaults = (await Rooms(server, owner)).Single(r => r.Id != room.Id);
            Assert.Equal(100, defaults.Settings.Rules.MaxHull);
            Assert.Equal(100, defaults.Settings.Rules.TorpedoDamage);
            for (var i = 0; i < 3; i++)
                Assert.IsNotType<Failure>(await server.Send(await New(server), new("join", room.Id)));
            Verify(await State(server, owner));
        }
        await using var standby = Make();
        await standby.Restore();
        Verify(await State(standby, (await standby.Connect(token))!));

        static void Verify(View view)
        {
            Assert.Equal(35, view.State.Rules.TorpedoDamage);
            Assert.Equal(90, view.State.Rules.Duration);
            Assert.Equal(MeteorShape.Circle, view.State.Rules.MeteorShape);
            Assert.All(view.State.Players, p => Assert.Equal((240, 9, 75), (p.Hull, p.Ammo, p.Fuel)));
        }
    }

    [Fact]
    public void CustomDamageAppliesToAllSources()
    {
        var rules = Rules with
        {
            TeamSize = 1, MaxHull = 200, TorpedoDamage = 30, ObstacleDamage = 20,
            MeteorDamage = 10, CollisionDamage = 40, MeteorInterval = 1, MeteorRadius = 0,
            TeamASpawnPoints = [new(1, 5)], TeamBSpawnPoints = [new(2, 5)]
        };
        var match = new BattleMatch(["a"], ["b"], rules, _ => new(2, 5));
        match.Submit("a", PlayerAction.Fire);
        match.Tick();
        Assert.Equal(160, match.Players[1].Hull);
        match.Submit("a", PlayerAction.Move);
        match.Tick();
        Assert.Equal(160, match.Players[0].Hull);
        Assert.Equal(110, match.Players[1].Hull);
        var obstacle = new BattleMatch(["a"], ["b"], rules with { TeamBSpawnPoints = [new(6, 5)] },
            _ => new(0, 0), [new(2, 5)]);
        obstacle.Submit("a", PlayerAction.Move);
        obstacle.Tick();
        Assert.Equal(180, obstacle.Players[0].Hull);
    }
}
