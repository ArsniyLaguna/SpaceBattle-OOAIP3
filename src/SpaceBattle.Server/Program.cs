using SpaceBattle.Configuration;
using SpaceBattle.Server;

await using var app = await ServerHost.Build(args);
await app.RunAsync();

namespace SpaceBattle.Server
{
    public static class ServerHost
    {
        public static async Task<WebApplication> Build(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            var config = builder.Configuration["configDir"] ?? Path.Combine(Directory.GetCurrentDirectory(), "config");
            var options = SettingsFile.Read<ServerOptions>(Path.Combine(config, "server.json"));
            var rules = GameSettings.Load(Path.Combine(config, "match.json")).Match;
            var map = MapSettings.Load(Path.Combine(config, "map.json"));
            builder.Services.AddSingleton(options);
            builder.Services.AddSingleton(new Settings(rules, map.Obstacles));
            builder.Services.AddSingleton<IUserRepository>(_ => new JsonUsers(options.DataDirectory));
            builder.Services.AddSingleton<ICheckpoints>(_ => new JsonCheckpoints(options.DataDirectory));
            builder.Services.AddSingleton<MatchServer>();
            var app = builder.Build();
            var server = app.Services.GetRequiredService<MatchServer>();
            try { await server.Restore(); }
            catch { await app.DisposeAsync(); throw; }
            app.UseWebSockets();
            app.MapPost("/register", async (HttpContext http) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                try { return Results.Ok(new { token = await server.Register() }); }
                catch (QueueUnavailableException) { return Results.StatusCode(503); }
            });
            app.MapGet("/play", (HttpContext http) => SocketApi.Handle(http, server));
            return app;
        }
    }
}
