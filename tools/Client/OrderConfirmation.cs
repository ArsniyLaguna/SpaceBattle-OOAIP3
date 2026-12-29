using System.Text.Json;

namespace SpaceBattle.Client;

public readonly record struct OrderConfirmation(Guid Game, int Tick, string Action)
{
    public bool Queued(JsonElement reply)
    {
        if (!reply.TryGetProperty("queued", out var queued)) return false;
        if (queued.GetInt32() != Tick || reply.TryGetProperty("error", out _))
            throw new InvalidDataException("Сервер подтвердил другой приказ.");
        return true;
    }

    public JsonElement? Receipt(JsonElement view)
    {
        if (view.GetProperty("game").GetGuid() != Game)
            throw new InvalidDataException("Матч изменился.");
        var elapsed = view.GetProperty("state").GetProperty("elapsed").GetInt32();
        var last = view.GetProperty("last");
        if (elapsed < Tick && (last.ValueKind == JsonValueKind.Null || last.GetProperty("tick").GetInt32() < Tick))
            return null;
        if (elapsed < Tick || last.ValueKind != JsonValueKind.Object ||
            last.GetProperty("tick").GetInt32() != Tick || last.GetProperty("action").GetString() != Action ||
            !last.TryGetProperty("refusal", out var refusal) || refusal.ValueKind is not (JsonValueKind.Null or JsonValueKind.String))
            throw new InvalidDataException("Нет корректной квитанции приказа. Проверьте состояние.");
        return last;
    }

    public bool HasResult(JsonElement me) =>
        me.GetProperty("game").ValueKind == JsonValueKind.Null &&
        me.GetProperty("abortedGame").GetString() != Game.ToString() &&
        me.GetProperty("profile").GetProperty("lastGame").GetString() == Game.ToString() &&
        me.GetProperty("result").ValueKind == JsonValueKind.Object;
}
