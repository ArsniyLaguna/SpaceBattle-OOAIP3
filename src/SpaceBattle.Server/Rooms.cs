namespace SpaceBattle.Server;

// Все изменения выполняются только в общей очереди.
internal sealed class Rooms
{
    internal sealed record Room(Guid Id, Settings Settings)
    {
        internal HashSet<string> Members { get; } = [];
    }
    private readonly Dictionary<Guid, Room> _rooms = [];

    // Комната существует, пока на неё ссылается хотя бы один игрок.
    private readonly Dictionary<string, Room> _waiting = [];
    internal Guid? Current(string player) => _waiting.FindId(player, static room => room.Id);
    internal bool Contains(string player) => _waiting.ContainsKey(player);
    internal Room? Find(Guid id) => _rooms.GetValueOrDefault(id);
    internal RoomInfo[] List() => _rooms.Values
        .Select(room => new RoomInfo(room.Id, room.Members.Count, room.Settings)).ToArray();

    internal Guid Create(string player, Settings settings)
    {
        var room = new Room(Guid.NewGuid(), settings);
        _waiting.Add(player, room);
        room.Members.Add(player);
        _rooms.Add(room.Id, room);
        return room.Id;
    }

    internal Task<object> Join(Room room, string player, Func<NewGame, Task<object>> start)
    {
        var members = room.Members;
        if (members.Count + 1 < 2 * room.Settings.Rules.TeamSize)
        {
            _waiting.Add(player, room);
            members.Add(player);
            return CommandRouter.Reply(new { room = room.Id });
        }
        // Заполненная комната закрывается и при отмене запуска.
        string[] players = [.. members, player];
        Random.Shared.Shuffle(players);
        var started = start(new(room.Id, room.Settings, players, Random.Shared.Next()));
        foreach (var member in members) _waiting.Remove(member);
        _rooms.Remove(room.Id);
        return started;
    }

    internal bool Leave(string player)
    {
        if (!_waiting.Remove(player, out var room)) return false;
        room.Members.Remove(player);
        if (room.Members.Count == 0) _rooms.Remove(room.Id);
        return true;
    }
}
