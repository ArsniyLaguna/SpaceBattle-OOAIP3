namespace SpaceBattle.Server;

internal sealed class CommandRouter
{
    private readonly Dictionary<string, Func<Connection, Request, Task<object>>> _handlers = new(StringComparer.Ordinal);

    internal void Register(string op, Func<Connection, Request, Task<object>> handler) =>
        _handlers.Add(op, handler);

    internal Task<object> Route(Connection link, Request request) =>
        request.Op != null && _handlers.TryGetValue(request.Op, out var handler)
            ? handler(link, request) : Reply(new Failure("invalid-request"));

    internal static Task<object> Reply(object value) => Task.FromResult(value);
}
