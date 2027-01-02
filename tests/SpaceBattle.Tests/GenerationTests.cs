using SpaceBattle.CodeGen;
using SpaceBattle.Game;
using SpaceBattle.Game.Generated;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class GenerationTests
{
    private static string Templates => Path.Combine(AppContext.BaseDirectory, "templates");
    private static string Specification => Path.Combine(AppContext.BaseDirectory, "codegen", "actions.json");

    [Theory]
    [InlineData("actions.json")]
    [InlineData("rules.json")]
    public void MalformedJsonReportsTheSourceBeforeWriting(string name)
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var spec = Path.Combine(temp.FullName, "actions.json");
            File.Copy(Specification, spec);
            File.WriteAllText(Path.Combine(temp.FullName, name), "{");
            var output = Path.Combine(temp.FullName, "output");
            var error = Assert.Throws<InvalidDataException>(() => new CodeGenerator().Write(Templates, output, spec));
            Assert.Contains(name, error.Message);
            Assert.False(Directory.Exists(output));
        }
        finally { temp.Delete(true); }
    }

    [Fact]
    public void NullValidatorIsRejected() =>
        Assert.Throws<ArgumentNullException>(() => new CodeGenerator(null!));

    [Fact]
    public void RenamingLocalAdapterVariablePreservesServiceKeys()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var spec = Path.Combine(temp.FullName, "actions.json");
            File.Copy(Path.Combine(Path.GetDirectoryName(Specification)!, "rules.json"), Path.Combine(temp.FullName, "rules.json"));
            File.WriteAllText(spec, File.ReadAllText(Specification).Replace("movement", "drive"));
            var generator = new CodeGenerator();
            var renamed = generator.Generate(Templates, spec);
            Assert.Contains("drive.Move(ship)", renamed["Move.Adapter.g.cs"]);
            Assert.Equal(generator.Generate(Templates, Specification)["ActionCommands.g.cs"], renamed["ActionCommands.g.cs"]);
        }
        finally { temp.Delete(true); }
    }

    [Fact]
    public void DifferentPipelineCanSupplyItsOwnContract()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var spec = Path.Combine(temp.FullName, "actions.json");
            File.Copy(Specification, spec);
            File.WriteAllText(Path.Combine(temp.FullName, "rules.json"), """{"pipeline":[{"name":"Advance"}]}""");
            Assert.Throws<InvalidDataException>(() => new CodeGenerator().Generate(Templates, spec));
            var generator = new CodeGenerator(stages => Assert.Equal("Advance", Assert.Single(stages).Name));
            Assert.Contains("static tick => tick.Advance()", generator.Generate(Templates, spec)["MatchPipeline.g.cs"]);

            var customTemplates = Directory.CreateDirectory(Path.Combine(temp.FullName, "templates"));
            foreach (var path in Directory.EnumerateFiles(Templates, "*.txt"))
                File.Copy(path, Path.Combine(customTemplates.FullName, Path.GetFileName(path)));
            File.WriteAllText(Path.Combine(customTemplates.FullName, "Pipeline.txt"), "{{Steps}}");
            Assert.Equal("tick.Advance();", generator.Generate(customTemplates.FullName, spec)["MatchPipeline.g.cs"]);
        }
        finally { temp.Delete(true); }
    }

    [Fact]
    public void GeneratesThreeFilesForEachActionAndSharedMapping()
    {
        var result = new CodeGenerator().Generate(Templates, Specification);
        string[] actions = ["Move", "TurnRight", "TurnLeft", "Fire", "RequestSupply"];
        string[] types = ["Adapter", "Command", "Registration"];
        var expected = actions.SelectMany(action => types.Select(type => $"{action}.{type}.g.cs"))
            .Concat(["ActionCommands.g.cs", "PlayerActions.g.cs", "MatchPipeline.g.cs"]).Order().ToArray();
        Assert.Equal(expected, result.Keys.Order().ToArray());
        Assert.All(result.Values, content => Assert.DoesNotContain("{{", content));
        Assert.Contains("class MoveAdapter", result["Move.Adapter.g.cs"]);
        Assert.Contains("class MoveCommand", result["Move.Command.g.cs"]);
        Assert.Contains("class MoveRegistration", result["Move.Registration.g.cs"]);
    }

    [Fact]
    public void GeneratedCommandMovesTheCorrectShip()
    {
        var ship = new Ship(new(2, 3), new(4, -1));
        var other = new Ship(new(7, 8), new(1, 1));
        MoveRegistration.Create(ship).Execute();
        Assert.Equal(new Position(6, 2), ship.Position);
        Assert.Equal(new Position(7, 8), other.Position);
    }

    [Fact]
    public void GeneratedFilesAreReproducibleAndMatchCompiledCode()
    {
        var temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var generator = new CodeGenerator();
            generator.Write(Templates, temp, Specification);
            var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
            var expected = generator.Generate(Templates, Specification);
            Assert.Equal(expected.Keys.Order(), Directory.GetFiles(Path.Combine(root, "src/SpaceBattle.Game/Generated"), "*.g.cs").Select(Path.GetFileName).Order());
            foreach (var (name, content) in expected)
            {
                Assert.Equal(content, File.ReadAllText(Path.Combine(temp, name)));
                Assert.Equal(content, File.ReadAllText(Path.Combine(root, "src/SpaceBattle.Game/Generated", name)));
            }
        }
        finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
    }

    [Fact]
    public void MissingTemplateFailsBeforeWritingOutput()
    {
        var temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var output = Path.Combine(temp, "out");
        Directory.CreateDirectory(temp);
        try
        {
            Assert.Throws<FileNotFoundException>(() => new CodeGenerator().Write(temp, output, Specification));
            Assert.False(Directory.Exists(output));
        }
        finally { Directory.Delete(temp, true); }
    }

    [Fact]
    public void UnknownPlaceholderFailsBeforeWritingOutput()
    {
        var temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var output = Path.Combine(temp, "out");
        Directory.CreateDirectory(temp);
        try
        {
            foreach (var name in new[] { "Adapter", "Command", "Registration", "Effect", "Enum", "Mapping", "Pipeline" })
                File.Copy(Path.Combine(Templates, name + ".txt"), Path.Combine(temp, name + ".txt"));
            File.AppendAllText(Path.Combine(temp, "Command.txt"), "{{Unknown}}");
            Assert.Throws<InvalidDataException>(() => new CodeGenerator().Write(temp, output, Specification));
            Assert.False(Directory.Exists(output));
        }
        finally { Directory.Delete(temp, true); }
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void EmptyPathsAreRejected(string path)
    {
        Assert.Throws<ArgumentException>(() => new CodeGenerator().Generate(path, Specification));
        Assert.Throws<ArgumentException>(() => new CodeGenerator().Write(Templates, path, Specification));
    }
}
