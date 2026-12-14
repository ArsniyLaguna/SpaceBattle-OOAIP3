using System.Text.Json.Nodes;
using SpaceBattle.Demo;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class DemoCliTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory();
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private string Config => Path.Combine(_dir.FullName, "config.json");
    private int Run(params string[] args) => DemoCli.Run(args, _output, _error);

    public DemoCliTests() => File.Copy(Path.Combine(AppContext.BaseDirectory, "config", "match.json"), Config);
    public void Dispose() => _dir.Delete(true);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SettingsAreProtectedBeforeKickoff(bool explicitPath)
    {
        var data = JsonNode.Parse(File.ReadAllText(Config))!;
        data["demo"]!["resultFile"] = Config;
        var source = data.ToJsonString();
        File.WriteAllText(Config, source);
        var code = explicitPath ? Run(Config, Path.Combine(_dir.FullName, ".", "config.json")) : Run(Config);
        Assert.NotEqual(0, code);
        Assert.Contains("должны различаться", _error.ToString());
        Assert.Empty(_output.ToString());
        Assert.Equal(source, File.ReadAllText(Config));
    }

    [Fact]
    public void AliasCannotReplaceTheSource()
    {
        if (OperatingSystem.IsWindows()) return;
        var alias = Path.Combine(_dir.FullName, "alias.json");
        File.CreateSymbolicLink(alias, Config);
        Assert.NotEqual(0, Run(alias, Config));
        Assert.NotEqual(0, Run(Config, alias));
        Assert.Empty(_output.ToString());
    }

    [Fact]
    public void NestedOutputIsCreatedAndCanBeReplaced()
    {
        var path = Path.Combine(_dir.FullName, "new", "result.json");
        Assert.Equal(0, Run(Config, path));
        var json = File.ReadAllText(path);
        Assert.Equal(10, JsonNode.Parse(json)!["Players"]!.AsArray().Count);
        Assert.Equal(0, Run(Config, path));
        Assert.Equal(json, File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp"));
    }

    [Fact]
    public void InvalidRequestsFailCleanlyBeforeKickoff()
    {
        Assert.NotEqual(0, Run(Config, "one", "extra"));
        Assert.NotEqual(0, Run(Config + ".missing"));
        Assert.NotEqual(0, Run(Config, _dir.FullName));
        var data = JsonNode.Parse(File.ReadAllText(Config))!;
        data["match"]!["duration"] = 0;
        File.WriteAllText(Config, data.ToJsonString());
        Assert.NotEqual(0, Run(Config));
        Assert.Contains("Duration", _error.ToString());
        File.WriteAllText(Config, "{");
        Assert.NotEqual(0, Run(Config));
        Assert.DoesNotContain("Unhandled", _error.ToString());
        Assert.Empty(_output.ToString());
    }
}
