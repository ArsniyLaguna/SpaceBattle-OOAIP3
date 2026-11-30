using SpaceBattle.CodeGen;
using SpaceBattle.Game;
using SpaceBattle.Game.Generated;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class GenerationTests
{
    private static string Templates => Path.Combine(AppContext.BaseDirectory, "templates");

    [Fact]
    public void GeneratesThreeDifferentFilesWithoutPlaceholders()
    {
        var result = new CodeGenerator().Generate(Templates);
        Assert.Equal(new[] { "Adapter.g.cs", "Command.g.cs", "Registration.g.cs" }, result.Keys.Order().ToArray());
        Assert.All(result.Values, content => Assert.DoesNotContain("{{", content));
        Assert.Contains("class MoveAdapter", result["Adapter.g.cs"]);
        Assert.Contains("class MoveCommand", result["Command.g.cs"]);
        Assert.Contains("class MoveRegistration", result["Registration.g.cs"]);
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
            generator.Write(Templates, temp);
            var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
            foreach (var (name, content) in generator.Generate(Templates))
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
            Assert.Throws<FileNotFoundException>(() => new CodeGenerator().Write(temp, output));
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
            foreach (var name in new[] { "Adapter", "Command", "Registration" })
                File.Copy(Path.Combine(Templates, name + ".txt"), Path.Combine(temp, name + ".txt"));
            File.AppendAllText(Path.Combine(temp, "Command.txt"), "{{Unknown}}");
            Assert.Throws<InvalidDataException>(() => new CodeGenerator().Write(temp, output));
            Assert.False(Directory.Exists(output));
        }
        finally { Directory.Delete(temp, true); }
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void EmptyPathsAreRejected(string path)
    {
        Assert.Throws<ArgumentException>(() => new CodeGenerator().Generate(path));
        Assert.Throws<ArgumentException>(() => new CodeGenerator().Write(Templates, path));
    }
}
