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
            options = options with { DataDirectory = builder.Configuration["dataDir"] ?? options.DataDirectory };
            var lobbyPath = Path.Combine(config, "lobby.json");
            options = OptionalFile.Read(lobbyPath, SettingsFile.Read<LobbyOptions>,
                lobby => options with { TeamSizes = lobby.TeamSizes }, () => options);
            var rules = SettingsFile.BuiltIn<GameSettings>("match.json").Match;
            var map = SettingsFile.BuiltIn<MapSettings>("map.json");
            builder.WebHost.ConfigureKestrel(server => server.Limits.MaxRequestBodySize = options.MessageBytes);
            builder.Services.AddSingleton(options);
            var lease = await StorageLease.Acquire(options.DataDirectory,
                builder.Configuration.GetValue<int>("standbyRetryMs"), CancellationToken.None);
            builder.Services.AddSingleton(_ => lease);
            builder.Services.AddSingleton(new Settings(rules, map.Obstacles, map.Id));
            builder.Services.AddSingleton<IUserRepository>(_ => new JsonUsers(options.DataDirectory));
            builder.Services.AddSingleton<ICheckpoints>(sp => new JsonCheckpoints(options.DataDirectory, sp.GetRequiredService<ILogger<JsonCheckpoints>>()));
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
            app.UseDefaultFiles();
            app.UseStaticFiles();
            app.UseWebSockets();
            app.MapGet("/settings", () => RoomDsl.Menu(rules, options));
            app.MapGet("/browser", (HttpContext http) => SocketApi.Browser(http, server, options, app.Lifetime.ApplicationStopping));
            app.MapPost("/register", async (HttpContext http) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                string? name;
                try { name = await RegisterName(http); }
                catch (JsonException) { return Results.BadRequest(new Failure("invalid-name")); }

                try { return Results.Ok(new { token = await server.Register(name) }); }
                catch (ArgumentException) { return Results.BadRequest(new Failure("invalid-name")); }
                catch (QueueUnavailableException) { return Results.StatusCode(503); }
                catch (Exception error) when (StorageError.IsTransient(error))
                {
                    app.Logger.LogWarning(error, "Registration storage unavailable");
                    return Results.Json(new Failure("storage-unavailable"), statusCode: 503);
                }
            });
            app.MapGet("/play", (HttpContext http) => SocketApi.Handle(http, server, options, app.Lifetime.ApplicationStopping));
            return app;
        }

        // Имя необязательно: его можно передать в запросе или телом JSON при регистрации.
        private static async Task<string?> RegisterName(HttpContext http)
        {
            using var reader = new StreamReader(http.Request.Body);
            var body = await reader.ReadToEndAsync();
            if (http.Request.Query["name"] is { Count: > 0 } query) return query.ToString();
            if (string.IsNullOrWhiteSpace(body)) return null;
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String)
                throw new JsonException("Invalid register request");
            try { return name.GetString(); }
            catch (InvalidOperationException error) { throw new JsonException("Invalid Unicode name", error); }
        }
    }
}
