using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;

namespace SpaceBattle.Client;

// Только публичный HTTP/WebSocket-протокол; зависимости от сервера и Game отсутствуют.
// Один запрос за раз: протокол возвращает один ответ на каждый запрос.
public sealed class AgentConnection : IDisposable
{
    private readonly ClientWebSocket _socket = new();
    private readonly SemaphoreSlim _requests = new(1);

    public static Uri Endpoint(string address)
    {
        var uri = new Uri(address.Contains("://", StringComparison.Ordinal) ? address : "http://" + address);
        if (uri.Scheme is not ("http" or "https") || uri.AbsolutePath != "/" ||
            uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.UserInfo.Length != 0)
            throw new ArgumentException("Укажите HTTP(S)-адрес сервера без пути и параметров.");
        return uri;
    }

    public static async Task<string> Register(Uri endpoint, string? name)
    {
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(10) };
        using var response = await http.PostAsJsonAsync(new Uri(endpoint, "register"), new { name = name ?? "Пилот" });
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Регистрация отклонена: {(int)response.StatusCode}");
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
    }

    public async Task Connect(Uri endpoint, string token)
    {
        _socket.Options.Proxy = null;
        _socket.Options.SetRequestHeader("Authorization", "Bearer " + token);
        using var limit = new CancellationTokenSource(10000);
        var uri = new UriBuilder(endpoint) { Scheme = endpoint.Scheme == "https" ? "wss" : "ws", Path = "/play" }.Uri;
        await _socket.ConnectAsync(uri, limit.Token);
    }

    public async Task<JsonElement> Call(object request, bool order = false)
    {
        await _requests.WaitAsync();
        // После переноса ответ на приказ ждёт конца паузы и сохранения следующего такта.
        try { return await SocketRequest.Send(_socket, request, order ? 60000 : 10000); }
        catch (OperationCanceledException error) when (order)
        {
            _socket.Abort();
            throw new IOException("Подтверждение не получено. Приказ мог выполниться. После входа проверьте me и state.last.", error);
        }
        catch
        {
            // После потерянного ответа нельзя сопоставлять следующий ответ новому запросу.
            _socket.Abort();
            throw;
        }
        finally { _requests.Release(); }
    }

    public void Dispose() => _socket.Dispose();
}
