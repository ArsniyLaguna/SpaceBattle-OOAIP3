using System.Net.WebSockets;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

Console.OutputEncoding = Encoding.UTF8;
if (args.Length != 2) { Console.WriteLine("dotnet Lan.dll IP1:5080 IP2:5081"); return 1; }
using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(6) };
var sockets = new List<ClientWebSocket>();
var tokens = new List<string>();
var games = new List<string>();
void Close() { foreach(var socket in sockets) socket.Dispose(); sockets.Clear(); }
async Task Connect(string host)
{
    Close();
    foreach (var token in tokens)
    {
        var socket = new ClientWebSocket();
        sockets.Add(socket);
        socket.Options.Proxy = null;
        socket.Options.SetRequestHeader("Authorization", "Bearer " + token);
        using var limit = new CancellationTokenSource(5000);
        await socket.ConnectAsync(new Uri($"ws://{host}/play"),limit.Token);
    }
}
async Task<JsonElement> Call(int player, object message)
{
    var socket = sockets[player];
    using var limit = new CancellationTokenSource(5000);
    await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message).AsMemory(),WebSocketMessageType.Text,true,limit.Token);
    using var stream = new MemoryStream();
    var buffer = new byte[8192];
    while (true)
    {
        var frame = await socket.ReceiveAsync(buffer.AsMemory(),limit.Token);
        if (frame.MessageType == WebSocketMessageType.Close) throw new WebSocketException();
        stream.Write(buffer,0,frame.Count);
        if (frame.EndOfMessage) break;
    }
    return JsonSerializer.Deserialize<JsonElement>(stream.ToArray());
}
try
{
    for(int i=0;i<20;i++)
    {
        using var response = await http.PostAsync($"http://{args[0]}/register",null);
        response.EnsureSuccessStatusCode();
        tokens.Add((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!);
    }
    await Connect(args[0]);
    for (int first = 0; first < tokens.Count; first += 4)
    {
        var room = (await Call(first, new { op="create", size=2 })).GetProperty("room").GetString()!;
        games.Add(room);
        for (int i = first + 1; i < first + 4; i++)
            await Call(i, new { op="join", room });
    }
    object Order(int i) => new { op="act", game=games[i/4], tick=1, action="TurnRight" };
    for (int i = 0; i < tokens.Count; i++)
        if ((await Call(i, Order(i))).GetProperty("queued").GetInt32() != 1)
            throw new InvalidDataException("Приказ не принят");
    Console.WriteLine("20 queued. Остановите основной сервер. После запуска резерва нажмите Enter.");
    Console.ReadLine();
    await Connect(args[1]);
    for (int i = 0; i < tokens.Count; i++)
    {
        var reply = await Call(i, Order(i));
        if (reply.GetProperty("error").GetString() != "limit")
            throw new InvalidDataException("Повтор не распознан");
    }
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
    for (int i = 0; i < tokens.Count; i++)
    {
        JsonElement view;
        do
        {
            await Task.Delay(50, timeout.Token);
            view = await Call(i, new { op="state" });
        } while (view.GetProperty("state").GetProperty("elapsed").GetInt32() == 0);
        var receipt = view.GetProperty("last");
        if (view.GetProperty("game").GetString() != games[i/4] ||
            receipt.GetProperty("tick").GetInt32() != 1 ||
            receipt.GetProperty("action").GetString() != "TurnRight" ||
            receipt.GetProperty("refusal").ValueKind != JsonValueKind.Null)
            throw new InvalidDataException("Ошибка квитанции");
    }
    Console.WriteLine("5 games, 20 duplicates rejected, 20 receipts");
    return 0;
}
finally { Close(); }
