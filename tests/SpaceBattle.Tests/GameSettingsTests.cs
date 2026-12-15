using SpaceBattle.Demo;
using System.Text.Json;
using System.Text.Json.Nodes;
using SpaceBattle.Game.Match;
using SpaceBattle.Configuration;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class GameSettingsTests
{
    private static string Source => Path.Combine(AppContext.BaseDirectory, "config", "match.json");

    [Theory]
    [InlineData("null", false)]
    [InlineData("{\"match\":null}", false)]
    [InlineData("{\"obstacles\":null}", true)]
    public void RejectsNullConfiguration(string content, bool map)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, content);
            if (map) Assert.Throws<InvalidDataException>(() => MapSettings.Load(path));
            else Assert.Throws<InvalidDataException>(() => GameSettings.Load(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void JsonChangesRuntimeSettingsWithoutChangingCode()
    {
        var json = JsonNode.Parse(File.ReadAllText(Source))!;
        json["match"]!["teamSize"] = 2;
        json["match"]!["duration"] = 4;
        json["match"]!["turnDegrees"] = 45;
        json["match"]!["torpedoDamage"] = 17;
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, json.ToJsonString());
            var settings = GameSettings.Load(path);
            var game = new BattleMatch(["a1", "a2"], ["b1", "b2"], settings.Match, _ => new(15, 0));
            game.Submit("a1", PlayerAction.TurnRight);
            game.Tick();
            Assert.Equal(45, game.Players.Single(p => p.Player == "a1").HeadingDegrees);
            Assert.Equal(17, settings.Match.TorpedoDamage);
            for (var i = 1; i < settings.Match.Duration; i++) game.Tick();
            Assert.NotNull(game.Result);
            Assert.Equal(4, game.Players.Count);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void MissingRequiredAndUnknownFieldsAreRejected()
    {
        var path = Path.GetTempFileName();
        try
        {
            var missing = JsonNode.Parse(File.ReadAllText(Source))!;
            missing["match"]!.AsObject().Remove("duration");
            File.WriteAllText(path, missing.ToJsonString());
            Assert.Throws<JsonException>(() => GameSettings.Load(path));
            var unknown = JsonNode.Parse(File.ReadAllText(Source))!;
            unknown["match"]!["duraton"] = 10;
            File.WriteAllText(path, unknown.ToJsonString());
            Assert.Throws<JsonException>(() => GameSettings.Load(path));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("deliverySeconds", int.MaxValue)]
    [InlineData("deliveryCooldown", int.MaxValue)]
    [InlineData("scorePerDeath", int.MaxValue)]
    [InlineData("ammoPerShot", 11)]
    [InlineData("fuelPerMove", 101)]
    [InlineData("shipSpeed", 1e-14)]
    [InlineData("torpedoSpeed", 1e-14)]
    [InlineData("shipSpeed", 0)]
    [InlineData("torpedoSpeed", -1)]
    [InlineData("shipRadius", 0)]
    [InlineData("obstacleRadius", -1)]
    [InlineData("maxActionsPerPlayerPerTick", 0)]
    [InlineData("ammoPerShot", 0)]
    [InlineData("scorePerDeath", -1)]
    [InlineData("initialFuelFraction", 1.1)]
    [InlineData("initialAmmoFraction", -0.1)]
    [InlineData("initialHullFraction", 0)]
    public void InvalidRuleValuesAreRejected(string property, double value)
    {
        var json = JsonNode.Parse(File.ReadAllText(Source))!;
        json["match"]![property] = value;
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, json.ToJsonString());
            // Дробное значение в целочисленном поле может быть отклонено JSON-парсером раньше валидации.
            var error = Record.Exception(() => GameSettings.Load(path));
            Assert.True(error is ArgumentOutOfRangeException or JsonException);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("x")]
    [InlineData("y")]
    public void CoordinatesRequireBothComponents(string missing)
    {
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "config", "map.json")))!;
        var point = new JsonObject { ["x"] = 1, ["y"] = 2 };
        point.Remove(missing);
        json["obstacles"] = new JsonArray(point);
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, json.ToJsonString());
            Assert.Throws<JsonException>(() => MapSettings.Load(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void InvalidDemoSettingsAreRejected()
    {
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "config", "demo.json")))!;
        json["moveEveryTicks"] = 0;
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, json.ToJsonString());
            Assert.Throws<InvalidDataException>(() => DemoSettings.Load(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void MismatchedSpawnListsAreRejected()
    {
        var rules = GameSettings.Load(Source).Match with { TeamASpawnPoints = [new Cell(1, 1)] };
        Assert.Throws<ArgumentException>(rules.Validate);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(361)]
    public void InvalidRotationStepIsRejected(double angle)
    {
        var rules = GameSettings.Load(Source).Match with { TurnDegrees = angle };
        Assert.Throws<ArgumentOutOfRangeException>(rules.Validate);
    }
}
