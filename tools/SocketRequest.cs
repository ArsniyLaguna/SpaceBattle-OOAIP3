using System.Net.WebSockets;
using System.Text.Json;

internal static class SocketRequest
{
    internal static async Task<JsonElement> Send(ClientWebSocket socket, object message, int timeoutMilliseconds)
    {
        using var limit = new CancellationTokenSource(timeoutMilliseconds);
        await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message).AsMemory(),
            WebSocketMessageType.Text, true, limit.Token);
        using var stream = new MemoryStream();
        var buffer = new byte[8192];
        ValueWebSocketReceiveResult frame;
        do
        {
            frame = await socket.ReceiveAsync(buffer.AsMemory(), limit.Token);
            if (frame.MessageType == WebSocketMessageType.Close)
                throw new WebSocketException("Соединение закрыто");
            stream.Write(buffer, 0, frame.Count);
        } while (!frame.EndOfMessage);
        return JsonSerializer.Deserialize<JsonElement>(stream.GetBuffer().AsSpan(0, (int)stream.Length));
    }
}
