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
            builder.Services.AddSingleton(new Settings(rules, map.Obstacles));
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
                try { return Results.Ok(new { token = await server.Register() }); }
                catch (QueueUnavailableException) { return Results.StatusCode(503); }
            });
            app.MapGet("/play", (HttpContext http) => SocketApi.Handle(http, server, options, app.Lifetime.ApplicationStopping));
            return app;
        }
    }
}
