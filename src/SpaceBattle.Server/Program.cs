using System.Text.Json;
using SpaceBattle.Configuration;
using SpaceBattle.Server;

var app = await ServerHost.Build(args);
await app.RunAsync();

namespace SpaceBattle.Server
{
    public static class ServerHost
    {
        public static async Task<WebApplication> Build(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            var config = builder.Configuration["configDir"] ?? Path.Combine(AppContext.BaseDirectory, "config");
            var options = SettingsFile.Read<ServerOptions>(Path.Combine(config, "server.json"));
            if (builder.Configuration["dataDir"] is { } path)
                options = options with { DataDirectory = path };
            var lobbyPath = Path.Combine(config, "lobby.json");
            if (File.Exists(lobbyPath))
                options = options with { TeamSizes = SettingsFile.Read<LobbyOptions>(lobbyPath).TeamSizes };
            var rules = SettingsFile.BuiltIn<GameSettings>("match.json").Match;
            var map = SettingsFile.BuiltIn<MapSettings>("map.json");
            builder.Services.AddSingleton(options);
            var lease = await StorageLease.Acquire(options.DataDirectory,
                builder.Configuration.GetValue<int>("standbyRetryMs"), CancellationToken.None);
            builder.Services.AddSingleton(_ => lease);
            builder.Services.AddSingleton(new Settings(rules, map.Obstacles, map.Id));
            builder.Services.AddSingleton<IUserRepository>(_ => new JsonUsers(options.DataDirectory, options.RecentResults));
            builder.Services.AddSingleton<ICheckpoints>(_ => new JsonCheckpoints(options.DataDirectory));
            builder.Services.AddSingleton<MatchServer>();
            var app = builder.Build();
            MatchServer server;
            try
            {
                app.Services.GetRequiredService<StorageLease>();
                server = app.Services.GetRequiredService<MatchServer>();
                await server.Restore();
            }
            catch { await app.DisposeAsync(); throw; }
            app.UseWebSockets();
            app.MapPost("/register", async (HttpContext http) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                string? name;
                try { name = await RegisterName(http); }
                catch (Exception ex) when (ex is JsonException or InvalidDataException)
                {
                    return Results.BadRequest(new Failure("invalid-name"));
                }
                try { return Results.Ok(new { token = await server.Register(name) }); }
                catch (ArgumentException) { return Results.BadRequest(new Failure("invalid-name")); }
                catch (QueueUnavailableException) { return Results.StatusCode(503); }
            });
            app.MapGet("/play", (HttpContext http) => SocketApi.Handle(http, server, options, app.Lifetime.ApplicationStopping));
            return app;
        }

        // Имя необязательно: его можно передать в запросе или телом JSON при регистрации.
        private static async Task<string?> RegisterName(HttpContext http)
        {
            if (http.Request.Query["name"] is { Count: > 0 } query) return query.ToString();
            using var reader = new StreamReader(http.Request.Body);
            var body = await reader.ReadToEndAsync();
            if (string.IsNullOrWhiteSpace(body)) return null;
            using var json = JsonDocument.Parse(body);
            return json.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
                    ? name.GetString() : throw new InvalidDataException("Invalid register request");
        }
    }
}
