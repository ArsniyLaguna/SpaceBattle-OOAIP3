namespace SpaceBattle.Server;

internal sealed class CommandRouter
{
    internal delegate Task<object> Handler(Connection link, Request request);
    private readonly Dictionary<string, Handler> _handlers = new(StringComparer.Ordinal);

    internal static Handler Require(Func<Connection, Request, bool> allowed, string error, Handler next) =>
        (link, request) => allowed(link, request) ? next(link, request) : Reply(new Failure(error));

    internal static Handler With<T>(Func<Connection, Request, T?> find, string error,
        Func<T, Connection, Request, Task<object>> next) where T : class =>
        (link, request) => find(link, request) is { } value
            ? next(value, link, request) : Reply(new Failure(error));

    internal void Register(string op, Handler handler) =>
        _handlers.Add(op, handler);

    internal Task<object> Route(Connection link, Request request) =>
        (request.AfterTick == null || request is { Op: "state", AfterTick: >= 0 }) &&
        (request.Rules == null || request.Op == "create") &&
        request.Op != null && _handlers.TryGetValue(request.Op, out var handler)
            ? handler(link, request) : Reply(new Failure("invalid-request"));

    internal static Task<object> Reply(object value) => Task.FromResult(value);
}
