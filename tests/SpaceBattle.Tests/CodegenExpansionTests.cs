using System.Text.Json;
using SpaceBattle.CodeGen;
using SpaceBattle.Configuration;
using SpaceBattle.Game;
using SpaceBattle.Game.Generated;
using SpaceBattle.Game.Match;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class CodegenExpansionTests
{
    private static string Templates => Path.Combine(AppContext.BaseDirectory, "templates");
    private static string Specification => Path.Combine(AppContext.BaseDirectory, "codegen", "actions.json");
    private static string Config => Path.Combine(AppContext.BaseDirectory, "config", "match.json");

    private sealed class FakeTurn : ITurnRight
    {
        public int Calls { get; private set; }
        public void TurnRight() => Calls++;
    }

    [Fact]
    public void GeneratedTurnIsUsableThroughSharedCommandContract()
    {
        var turn = new FakeTurn();
        ICommand action = TurnRightRegistration.Create(turn);
        action.Execute();
        Assert.Equal(1, turn.Calls);
    }

    [Fact]
    public void GeneratedMoveAndTurnWorkInsideAnActualMatch()
    {
        var rules = GameSettings.Load(Config).Match with { TeamSize = 1, Width = 7, Height = 5, TeamASpawnPoints = null, TeamBSpawnPoints = null, MeteorInterval = 1000 };
        var game = new BattleMatch(["A"], ["B"], rules, _ => new Cell(3, 0));
        game.Submit("A", PlayerAction.TurnRight); game.Tick();
        game.Submit("A", PlayerAction.Move); game.Tick();
        var ship = game.Players.Single(s => s.Player == "A");
        Assert.Equal(90, ship.HeadingDegrees);
        Assert.Equal(new Cell(1, 3), ship.Position);
    }

    [Fact]
    public void AnotherActionCanBeGeneratedWithoutChangingGenerator()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var spec = Path.Combine(dir, "actions.json");
            File.WriteAllText(spec, "{\"actions\":[{\"name\":\"Fire\",\"role\":\"IFire\",\"method\":\"Fire\"}]}");
            var result = new CodeGenerator().Generate(Templates, spec);
            Assert.Equal(3, result.Count);
            Assert.Contains("class FireCommand", result["Fire.Command.g.cs"]);
            Assert.Contains("IFire", result["Fire.Adapter.g.cs"]);
            Assert.Contains("FireRegistration", result["Fire.Registration.g.cs"]);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("{\"actions\":[]}")]
    [InlineData("{\"actions\":[{\"name\":\"Move\",\"role\":\"IMovable\",\"method\":\"Move\"},{\"name\":\"move\",\"role\":\"IMovable\",\"method\":\"Move\"}]}")]
    [InlineData("{\"actions\":[{\"name\":\"../Evil\",\"role\":\"IMovable\",\"method\":\"Move\"}]}")]
    [InlineData("{\"actions\":[{\"name\":\"class\",\"role\":\"IMovable\",\"method\":\"Move\"}]}")]
    public void InvalidSpecificationIsRejectedBeforeFilesAreWritten(string json)
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var spec = Path.Combine(dir, "actions.json"); File.WriteAllText(spec, json);
            var output = Path.Combine(dir, "out");
            Assert.Throws<InvalidDataException>(() => new CodeGenerator().Write(Templates, output, spec));
            Assert.False(Directory.Exists(output));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void MissingFieldInSpecificationIsRejected()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{\"actions\":[{\"name\":\"Move\",\"role\":\"IMovable\"}]}");
            Assert.Throws<JsonException>(() => new CodeGenerator().Generate(Templates, path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void StaleGeneratedOutputIsReportedInsteadOfSilentlyCompiled()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var stale = Path.Combine(dir, "Old.Command.g.cs");
            File.WriteAllText(stale, "// old");
            Assert.Throws<InvalidDataException>(() => new CodeGenerator().Write(Templates, dir, Specification));
            Assert.Equal("// old", File.ReadAllText(stale));
            Assert.Single(Directory.EnumerateFiles(dir));
        }
        finally { Directory.Delete(dir, true); }
    }
}
