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
        router.Register("create", Free((player, request) => Reply(
            request.Size is int size && settings.TryGetValue(size, out var choice)
                ? new { room = rooms.Create(player, choice) } : new Failure("invalid-request"))));
        router.Register("join", Free((player, request) => request.Room is Guid id
            ? rooms.Join(id, player, games.Start) : Reply(new Failure("invalid-request"))));
        router.Register("state", InGame(static (game, link, _) => game.Observe(link)));
        router.Register("act", InGame(static (game, link, request) => game.Act(link, request)));
        return router;
    }

    private Func<Connection, Request, Task<object>> InGame(Func<GameSession, Connection, Request, Task<object>> handler) =>
        (link, request) => games.Current(link.Player) is { } game
            ? handler(game, link, request) : Reply(new Failure("no-game"));

    private Func<Connection, Request, Task<object>> Free(Func<string, Request, Task<object>> handler) =>
        (link, request) => recovery.Reserved(link.Player) || rooms.Contains(link.Player) || games.Current(link.Player) != null
            ? Reply(new Failure("already-participating")) : handler(link.Player, request);

    private PlayerInfo Info(Connection link)
    {
        var profile = users.Find(link.TokenHash)!;
        return new(profile, rooms.Current(link.Player), games.Current(link.Player)?.Id ?? recovery.Pending(link.Player),
            profile.LastGame is Guid last ? users.Result(last) : null, games.Aborted(link.Player));
    }
}
