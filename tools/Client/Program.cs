using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

Console.OutputEncoding = Encoding.UTF8;
if (args.Length is < 1 or > 2)
{
    Console.WriteLine("dotnet Client.dll HOST:5080 [имя]");
    return 1;
}

using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(10) };
var registration = args.Length == 2 ? JsonContent.Create(new { name = args[1] }) : null;
using var response = await http.PostAsync("http://" + args[0] + "/register", registration);
var body = await response.Content.ReadAsStringAsync();
if (!response.IsSuccessStatusCode)
{
    Console.WriteLine("Регистрация отклонена: " + body);
    return 1;
}
var token = JsonDocument.Parse(body).RootElement.GetProperty("token").GetString()!;
Console.WriteLine("Зарегистрирован. Токен сохранён только в памяти.");

using var socket = new ClientWebSocket();
socket.Options.Proxy = null;
socket.Options.SetRequestHeader("Authorization", "Bearer " + token);
using (var limit = new CancellationTokenSource(10000))
    await socket.ConnectAsync(new Uri("ws://" + args[0] + "/play"), limit.Token);

Task<JsonElement> Call(object request) => SocketRequest.Send(socket, request, 10000);

void Show(JsonElement reply, string title)
{
    Console.WriteLine("── " + title);
    Console.WriteLine(reply.GetRawText());
}

// Решение о приказе не обязано быть ручным: его может принимать внешний агент.
// Достаточно заменить эту функцию на вызов процесса, сервиса или модели,
// передав ей то же наблюдение из state. Сервер это решение не различает.
PlayerActionName Decide(JsonElement view, string player)
{
    var state = view.GetProperty("state");
    var me = state.GetProperty("players").EnumerateArray()
        .First(self => self.GetProperty("player").GetString() == player);
    var heading = me.GetProperty("headingDegrees").GetDouble();
    var hull = me.GetProperty("hull").GetInt32();
    if (me.GetProperty("ammo").GetInt32() > 0) return PlayerActionName.Fire;
    if (hull < 100 && me.GetProperty("supplyReadyAt").GetInt32() <= state.GetProperty("elapsed").GetInt32())
        return PlayerActionName.RequestSupply;
    return heading % 180 == 0 ? PlayerActionName.TurnRight : PlayerActionName.Move;
}

Show(await Call(new { op = "me" }), "профиль");
Console.WriteLine("Команды: rooms, create <размер>, join <id>, state, act <действие>, auto, quit");

var commands = new Dictionary<string, Func<string?, Task>>(StringComparer.Ordinal)
{
    ["rooms"] = _ => Query(new { op = "rooms" }, "комнаты"),
    ["create"] = size => Query(new { op = "create", size = int.Parse(Required(size)) }, "создание комнаты"),
    ["join"] = id => Query(new { op = "join", room = Required(id) }, "вход в комнату"),
    ["state"] = _ => Query(new { op = "state" }, "состояние"),
    ["act"] = action => Act(Enum.Parse<PlayerActionName>(Required(action), ignoreCase: true)),
    ["auto"] = count => Auto(int.Parse(count ?? "1"))
};

static string Required(string? value) => value ?? throw new FormatException("Не указан аргумент команды.");

async Task Query(object request, string title) => Show(await Call(request), title);

async Task Auto(int count)
{
    for (var i = 0; i < count; i++) await Act(null);
}

static string? ReadCommand()
{
    Console.Write("> ");
    return Console.ReadLine()?.Trim();
}

while (ReadCommand() is { } line && line != "quit")
{
    var parts = line.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
    if (parts.Length == 0) continue;
    try
    {
        var run = commands.GetValueOrDefault(parts[0]) ?? throw new FormatException("Неизвестная команда");
        await run(parts.ElementAtOrDefault(1));
    }
    catch (Exception error) when (error is JsonException or WebSocketException or FormatException or ArgumentException or OverflowException)
    {
        Console.WriteLine("Ошибка: " + error.Message);
    }
}

using (var limit = new CancellationTokenSource(5000))
    if (socket.State == WebSocketState.Open)
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, limit.Token);
Console.WriteLine("Готово");
return 0;

async Task Act(PlayerActionName? named)
{
    var view = await Call(new { op = "state" });
    if (view.TryGetProperty("error", out var error)) { Show(view, "отказ"); return; }
    var game = view.GetProperty("game");
    var mine = await Call(new { op = "me" });
    var player = mine.GetProperty("profile").GetProperty("id").GetString()!;
    var action = named ?? Decide(view, player);
    var reply = await Call(new { op = "act", game, tick = view.GetProperty("state").GetProperty("elapsed").GetInt32() + 1, action = action.ToString() });
    if (reply.TryGetProperty("queued", out var tick))
        Console.WriteLine($"-> {action}: отправлено, принято на такт {tick.GetInt32()}");
    else
        Console.WriteLine($"-> {action}: отклонено ({reply.GetProperty("error").GetString()})");
    await Task.Delay(1200);
    var after = await Call(new { op = "state" });
    Show(after, "после такта");
}

enum PlayerActionName { Move, TurnLeft, TurnRight, Fire, RequestSupply }
