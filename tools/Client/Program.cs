using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using SpaceBattle.Client;

Console.OutputEncoding = new UTF8Encoding(false);
try { return await Run(args); }
catch (Exception error) when (error is HttpRequestException or WebSocketException or IOException or
    InvalidDataException or UnauthorizedAccessException or OperationCanceledException or ArgumentException or FormatException or JsonException or InvalidOperationException)
{
    Console.Error.WriteLine("Ошибка клиента: " + error.Message);
    return 1;
}

static async Task<int> Run(string[] args)
{
    if (args.Length == 0)
    {
        Console.Error.WriteLine("Client HOST:5080 [имя] [--token-file PATH] [--json]");
        return 1;
    }
    var endpoint = AgentConnection.Endpoint(args[0]);
    string? name = null, tokenFile = null;
    var jsonMode = false;
    for (var i = 1; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--json": jsonMode = true; break;
            case "--token-file" when i + 1 < args.Length: tokenFile = args[++i]; break;
            default:
                if (args[i].StartsWith("--", StringComparison.Ordinal) || name != null)
                    throw new ArgumentException("Неизвестный аргумент клиента.");
                name = args[i]; break;
        }
    }
    var token = Environment.GetEnvironmentVariable("SPACEBATTLE_TOKEN");
    if (tokenFile != null && File.Exists(tokenFile))
    {
        token = (await File.ReadAllTextAsync(tokenFile)).Trim();
        if (token.Length == 0) throw new InvalidDataException("Файл токена пуст; укажите корректный файл или новый путь для регистрации.");
    }
    if (string.IsNullOrWhiteSpace(token))
    {
        if (tokenFile != null)
        {
            // Не перезаписываем существующие учётные данные, не печатаем секрет.
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using var file = new FileStream(tokenFile, options);
            try { token = await AgentConnection.Register(endpoint, name); }
            catch
            {
                await file.DisposeAsync();
                File.Delete(tokenFile);
                throw;
            }
            await file.WriteAsync(Encoding.UTF8.GetBytes(token));
        }
        else
        {
            token = await AgentConnection.Register(endpoint, name);
            Console.Error.WriteLine("Токен только в памяти. Для повторного входа используйте --token-file PATH.");
        }
    }
    using var connection = new AgentConnection();
    await connection.Connect(endpoint, token);
    if (jsonMode)
    {
        // В stdout — только один JSON-ответ на одну строку запроса. Никаких приветствий и токенов.
        while (await Console.In.ReadLineAsync() is { } line)
        {
            JsonElement request;
            try { request = JsonSerializer.Deserialize<JsonElement>(line); }
            catch (JsonException) { Console.WriteLine("{\"error\":\"invalid-json\"}"); continue; }
            var order = request.ValueKind == JsonValueKind.Object && request.TryGetProperty("op", out var op)
                && op.ValueKind == JsonValueKind.String && op.ValueEquals("act");
            Console.WriteLine((await connection.Call(request, order)).GetRawText());
        }
        return 0;
    }

    void Show(JsonElement reply) => Console.WriteLine(reply.GetRawText());
    Show(await connection.Call(new { op = "me" }));
    Console.WriteLine("Команды: me, modes, rooms, create <размер> [JSON], join <id>, leave, state, act <действие>, auto [число], quit");
    var commands = new Dictionary<string, Func<string?, Task>>(StringComparer.Ordinal)
    {
        ["me"] = _ => Query(new { op = "me" }),
        ["modes"] = _ => Query(new { op = "modes" }),
        ["rooms"] = _ => Query(new { op = "rooms" }),
        ["create"] = Create,
        ["join"] = id => Query(new { op = "join", room = Required(id) }),
        ["leave"] = _ => Query(new { op = "leave" }),
        ["state"] = _ => Query(new { op = "state" }),
        ["act"] = action => Act(ParseAction(Required(action))),
        ["auto"] = count => Auto(int.Parse(count ?? "1"))
    };
    while (true)
    {
        Console.Write("> ");
        var line = Console.ReadLine()?.Trim();
        if (line is null or "quit") return 0;
        var parts = line.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) continue;
        try
        {
            var run = commands.GetValueOrDefault(parts[0]) ?? throw new FormatException("Неизвестная команда");
            await run(parts.ElementAtOrDefault(1));
        }
        catch (Exception error) when (error is InvalidDataException or KeyNotFoundException or FormatException or ArgumentException or OverflowException or JsonException)
        { Console.WriteLine("Ошибка: " + error.Message); }
    }

    Task Create(string? args)
    {
        var parts = Required(args).Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var size = int.Parse(parts[0]);
        var rules = JsonSerializer.Deserialize<JsonElement>(parts.ElementAtOrDefault(1) ?? "{}");
        return Query(new { op = "create", size, rules });
    }

    async Task Query(object request) => Show(await connection.Call(request));
    async Task Auto(int count)
    {
        if (count is < 1 or > 10000) throw new ArgumentException("Число действий: 1–10000.");
        for (var i = 0; i < count; i++) if (!await Act(null)) break;
    }
    async Task<bool> Act(PlayerActionName? named)
    {
        var view = await connection.Call(new { op = "state" });
        if (view.TryGetProperty("error", out _)) { Show(view); return false; }
        var mine = await connection.Call(new { op = "me" });
        if (mine.TryGetProperty("error", out _)) { Show(mine); return false; }
        var player = mine.GetProperty("profile").GetProperty("id").GetString()!;
        var action = named ?? Decide(view, player);
        var tick = view.GetProperty("state").GetProperty("elapsed").GetInt32() + 1;
        var game = view.GetProperty("game");
        var reply = await connection.Call(new { op = "act", game, tick, action = action.ToString() }, order: true);
        var order = new OrderConfirmation(game.GetGuid(), tick, action.ToString());
        if (!order.Queued(reply)) { Show(reply); return false; }
        Show(reply);
        // Проверяем квитанцию, а не угадываем длительность серверного такта.
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (!deadline.IsCancellationRequested)
        {
            await Task.Delay(100);
            var after = await connection.Call(new { op = "state" });
            if (after.TryGetProperty("error", out _))
            {
                if (after.GetProperty("error").GetString() is not ("inactive" or "no-game"))
                { Show(after); return false; }
                var final = await connection.Call(new { op = "me" });
                if (final.TryGetProperty("error", out _)) { Show(final); return false; }
                if (final.GetProperty("abortedGame").GetString() == game.GetString())
                { Console.WriteLine("Матч отменён."); return false; }
                if (final.GetProperty("game").GetString() == game.GetString()) continue;
                if (order.HasResult(final)) Show(final);
                else Console.WriteLine("Итог этого матча недоступен.");
                return false;
            }
            if (order.Receipt(after) is { } receipt) { Show(receipt); return true; }
        }
        Console.WriteLine("Результат пока неизвестен. Проверьте state; приказ автоматически не повторяется.");
        return false;
    }
}

static string Required(string? value) => value ?? throw new FormatException("Не указан аргумент команды.");
static PlayerActionName ParseAction(string value) => Enum.TryParse<PlayerActionName>(value, true, out var action) &&
    string.Equals(Enum.GetName(action), value, StringComparison.OrdinalIgnoreCase) ? action : throw new FormatException("Неизвестное действие.");

// Пример стратегии. Внешняя модель получает то же наблюдение через JSON-режим.
static PlayerActionName Decide(JsonElement view, string player)
{
    var state = view.GetProperty("state");
    var me = state.GetProperty("players").EnumerateArray().First(p => p.GetProperty("player").GetString() == player);
    if (me.GetProperty("ammo").GetInt32() >= state.GetProperty("rules").GetProperty("ammoPerShot").GetInt32()) return PlayerActionName.Fire;
    if (me.GetProperty("deliveryAt").ValueKind == JsonValueKind.Null &&
        me.GetProperty("supplyReadyAt").GetInt32() <= state.GetProperty("elapsed").GetInt32())
        return PlayerActionName.RequestSupply;
    return PlayerActionName.TurnRight;
}

enum PlayerActionName { Move, TurnLeft, TurnRight, Fire, RequestSupply }
