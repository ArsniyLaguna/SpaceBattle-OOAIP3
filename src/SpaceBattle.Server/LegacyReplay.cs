using System.Text.Json;

namespace SpaceBattle.Server;

// Чтение сохранений этапа 21. Следующая запись уже содержит самостоятельное состояние.
internal sealed record LegacyReplay(Guid Id, Settings Settings, string[] Players, int Seed, Intent[][] Ticks)
{
    internal static Checkpoint Import(byte[] payload)
    {
        var replay = JsonSerializer.Deserialize<LegacyReplay>(payload) ?? throw new InvalidDataException();
        var match = GameSession.CreateMatch(new(replay.Id, replay.Settings, replay.Players, replay.Seed));
        var last = new Dictionary<string, Receipt>();
        foreach (var orders in replay.Ticks) GameSession.Execute(match, orders, last);
        return new(replay.Id, replay.Seed, match.Capture(), last);
    }
}
