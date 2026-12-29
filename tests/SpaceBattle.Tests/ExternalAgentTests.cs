using System.Text.Json;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class ExternalAgentTests
{
    [Theory]
    [InlineData(120, 186)]
    [InlineData(600, 690)]
    [InlineData(1200, 1320)]
    public void TimeoutIncludesMatchAndFinalChecks(int duration, int expected) =>
        Assert.Equal(TimeSpan.FromSeconds(expected), NetworkMatch.MatchTimeout(duration));

    [Theory]
    [InlineData(4, null, 50, 1)]
    [InlineData(60, 6, 200, 5)]
    public async Task ExternalClientsFinishMatchReceiveRatingAndReturnToRooms(
        int clients, int? seconds, int tickMs, int frequency)
    {
        var dir = Directory.CreateTempSubdirectory("spacebattle-agent-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "server.json"), JsonSerializer.Serialize(
                new ServerOptions(256, tickMs, [2, 5], 1000, 15, dir.FullName, TicksPerSecond: frequency)));
            await using var app = await ServerHost.Build(["--configDir", dir.FullName, "--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"]);
            await app.StartAsync();
            var report = await NetworkMatch.Run(new Uri(app.Urls.Single()), clients, seconds);
            Assert.Equal(clients, report.Finished);
            Assert.Equal(clients, report.ResultsRechecked);
            Assert.Equal(clients, report.Controlled);
            Assert.True(report.Turns >= clients);
            Assert.Equal(clients * (seconds ?? 120) * frequency, report.Slots);
            Assert.True(report.MinAccepted > 0);
            Assert.True(report.Accepted >= 20);
            Assert.True(report.Receipts >= 20);
            await app.StopAsync();
        }
        finally { dir.Delete(true); }
    }
    [Fact]
    public async Task JsonProcessKeepsIdentityWithoutPrintingToken()
    {
        var dir = Directory.CreateTempSubdirectory("spacebattle-json-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "server.json"), JsonSerializer.Serialize(
                new ServerOptions(64, 1000, [2], 1000, 15, dir.FullName)));
            await using var app = await ServerHost.Build(["--configDir", dir.FullName, "--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"]);
            await app.StartAsync();
            var tokenFile = Path.Combine(dir.FullName, "pilot.token");
            async Task<string[]> RunClient()
            {
                var start = new System.Diagnostics.ProcessStartInfo("dotnet")
                { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
                start.ArgumentList.Add(typeof(SpaceBattle.Client.AgentConnection).Assembly.Location);
                start.ArgumentList.Add(app.Urls.Single());
                start.ArgumentList.Add("--json");
                start.ArgumentList.Add("--token-file");
                start.ArgumentList.Add(tokenFile);
                start.Environment.Remove("SPACEBATTLE_TOKEN");
                using var process = System.Diagnostics.Process.Start(start)!;
                var output = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();
                try
                {
                    await process.StandardInput.WriteLineAsync("not json");
                    await process.StandardInput.WriteLineAsync("{\"op\":\"me\"}");
                    process.StandardInput.Close();
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
                    Assert.Equal(0, process.ExitCode);
                    Assert.DoesNotContain(await File.ReadAllTextAsync(tokenFile), (await output) + (await errors));
                    return (await output).Split('\n', StringSplitOptions.RemoveEmptyEntries);
                }
                finally { if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); } }
            }
            var first = await RunClient();
            var second = await RunClient();
            Assert.Equal(2, first.Length);
            Assert.Equal("invalid-json", JsonSerializer.Deserialize<JsonElement>(first[0]).GetProperty("error").GetString());
            var one = JsonSerializer.Deserialize<JsonElement>(first[1]).GetProperty("profile").GetProperty("id").GetString();
            var two = JsonSerializer.Deserialize<JsonElement>(second[1]).GetProperty("profile").GetProperty("id").GetString();
            Assert.Equal(one, two);
            if (!OperatingSystem.IsWindows())
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(tokenFile));
            await app.StopAsync();
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvalidFrameClosesOnlyItsConnection(bool binary)
    {
        var dir = Directory.CreateTempSubdirectory("spacebattle-frame-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "server.json"), JsonSerializer.Serialize(
                new ServerOptions(64, 1000, [2], 1000, 15, dir.FullName)));
            await using var app = await ServerHost.Build(["--configDir", dir.FullName, "--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"]);
            await app.StartAsync();
            var endpoint = new Uri(app.Urls.Single());
            using var healthy = new SpaceBattle.Client.AgentConnection();
            await healthy.Connect(endpoint, await SpaceBattle.Client.AgentConnection.Register(endpoint, "Здоровый"));
            var token = await SpaceBattle.Client.AgentConnection.Register(endpoint, "Проверка");
            using var socket = new System.Net.WebSockets.ClientWebSocket();
            socket.Options.Proxy = null;
            socket.Options.SetRequestHeader("Authorization", "Bearer " + token);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await socket.ConnectAsync(new UriBuilder(endpoint) { Scheme = "ws", Path = "/play" }.Uri, deadline.Token);
            await socket.SendAsync(new byte[binary ? 1 : 4097].AsMemory(), binary
                ? System.Net.WebSockets.WebSocketMessageType.Binary : System.Net.WebSockets.WebSocketMessageType.Text, true, deadline.Token);
            try
            {
                var frame = await socket.ReceiveAsync(new byte[4096].AsMemory(), deadline.Token);
                Assert.Equal(System.Net.WebSockets.WebSocketMessageType.Close, frame.MessageType);
            }
            catch (System.Net.WebSockets.WebSocketException) { /* Сервер закрыл некорректный транспорт. */ }
            var me = await healthy.Call(new { op = "me" });
            Assert.Equal("Здоровый", me.GetProperty("profile").GetProperty("name").GetString());
            await app.StopAsync();
        }
        finally { dir.Delete(true); }
    }

}
