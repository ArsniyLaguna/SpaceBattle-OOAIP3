namespace SpaceBattle.Server;

internal static class RoomModes
{
    internal static IReadOnlyDictionary<int, Settings> Validate(ServerOptions options, Settings defaults)
    {
        if (options.QueueCapacity <= 0 || options.TickMilliseconds <= 0 || options.InitialRating < 0 ||
            options.ReconnectSeconds is < 0 or > 300 || options.RatingStep < 0 || options.IdleSeconds is <= 0 or > 86400 ||
            options.MessageBytes is < 128 or > 1048576 || options.RecentResults is < 1 or > 100 || options.TeamSizes is not { Length: > 0 })
            throw new InvalidDataException("Invalid server configuration");

        var modes = new Dictionary<int, Settings>();
        var obstacles = Array.AsReadOnly(defaults.Obstacles.ToArray());
        foreach (var size in options.TeamSizes)
        {
            if (size <= 0 || size > defaults.Rules.Height || modes.ContainsKey(size)) throw new InvalidDataException("Invalid team size");
            var rules = defaults.Rules with { TeamSize = size, TeamASpawnPoints = null, TeamBSpawnPoints = null };
            var settings = new Settings(rules, obstacles);
            // Проверяем именно тот путь создания карты и точек, который используется в настоящей игре.
            var players = Enumerable.Range(0, 2 * size).Select(index => $"slot-{index}").ToArray();
            _ = GameSession.CreateMatch(new(Guid.Empty, settings, players, 0));
            modes.Add(size, settings);
        }
        return modes;
    }
}
