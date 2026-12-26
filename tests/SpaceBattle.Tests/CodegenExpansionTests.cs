using System.Text.Json.Nodes;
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
    public void WhitespaceBetweenAdapterParameterTypeAndNameDoesNotChangeItsSource()
    {
        var root = JsonNode.Parse(File.ReadAllText(Specification))!;
        root["actions"]![0]!["adapterParams"] = "MovementService movement, MatchShip\t ship";
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var spec = Path.Combine(dir, "actions.json");
            File.Copy(Path.Combine(Path.GetDirectoryName(Specification)!, "rules.json"), Path.Combine(dir, "rules.json"));
            File.WriteAllText(spec, root.ToJsonString());
            var result = new CodeGenerator().Generate(Templates, spec);
            Assert.Contains("MoveRegistration.Create(scope.Resolve<MovementService>(nameof(MovementService)), InputArgument(args))", result["ActionCommands.g.cs"]);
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
            Assert.Throws<InvalidDataException>(() => new CodeGenerator().Generate(Templates, path));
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

    [Theory]
    [InlineData("keyword")]
    [InlineData("duplicate-name")]
    [InlineData("duplicate-code")]
    [InlineData("unknown-field")]
    [InlineData("unknown-argument")]
    [InlineData("unknown-receiver")]
    [InlineData("missing-effects")]
    [InlineData("missing-ship")]
    [InlineData("wrong-ship-type")]
    [InlineData("duplicate-ship")]
    public void InvalidRealActionDescriptionsAreRejectedBeforeWriting(string mutation)
    {
        var root = JsonNode.Parse(File.ReadAllText(Specification))!;
        var actions = root["actions"]!.AsArray();
        switch (mutation)
        {
            case "keyword": actions[0]!["name"] = "class"; break;
            case "duplicate-name": actions[1]!["name"] = "move"; break;
            case "duplicate-code": actions[1]!["code"] = actions[0]!["code"]!.GetValue<int>(); break;
            case "unknown-field": actions[0]!["metod"] = "Move"; break;
            case "unknown-argument": actions[0]!["effects"]![0]!["args"]![0] = "unknown"; break;
            case "unknown-receiver": actions[0]!["effects"]![0]!["receiver"] = "missing"; break;
            case "missing-effects": actions[0]!["effects"] = new JsonArray(); break;
            case "missing-ship": actions[0]!["adapterParams"] = "MovementService movement"; break;
            case "wrong-ship-type": actions[0]!["adapterParams"] = "MatchWorld ship, MovementService movement"; break;
            case "duplicate-ship": actions[0]!["adapterParams"] = "MatchShip ship, MatchWorld ship"; break;
            default: throw new ArgumentOutOfRangeException(nameof(mutation));
        }
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var spec = Path.Combine(dir, "actions.json");
            var output = Path.Combine(dir, "out");
            File.WriteAllText(spec, root.ToJsonString());
            Assert.Throws<InvalidDataException>(() => new CodeGenerator().Write(Templates, output, spec));
            Assert.False(Directory.Exists(output));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ExistingActionCodesRemainStable()
    {
        Assert.Equal(0, (int)PlayerAction.Move);
        Assert.Equal(1, (int)PlayerAction.TurnRight);
        Assert.Equal(2, (int)PlayerAction.Fire);
        Assert.Equal(3, (int)PlayerAction.RequestSupply);
        Assert.Equal(4, (int)PlayerAction.TurnLeft);
    }

    [Theory]
    [InlineData("missing-clock")]
    [InlineData("missing-result")]
    [InlineData("wrong-order")]
    [InlineData("wrong-condition")]
    [InlineData("duplicate-stage")]
    public void BrokenMandatoryMatchPipelineIsRejectedBeforeWriting(string mutation)
    {
        var root = JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Specification)!, "rules.json")))!;
        var stages = root["pipeline"]!.AsArray();
        switch (mutation)
        {
            case "missing-clock": stages.RemoveAt(2); break;
            case "missing-result": stages.RemoveAt(5); break;
            case "wrong-order":
                var first = stages[0]!.DeepClone();
                stages.RemoveAt(0);
                stages.Insert(2, first);
                break;
            case "wrong-condition": stages[5]!["when"] = "tick.Elapsed > tick.Rules.Duration"; break;
            case "duplicate-stage": stages.Add(stages[0]!.DeepClone()); break;
            default: throw new ArgumentOutOfRangeException(nameof(mutation));
        }
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var spec = Path.Combine(dir, "actions.json");
            File.Copy(Specification, spec);
            File.WriteAllText(Path.Combine(dir, "rules.json"), root.ToJsonString());
            var output = Path.Combine(dir, "out");
            Assert.Throws<InvalidDataException>(() => new CodeGenerator().Write(Templates, output, spec));
            Assert.False(Directory.Exists(output));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void GeneratedActionsAcrossTicksDoNotAffectAnotherMatch()
    {
        var rules = GameSettings.Load(Config).Match with
        {
            TeamSize = 1, MeteorInterval = 1000,
            TeamASpawnPoints = null, TeamBSpawnPoints = null
        };
        var first = new BattleMatch(["A"], ["B"], rules, _ => new Cell(10, 0));
        var second = new BattleMatch(["A"], ["B"], rules, _ => new Cell(10, 0));
        var events = new List<GameEvent>();
        foreach (var action in new[] { PlayerAction.TurnRight, PlayerAction.TurnLeft, PlayerAction.Move, PlayerAction.Fire, PlayerAction.RequestSupply })
        {
            first.Submit("A", action);
            events.AddRange(first.Tick());
        }
        var moved = first.Players.Single(p => p.Player == "A");
        var untouched = second.Players.Single(p => p.Player == "A");
        Assert.Equal(0, moved.HeadingDegrees);
        Assert.Equal(new Cell(2, 5), moved.Position);
        Assert.Equal(48, moved.Fuel);
        Assert.Equal(4, moved.Ammo);
        Assert.Equal(10, moved.DeliveryAt);
        Assert.Equal(new[] { "turn", "turn", "move", "fire", "supply-requested" }, events.Select(e => e.Kind));
        Assert.Equal(new Cell(1, 5), untouched.Position);
        Assert.Equal(50, untouched.Fuel);
        Assert.Equal(5, untouched.Ammo);
        Assert.Null(untouched.DeliveryAt);
        Assert.Equal(0, second.Elapsed);
    }
}
