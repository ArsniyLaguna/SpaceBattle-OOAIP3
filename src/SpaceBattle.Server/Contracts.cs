using System.Collections.Immutable;
using System.Text.Json.Serialization;
using SpaceBattle.Configuration;

namespace SpaceBattle.Server;

public sealed record LobbyOptions(int[] TeamSizes);
public sealed record ServerOptions(int QueueCapacity, int TickMilliseconds, int[] TeamSizes,
    int InitialRating, int RatingStep, string DataDirectory, int IdleSeconds = 60, int MessageBytes = 4096, int ReconnectSeconds = 0, int? RecentResults = null,
    string MapId = MapSettings.DefaultId, int TicksPerSecond = 1);

public sealed record Profile(string Id, int Rating, Guid? LastGame = null, string Name = "");
public sealed record Settings(MatchRules Rules, IReadOnlyList<Cell> Obstacles, string MapId = MapSettings.DefaultId);
public sealed record RoomInfo(Guid Id, int Count, Settings Settings);
public sealed record Intent(string Player, PlayerAction Action);
public sealed record Receipt(int Tick, PlayerAction Action, string? Refusal);
public sealed record View(Guid Game, MatchObservation State, Receipt? Last,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GameEvent[]? Events = null);
public sealed record NewGame(Guid Id, Settings Settings, string[] Players, int Seed);
public sealed record Checkpoint(Guid Id, int Seed, MatchSnapshot State, Dictionary<string, Receipt> Last,
    Intent[]? Pending = null);
public sealed record PlayerInfo(Profile Profile, Guid? Room, Guid? Game, MatchResult? Result, Guid? AbortedGame);
public sealed record Failure(string Error);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Request(string Op, Guid? Room = null, int? Size = null,
    PlayerAction? Action = null, Guid? Game = null, int? Tick = null, RoomRules? Rules = null, int? AfterTick = null);

public interface IUserRepository
{
    Profile Register(string tokenHash, int initialRating, string? name = null);
    Profile? Find(string tokenHash);
    MatchResult? Result(Guid game);
    (Profile Profile, MatchResult? Result) LastMatch(string tokenHash)
    {
        var profile = Find(tokenHash)!;
        return (profile, Result(profile.LastGame.GetValueOrDefault()));
    }
    IReadOnlyDictionary<Guid, ImmutableArray<string>> ActiveGames { get; }
    void Begin(Guid game, string[] players);
    void Abort(Guid game);
    bool Closed(Guid game);
    void Cleaned(Guid game);
    void ReconcileSnapshots(IReadOnlySet<Guid> remaining);
    bool ContainsPlayer(string id);
    void Complete(Guid game, MatchResult result, IReadOnlyDictionary<string, int> changes);
}

public interface ICheckpoints
{
    void Save(Checkpoint checkpoint);
    // null — меняется только очередь. Пустой массив — завершён такт без команд.
    void Record(Guid id, int elapsed, string[] players, Intent[]? completed, Intent[] pending,
        Func<Checkpoint> capture) => Save(capture());
    IEnumerable<Guid> Ids();
    IEnumerable<Checkpoint> Candidates(Guid id);
    string[] Members(Guid id) => [];
    void Quarantine(Guid id);
    void Delete(Guid id);
}
