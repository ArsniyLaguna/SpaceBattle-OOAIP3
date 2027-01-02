using static SpaceBattle.Server.CommandRouter;

namespace SpaceBattle.Server;

internal sealed class ServerCommands(Rooms rooms, GameManager games, IUserRepository users,
    IReadOnlyDictionary<int, Settings> settings, GameRecovery recovery)
{
    internal CommandRouter CreateRouter()
    {
        var router = new CommandRouter();
        router.Register("me", (link, _) => Reply(Info(link)));
        router.Register("rooms", (_, _) => Reply(rooms.List()));
        router.Register("modes", (_, _) => Reply(settings.Keys.ToArray()));
        router.Register("leave", (link, _) => Reply(new { left = rooms.Leave(link.Player) }));
        // Размеры режимов положительны. Ноль при отсутствии size не найдётся.
        router.Register("create", Free(With<Settings>(
            (_, request) => settings.GetValueOrDefault(request.Size.GetValueOrDefault()), "invalid-request",
            CreateRoom)));
        var join = With<Rooms.Room>((_, request) => rooms.Find(request.Room!.Value), "room-unavailable",
            (room, link, _) => rooms.Join(room, link.Player, game =>
            {
                recovery.Claim(game.Players);
                return games.Start(game);
            }));
        router.Register("join", Free(Require(static (_, request) => request.Room.HasValue, "invalid-request", join)));
        router.Register("state", InGame(static (game, link, request) => game.Observe(link, request)));
        router.Register("act", InGame(static (game, link, request) => game.Act(link, request)));
        return router;
    }

    private Task<object> CreateRoom(Settings defaults, Connection link, Request request)
    {
        try
        {
            var choice = request.Rules?.Apply(defaults) ?? defaults;
            return Reply(new { room = rooms.Create(link.Player, choice) });
        }
        catch (ArgumentException) { return Reply(new Failure("invalid-rules")); }
    }

    private Handler InGame(Func<GameSession, Connection, Request, Task<object>> handler) =>
        With<GameSession>((link, _) => games.Current(link.Player), "no-game", handler);

    private Handler Free(Handler handler) =>
        Require((link, _) => !Participating(link.Player), "already-participating", handler);

    private bool Participating(string player) =>
        recovery.Reserved(player) || rooms.Contains(player) || games.Current(player) != null;

    private PlayerInfo Info(Connection link)
    {
        var (profile, result) = users.LastMatch(link.TokenHash);
        return new(profile, rooms.Current(link.Player), games.Current(link.Player)?.Id ?? recovery.Pending(link.Player),
            result, games.Aborted(link.Player));
    }
}
