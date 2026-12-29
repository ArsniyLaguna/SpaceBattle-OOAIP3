using SpaceBattle.Configuration;

namespace SpaceBattle.Server;

internal static class RoomModes
{
    internal static IReadOnlyDictionary<int, Settings> Validate(ServerOptions options, Settings defaults)
    {
        Guard.Data(options is
        {
            QueueCapacity: > 0, TickMilliseconds: > 0, TicksPerSecond: > 0, InitialRating: >= 0, RatingStep: >= 0,
            ReconnectSeconds: >= 0 and <= 300, IdleSeconds: > 0 and <= 86400,
            MessageBytes: >= 128 and <= 1048576, RecentResults: null or (>= 1 and <= 100),
            TeamSizes.Length: > 0
        }, "Invalid server configuration");
        Guard.Data(string.Equals(options.MapId, defaults.MapId, StringComparison.Ordinal), "Unknown map");

        var modes = new Dictionary<int, Settings>();
        var obstacles = Array.AsReadOnly(defaults.Obstacles.ToArray());
        var capacity = MapSettings.MaxTeamSize(defaults.Rules.Height);
        foreach (var size in options.TeamSizes)
        {
            Guard.Data(size > 0 && size <= capacity && !modes.ContainsKey(size), "Invalid team size");
            var rules = defaults.Rules with { TicksPerSecond = options.TicksPerSecond, TeamSize = size, TeamASpawnPoints = null, TeamBSpawnPoints = null };
            var settings = new Settings(rules, obstacles, defaults.MapId);
            // Проверяем именно тот путь создания карты и точек, который используется в настоящей игре.
            var players = Enumerable.Range(0, 2 * size).Select(index => $"slot-{index}").ToArray();
            _ = GameSession.CreateMatch(new(Guid.Empty, settings, players, 0));
            modes.Add(size, settings);
        }
        return modes;
    }
}
