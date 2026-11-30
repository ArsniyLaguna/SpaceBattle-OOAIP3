using System.Text.Json;
using SpaceBattle.Configuration;
using SpaceBattle.Demo;
using SpaceBattle.Game.Match;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class DemoIntegrationTests
{
    [Fact]
    public void AutoMatchFinishesAndSavesRealScoresAndPlayerStatistics()
    {
        var settings = GameSettings.Load(Path.Combine(AppContext.BaseDirectory, "config", "match.json"));
        var temp = Path.Combine(Path.GetTempPath(), $"spacebattle-{Guid.NewGuid():N}.json");
        using var output = new StringWriter();
        try
        {
            var result = new AutonomousMatchRunner().Run(settings, output, temp, new SimplePilot(settings.Match, settings.Demo.MoveEveryTicks));
            Assert.Equal(10, result.Players.Count);
            Assert.Contains("120 с | match-ended", output.ToString());
            Assert.Contains("Итог:", output.ToString());
            Assert.Equal(result.Players.Where(p => p.Team == 1).Sum(p => p.Deaths) * settings.Match.ScorePerDeath, result.ScoreA);
            Assert.Equal(result.Players.Where(p => p.Team == 0).Sum(p => p.Deaths) * settings.Match.ScorePerDeath, result.ScoreB);
            using var json = JsonDocument.Parse(File.ReadAllText(temp));
            Assert.Equal(10, json.RootElement.GetProperty("Players").GetArrayLength());
            Assert.Equal(result.ScoreA, json.RootElement.GetProperty("ScoreA").GetInt32());
            Assert.Equal(result.ScoreB, json.RootElement.GetProperty("ScoreB").GetInt32());
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    [Fact]
    public void ControllerUsesBothDirectionsAndRequestsSupply()
    {
        var settings = GameSettings.Load(Path.Combine(AppContext.BaseDirectory, "config", "match.json"));
        var pilot = new SimplePilot(settings.Match, settings.Demo.MoveEveryTicks);
        PlayerState Ship(string id, int team, Cell position, double heading, int fuel = 50) =>
            new(id, team, position, position, heading, 100, fuel, 5, 0, 0, null, 0);
        var self = Ship("A", 0, new(5, 5), 0);
        MatchObservation Observe(PlayerState me, Cell target) => new(0, 0, 0, [me, Ship("B", 1, target, 180)], [], settings.Match, [], null);
        Assert.Equal(PlayerAction.TurnRight, pilot.Decide("A", Observe(self, new(5, 8))));
        Assert.Equal(PlayerAction.TurnLeft, pilot.Decide("A", Observe(self, new(5, 2))));
        Assert.Equal(PlayerAction.RequestSupply, pilot.Decide("A", Observe(self with { Fuel = 0 }, new(8, 5))));
    }
}
