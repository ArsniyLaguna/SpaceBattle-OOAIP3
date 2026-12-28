namespace SpaceBattle.Server;

// Все изменения выполняются только в общей очереди.
internal sealed class Rooms
{
    internal sealed record Room(Guid Id, Settings Settings);

    // Комната существует, пока на неё ссылается хотя бы один игрок.
    private readonly Dictionary<string, Room> _waiting = [];
    internal Guid? Current(string player) => _waiting.FindId(player, static room => room.Id);
    internal bool Contains(string player) => _waiting.ContainsKey(player);
    internal Room? Find(Guid id) => _waiting.Values.FirstOrDefault(room => room.Id == id);
    internal RoomInfo[] List() => _waiting.Values.GroupBy(room => room.Id)
        .Select(group => new RoomInfo(group.Key, group.Count(), group.First().Settings)).ToArray();

    internal Guid Create(string player, Settings settings)
    {
        var room = new Room(Guid.NewGuid(), settings);
        _waiting.Add(player, room);
        return room.Id;
    }

    internal Task<object> Join(Room room, string player, Func<NewGame, Task<object>> start)
    {
        var members = _waiting.Where(pair => pair.Value.Id == room.Id).Select(pair => pair.Key).ToArray();
        if (members.Length + 1 < 2 * room.Settings.Rules.TeamSize)
        {
            _waiting.Add(player, room);
            return CommandRouter.Reply(new { room = room.Id });
        }
        // Заполненная комната закрывается и при отмене запуска.
        string[] players = [.. members, player];
        Random.Shared.Shuffle(players);
        var started = start(new(room.Id, room.Settings, players, Random.Shared.Next()));
        foreach (var member in members) _waiting.Remove(member);
        return started;
    }

    internal bool Leave(string player) => _waiting.Remove(player);
}
