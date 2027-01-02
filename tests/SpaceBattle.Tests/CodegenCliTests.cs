using System.Diagnostics;
using SpaceBattle.CodeGen;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class CodegenCliTests
{
    private static (int ExitCode, string Output, string Error) Run(params string[] args)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(typeof(CodeGenerator).Assembly.Location);
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Не удалось запустить генератор.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("Генератор не завершился за 30 секунд.");
        }
        return (process.ExitCode, stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
    }

    [Fact]
    public void CliCreatesGeneratedFilesFromTemplatesAndSpecification()
    {
        var root = AppContext.BaseDirectory;
        var output = Path.Combine(Path.GetTempPath(), "spacebattle-cli-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = Run(Path.Combine(root, "templates"), output, Path.Combine(root, "codegen", "actions.json"));
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(18, Directory.GetFiles(output, "*.g.cs").Length);
            Assert.True(File.Exists(Path.Combine(output, "Move.Command.g.cs")));
            Assert.True(File.Exists(Path.Combine(output, "TurnRight.Command.g.cs")));
        }
        finally { if (Directory.Exists(output)) Directory.Delete(output, true); }
    }

    [Fact]
    public void DirectoryInPlaceOfLastFileRejectsGenerationBeforeWriting()
    {
        var root = AppContext.BaseDirectory;
        var output = Directory.CreateTempSubdirectory();
        try
        {
            output.CreateSubdirectory("MatchPipeline.g.cs");
            var result = Run(Path.Combine(root, "templates"), output.FullName, Path.Combine(root, "codegen", "actions.json"));
            Assert.Equal(1, result.ExitCode);
            Assert.Empty(output.GetFiles());
        }
        finally { output.Delete(true); }
    }

    [Fact]
    public void CliReportsMissingArguments()
    {
        var result = Run();
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("Использование", result.Error);
    }
}
