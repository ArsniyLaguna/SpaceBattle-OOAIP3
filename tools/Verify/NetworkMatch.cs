using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using SpaceBattle.Client;

public sealed record NetworkReport(int Clients, int Games, int Finished, int Accepted, int Receipts,
    int ExpectedRaces, int Busy, int Requests, double Seconds, double P95Milliseconds, double MaxMilliseconds,
    int Controlled, int Turns, int Refused, int Slots, int MinAccepted, double ActP95Ms,
    double MatchSeconds, double FinishSpreadMs, int ResultsRechecked, int Duration)
{
    public bool Pass => Clients == Controlled && Clients == Finished && Clients == ResultsRechecked &&
        Slots > 0 && Accepted * 100L >= Slots * 95L && ActP95Ms <= 200 && MatchSeconds <= Duration * 1.05;
}

public static class NetworkMatch
{
    public static TimeSpan MatchTimeout(int durationSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(durationSeconds);
        return TimeSpan.FromSeconds(durationSeconds * 1.05 + 60);
    }

    public static async Task<NetworkReport> Run(Uri endpoint, int count, int? seconds = null)
    {
        var teamSize = count == 4 ? 2 : 5;
        if (count < 4 || count % (2 * teamSize) != 0) throw new ArgumentException("Число клиентов должно заполнять комнаты.");
        var clients = new AgentConnection[count];
        var tokens = new string[count];
        var players = new string[count];
        var games = new string[count];
        var latencies = new ConcurrentBag<double>();
        var traces = new ControlTrace[count];
        var results = new string[count];
        var races = 0;
        var busy = 0;
        var finished = 0;
        var watch = Stopwatch.StartNew();
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        async Task<JsonElement> Call(int i, object request)
        {
            while (true)
            {
                limit.Token.ThrowIfCancellationRequested();
                var start = Stopwatch.GetTimestamp();
                var result = await clients[i].Call(request);
                latencies.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                if (result.ValueKind != JsonValueKind.Object || !result.TryGetProperty("error", out var error) || error.GetString() != "busy") return result;
                // busy — явный отказ приёма, а не потерянный ответ. Повтор ограничен общим сроком.
                Interlocked.Increment(ref busy);
                await Task.Delay(100, limit.Token);
            }
        }
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
        try
        {
            for (var i = 0; i < count; i++)
            {
                tokens[i] = await AgentConnection.Register(endpoint, "Агент " + i);
                clients[i] = new();
                await clients[i].Connect(endpoint, tokens[i]);
                var me = await Call(i, new { op = "me" });
                players[i] = me.GetProperty("profile").GetProperty("id").GetString()!;
            }
            // Повторный вход действительно возвращает прежнего игрока.
            clients[0].Dispose();
            clients[0] = new();
            await clients[0].Connect(endpoint, tokens[0]);
            Check((await Call(0, new { op = "me" })).GetProperty("profile").GetProperty("id").GetString() == players[0], "Изменился игрок после входа");
            var width = 2 * teamSize;
            for (var first = 0; first < count; first += width)
            {
                var room = (await Call(first, new { op = "create", size = teamSize,
                    rules = new { duration = seconds } })).GetProperty("room").GetString()!;
                for (var i = first; i < first + width; i++)
                {
                    games[i] = room;
                    traces[i] = new(players[i]);
                }
                for (var i = first + 1; i < first + width - 1; i++) await Join(i);
            }
            // Отсчитываем срок матча отдельно от регистрации и подготовки комнат.
            var rooms = await Call(0, new { op = "rooms" });
            var duration = rooms.EnumerateArray().Single(r => r.GetProperty("id").GetString() == games[0])
                .GetProperty("settings").GetProperty("rules").GetProperty("duration").GetInt32();
            Check(seconds == null || seconds == duration, "Длительность комнаты отличается от запрошенной");
            limit.Token.ThrowIfCancellationRequested();
            limit.CancelAfter(MatchTimeout(duration));
            // Последнее место в каждой комнате заполняется одновременно.
            var start = watch.Elapsed.TotalMilliseconds;
            await Task.WhenAll(Enumerable.Range(1, count / width).Select(group => Join(group * width - 1)));
            await Task.WhenAll(Enumerable.Range(0, count).Select(Play));
            var finish = traces.Max(t => t.FinishedAt);
            for (var i = 0; i < count; i++)
            {
                var me = await Call(i, new { op = "me" });
                Check(me.GetProperty("profile").GetProperty("lastGame").GetString() == games[i] &&
                    me.GetProperty("result").GetRawText() == results[i], "Итог изменился после общего финала");
            }
            var ordered = latencies.Order().ToArray();
            var actions = traces.SelectMany(t => t.Latencies).Order().ToArray();
            static double P95(double[] sorted) => sorted.Length == 0 ? 0 : sorted[(int)Math.Ceiling(sorted.Length * .95) - 1];
            return new(count, count / width, finished, traces.Sum(t => t.Accepted), traces.Sum(t => t.Receipts),
                races, busy, ordered.Length, watch.Elapsed.TotalSeconds, P95(ordered), ordered[^1],
                traces.Count(t => t.Turns > 0), traces.Sum(t => t.Turns), traces.Sum(t => t.Refused),
                count * traces.Max(t => t.TotalTicks), traces.Min(t => t.Accepted), P95(actions),
                (finish - start) / 1000, finish - traces.Min(t => t.FinishedAt), count, traces[0].Duration);

            async Task Join(int i)
            {
                var joined = await Call(i, new { op = "join", room = games[i] });
                Check(!joined.TryGetProperty("error", out _), "Не удалось заполнить комнату");
            }

            async Task<bool> Finish(int i)
            {
                var me = await Call(i, new { op = "me" });
                Check(me.GetProperty("abortedGame").ValueKind == JsonValueKind.Null, "Матч аварийно прерван");
                if (me.GetProperty("game").ValueKind != JsonValueKind.Null) return false;
                Check(me.GetProperty("profile").GetProperty("lastGame").GetString() == games[i], "Нет результата сыгранного матча");
                var result = me.GetProperty("result");
                Check(result.ValueKind == JsonValueKind.Object, "Недоступен результат последнего матча игрока");
                traces[i].FinishedAt = watch.Elapsed.TotalMilliseconds;
                results[i] = result.GetRawText();
                var mine = result.GetProperty("players").EnumerateArray().Single(p => p.GetProperty("player").GetString() == players[i]);
                var scoreA = result.GetProperty("scoreA").GetInt32();
                var scoreB = result.GetProperty("scoreB").GetInt32();
                var team = mine.GetProperty("team").GetInt32();
                var delta = scoreA == scoreB ? 0 : (scoreA > scoreB ? team == 0 : team == 1) ? 15 : -15;
                var rating = me.GetProperty("profile").GetProperty("rating").GetInt32();
                Check(rating == 1000 + delta, "Неверное изменение рейтинга");
                var again = await Call(i, new { op = "me" });
                Check(again.GetProperty("profile").GetProperty("rating").GetInt32() == rating, "Повторное начисление рейтинга");
                var finalOrder = await Call(i, new { op = "act", game = games[i], tick = traces[i].LastSent + 1, action = "Fire" });
                Check(finalOrder.GetProperty("error").GetString() == "no-game", "Приказ после финала принят");
                var next = await Call(i, new { op = "create", size = teamSize });
                Check(next.TryGetProperty("room", out _), "Не освобождено место после финала");
                Check((await Call(i, new { op = "leave" })).GetProperty("left").GetBoolean(), "Не удалось выйти из новой комнаты");
                Interlocked.Increment(ref finished);
                return true;
            }

            async Task Play(int i)
            {
                var trace = traces[i];
                var reconnected = false;
                var actions = new[] { "Move", "TurnLeft", "TurnRight", "Fire", "RequestSupply" };
                while (true)
                {
                    limit.Token.ThrowIfCancellationRequested();
                    var view = await Call(i, new { op = "state" });
                    if (view.TryGetProperty("error", out var error))
                    {
                        Check(error.GetString() is "no-game" or "inactive", "Неожиданный отказ наблюдения: " + error);
                        if (await Finish(i)) return;
                        await Task.Delay(20, limit.Token);
                        continue;
                    }
                    Check(view.GetProperty("game").GetString() == games[i], "Наблюдение чужой игры");
                    var state = view.GetProperty("state");
                    Check(state.GetProperty("players").GetArrayLength() == 2 * teamSize, "Неверный состав наблюдения");
                    Check(state.TryGetProperty("torpedoes", out _), "Нет торпед в наблюдении");
                    trace.Observe(state, view.GetProperty("last"));
                    if (seconds == null && !reconnected && state.GetProperty("elapsed").GetInt32() >= 10)
                    {
                        clients[i].Dispose();
                        clients[i] = new();
                        await clients[i].Connect(endpoint, tokens[i]);
                        var identity = await Call(i, new { op = "me" });
                        Check(identity.GetProperty("profile").GetProperty("id").GetString() == players[i], "Переподключение изменило игрока");
                        reconnected = true;
                        continue; // После разрыва используем новое наблюдение, не старый такт.
                    }
                    var tick = state.GetProperty("elapsed").GetInt32() + 1;
                    if (tick != trace.LastSent)
                    {
                        var action = actions[(tick - 1) % actions.Length];
                        var sent = Stopwatch.GetTimestamp();
                        var reply = await Call(i, new { op = "act", game = games[i], tick, action });
                        if (reply.TryGetProperty("queued", out var queued))
                        {
                            Check(queued.GetInt32() == tick, "Сервер подтвердил другой такт");
                            trace.Sent(tick, action, state, Stopwatch.GetElapsedTime(sent).TotalMilliseconds);
                        }
                        else
                        {
                            Check(reply.GetProperty("error").GetString() is "stale-game-or-tick" or "inactive" or "no-game" or "busy", "Неожиданный отказ приказа: " + reply);
                            Interlocked.Increment(ref races);
                        }
                    }
                    await Task.Delay(20, limit.Token);
                }
            }
        }
        finally { foreach (var client in clients) client?.Dispose(); }
    }
}
