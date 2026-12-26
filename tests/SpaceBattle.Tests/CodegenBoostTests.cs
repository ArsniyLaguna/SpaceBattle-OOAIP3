using System.Diagnostics;
using System.Text.Json.Nodes;
using SpaceBattle.CodeGen;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class CodegenBoostTests
{
    [Fact]
    public async Task BoostFromSpecificationBuildsAndRunsThroughBattleMatch()
    {
        var assets = AppContext.BaseDirectory;
        var fixture = Path.Combine(assets, "codegen-fixture");
        var workspace = Directory.CreateTempSubdirectory("spacebattle-boost-");
        try
        {
            foreach (var source in Directory.EnumerateFiles(fixture, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(workspace.FullName, Path.GetRelativePath(fixture, source));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(source, target);
            }

            var config = workspace.CreateSubdirectory("config");
            foreach (var name in new[] { "map.json", "match.json" })
                File.Copy(Path.Combine(assets, "config", name), Path.Combine(config.FullName, name));

            // Сборка с другим типом входного объекта обнаруживает зависимость генератора от MatchShip.
            foreach (var file in Directory.EnumerateFiles(Path.Combine(workspace.FullName, "src"), "*.cs", SearchOption.AllDirectories))
                File.WriteAllText(file, File.ReadAllText(file).Replace("MatchShip", "TestVehicle"));
            var spec = JsonNode.Parse(File.ReadAllText(Path.Combine(assets, "codegen", "actions.json"))
                .Replace("MatchShip", "TestVehicle"))!;
            var actions = spec["actions"]!.AsArray();
            var boost = actions.Single(action => action!["name"]!.GetValue<string>() == "Move")!.DeepClone();
            boost["name"] = "Boost";
            boost["code"] = 7;
            var effects = boost["effects"]!.AsArray();
            effects.Add(effects[0]!.DeepClone());
            actions.Add(boost);

            var specDirectory = workspace.CreateSubdirectory("codegen");
            var specPath = Path.Combine(specDirectory.FullName, "actions.json");
            File.WriteAllText(specPath, spec.ToJsonString());
            File.Copy(Path.Combine(assets, "codegen", "rules.json"), Path.Combine(specDirectory.FullName, "rules.json"));

            var generated = Path.Combine(workspace.FullName, "src", "SpaceBattle.Game", "Generated");
            new CodeGenerator().Write(Path.Combine(assets, "templates"), generated, specPath);

            // These projects have no package dependencies, so the isolated build needs only the local SDK.
            File.WriteAllText(Path.Combine(workspace.FullName, "NuGet.Config"),
                """<configuration><packageSources><clear /></packageSources></configuration>""");
            var runner = workspace.CreateSubdirectory("runner");
            var runnerProject = Path.Combine(runner.FullName, "Runner.csproj");
            File.WriteAllText(runnerProject, """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                  </PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="../src/SpaceBattle.Configuration/SpaceBattle.Configuration.csproj" />
                  </ItemGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(runner.FullName, "Program.cs"), """
                using SpaceBattle.Configuration;
                using SpaceBattle.Game.Match;

                var rules = GameSettings.Load("config/match.json").Match with { TeamSize = 1 };
                var match = new BattleMatch(["A"], ["B"], rules, _ => new Cell(10, 0));
                var before = match.Players.Single(player => player.Player == "A");
                match.Submit("A", PlayerAction.Boost);
                var events = match.Tick();
                var after = match.Players.Single(player => player.Player == "A");
                if ((int)PlayerAction.Boost != 7 || match.Elapsed != 1 ||
                    before.Position != new Cell(1, 5) || after.Position != new Cell(3, 5) ||
                    before.Fuel != 50 || after.Fuel != 46 ||
                    !events.Select(gameEvent => gameEvent.Kind).SequenceEqual(["move", "move"]))
                {
                    throw new InvalidOperationException(
                        $"Unexpected Boost result: tick={match.Elapsed}, position={before.Position} -> {after.Position}, " +
                        $"fuel={before.Fuel} -> {after.Fuel}, events={string.Join(", ", events.Select(gameEvent => gameEvent.Kind))}.");
                }
                """);

            await BuildAndRunAsync(workspace.FullName, runnerProject);
        }
        finally
        {
            workspace.Delete(recursive: true);
        }
    }

    private static async Task BuildAndRunAsync(string workspace, string project)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = workspace,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in new[] { "run", "--project", Path.GetRelativePath(workspace, project), "--disable-build-servers" })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Failed to start the .NET SDK.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException($"Boost build exceeded two minutes.\n{await output}\n{await error}");
        }

        Assert.True(process.ExitCode == 0, $"Boost build or run failed ({process.ExitCode}).\n{await output}\n{await error}");
    }
}
