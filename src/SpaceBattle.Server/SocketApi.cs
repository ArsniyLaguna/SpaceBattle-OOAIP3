using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpaceBattle.Server;

public static class SocketApi
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new SingleNameConverter<PlayerAction>(), new SingleNameConverter<MeteorShape>(), new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    private static Task<Connection?> Authenticate(HttpRequest request, MatchServer server)
    {
        const string prefix = "Bearer ";
        var header = request.Headers.Authorization.ToString();
        return header.StartsWith(prefix, StringComparison.Ordinal)
            ? server.Connect(header[prefix.Length..])
            : Task.FromResult<Connection?>(null);
    }

    public static async Task Handle(HttpContext http, MatchServer server, ServerOptions options, CancellationToken stopping)
    {
        if (!http.WebSockets.IsWebSocketRequest) { http.Response.StatusCode = 400; return; }
        Connection? link;
        try { link = await Authenticate(http.Request, server); }
        catch (QueueUnavailableException) { http.Response.StatusCode = 503; return; }
        if (link == null) { http.Response.StatusCode = 401; return; }
        await Serve(http, server, options, stopping, link, null);
    }

    // Браузер передаёт токен первым текстовым сообщением, без URL и cookie.
    public static async Task Browser(HttpContext http, MatchServer server, ServerOptions options, CancellationToken stopping)
    {
        if (!http.WebSockets.IsWebSocketRequest) { http.Response.StatusCode = 400; return; }
        using var socket = await http.WebSockets.AcceptWebSocketAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping, http.RequestAborted);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var token = new byte[64];
        var used = 0;
        try
        {
            WebSocketReceiveResult frame;
            do
            {
                frame = await socket.ReceiveAsync(new ArraySegment<byte>(token, used, token.Length - used), timeout.Token);
                if (frame.MessageType != WebSocketMessageType.Text) return;
                used += frame.Count;
            } while (!frame.EndOfMessage && used < token.Length);
            if (!frame.EndOfMessage || used != token.Length) return;
            var link = await server.Connect(System.Text.Encoding.ASCII.GetString(token));
            if (link == null) return;
            await Serve(http, server, options, stopping, link, socket);
        }
        catch (WebSocketException) { }
        catch (OperationCanceledException) { }
        catch (QueueUnavailableException) { }
    }

    private static async Task Serve(HttpContext http, MatchServer server, ServerOptions options,
        CancellationToken stopping, Connection link, WebSocket? browser)
    {
        try
        {
            using var socket = browser ?? await http.WebSockets.AcceptWebSocketAsync();
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted, stopping, link.ClosedToken);
            var buffer = new byte[options.MessageBytes];
            while (!link.Closed)
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(options.IdleSeconds));
                var used = 0;
                ValueWebSocketReceiveResult frame;
                do
                {
                    frame = await socket.ReceiveAsync(buffer.AsMemory(used), deadline.Token);
                    if (frame.MessageType == WebSocketMessageType.Close)
                    {
                        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, deadline.Token);
                        return;
                    }
                    used += frame.Count;
                    if (frame.MessageType != WebSocketMessageType.Text || (!frame.EndOfMessage && used == buffer.Length))
                        return;
                } while (!frame.EndOfMessage);

                deadline.CancelAfter(Timeout.InfiniteTimeSpan);
                var reply = await Dispatch(server, link, buffer.AsMemory(0, used));
                using var send = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                send.CancelAfter(TimeSpan.FromSeconds(10));
                await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(reply, Json).AsMemory(),
                    WebSocketMessageType.Text, true, send.Token);
            }
        }
        catch (WebSocketException) { }
        catch (OperationCanceledException) { }
        finally
        {
            // Остановка узла переносит команды всех участников вместе с матчем.
            if (!stopping.IsCancellationRequested) await server.Disconnect(link);
        }
    }

    private static async Task<object> Dispatch(MatchServer server, Connection link, ReadOnlyMemory<byte> message)
    {
        try
        {
            var request = message.Span.StartsWith("create\n"u8)
                ? RoomDsl.Parse(new System.Text.UTF8Encoding(false, true).GetString(message.Span[7..]))
                : JsonSerializer.Deserialize<Request>(message.Span, Json) ?? throw new JsonException();
            return await server.Send(link, request);
        }
        catch (Exception error) when (error is FormatException or OverflowException or System.Text.DecoderFallbackException)
        { return new Failure("invalid-dsl"); }
        catch (JsonException) { return new Failure("invalid-json"); }
        catch (QueueUnavailableException) { return new Failure("busy"); }
    }
}
