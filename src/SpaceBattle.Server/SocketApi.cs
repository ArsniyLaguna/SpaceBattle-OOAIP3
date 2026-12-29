using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpaceBattle.Server;

public static class SocketApi
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new PlayerActionConverter(), new JsonStringEnumConverter(allowIntegerValues: false) }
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
        try
        {
            using var socket = await http.WebSockets.AcceptWebSocketAsync();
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
            var request = JsonSerializer.Deserialize<Request>(message.Span, Json) ?? throw new JsonException();
            return await server.Send(link, request);
        }
        catch (JsonException) { return new Failure("invalid-json"); }
        catch (QueueUnavailableException) { return new Failure("busy"); }
    }
}
