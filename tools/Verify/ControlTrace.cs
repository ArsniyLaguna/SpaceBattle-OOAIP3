using System.Text.Json;

// Один экземпляр на клиента. Храним только последний принятый приказ, как сервер.
internal sealed class ControlTrace(string player)
{
    internal int Accepted { get; private set; }
    internal int Receipts { get; private set; }
    internal int Refused { get; private set; }
    internal int Turns { get; private set; }
    internal int LastSent { get; private set; } = -1;
    internal int Duration { get; private set; }
    internal int TotalTicks { get; private set; }
    internal double FinishedAt { get; set; }
    internal List<double> Latencies { get; } = [];
    private string? _action;
    private double _heading;
    private int _deaths;
    private int _lastReceipt = -1;

    internal void Sent(int tick, string action, JsonElement state, double latency)
    {
        var ship = Ship(state);
        LastSent = tick;
        _action = action;
        _heading = ship.GetProperty("headingDegrees").GetDouble();
        _deaths = ship.GetProperty("deaths").GetInt32();
        Latencies.Add(latency);
        Accepted++;
    }

    private JsonElement Ship(JsonElement state) => state.GetProperty("players").EnumerateArray()
        .Single(p => p.GetProperty("player").GetString() == player);

    internal void Observe(JsonElement state, JsonElement receipt)
    {
        var rules = state.GetProperty("rules");
        Duration = rules.GetProperty("duration").GetInt32();
        TotalTicks = Duration * rules.GetProperty("ticksPerSecond").GetInt32();
        if (receipt.ValueKind != JsonValueKind.Object) return;
        var tick = receipt.GetProperty("tick").GetInt32();
        if (tick == _lastReceipt) return;
        if (tick != LastSent || receipt.GetProperty("action").GetString() != _action)
            throw new InvalidDataException($"Чужая квитанция или неверный приказ на такте {tick}");
        _lastReceipt = tick;
        Receipts++;
        if (receipt.GetProperty("refusal").ValueKind != JsonValueKind.Null) { Refused++; return; }
        if (_action is not ("TurnLeft" or "TurnRight")) return;
        var ship = Ship(state);
        if (ship.GetProperty("deaths").GetInt32() != _deaths) return; // Возрождение сбрасывает курс.
        var angle = rules.GetProperty("turnDegrees").GetDouble();
        var expected = (_heading + (_action == "TurnRight" ? angle : -angle) + 360) % 360;
        if (ship.GetProperty("headingDegrees").GetDouble() != expected)
            throw new InvalidDataException($"Не выполнен поворот на такте {tick}");
        Turns++;
    }
}
