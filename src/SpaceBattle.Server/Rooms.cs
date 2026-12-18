namespace SpaceBattle.Server;

// Все изменения выполняются только в общей очереди.
internal sealed class Rooms
{
    private sealed class Room(Settings settings)
    {
        internal readonly List<string> Players = [];
        internal readonly Settings Settings = settings;
    }
    private readonly Dictionary<Guid, Room> _rooms = [];
    private readonly Dictionary<string, Guid> _waiting = [];
    internal Guid? Current(string player) => _waiting.TryGetValue(player, out var id) ? id : null;
    internal bool Contains(string player) => _waiting.ContainsKey(player);
    internal RoomInfo[] List() => _rooms.Select(p => new RoomInfo(p.Key, p.Value.Players.Count, p.Value.Settings)).ToArray();

    internal Guid Create(string player, Settings settings)
    {
        var id = Guid.NewGuid();
        var room = new Room(settings);
        room.Players.Add(player);
        _rooms.Add(id, room);
        _waiting.Add(player, id);
        return id;
    }

    internal async Task<object> Join(Guid id, string player, Func<NewGame, Task<bool>> start)
    {
        if (!_rooms.TryGetValue(id, out var room)) return new Failure("room-unavailable");
        if (room.Players.Count + 1 < 2 * room.Settings.Rules.TeamSize)
        {
            room.Players.Add(player);
            _waiting.Add(player, id);
            return new { room = id };
        }
        // Заполненная комната закрывается и при отмене запуска.
        var players = room.Players.Append(player).ToArray();
        Random.Shared.Shuffle(players);
        var started = start(new(id, room.Settings, players, Random.Shared.Next()));
        foreach (var member in room.Players) _waiting.Remove(member);
        _rooms.Remove(id);
        return await started ? new { game = id } : new Failure("match-aborted");
    }

    internal bool Leave(string player)
    {
        if (!_waiting.Remove(player, out var id)) return false;
        var room = _rooms[id];
        room.Players.Remove(player);
        if (room.Players.Count == 0) _rooms.Remove(id);
        return true;
    }
}
