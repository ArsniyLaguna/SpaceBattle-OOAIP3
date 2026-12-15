using System.Text.Json.Serialization;

namespace SpaceBattle.Server;

public sealed record ServerOptions(int QueueCapacity, int TickMilliseconds, int[] TeamSizes,
    int InitialRating, int RatingStep, string DataDirectory);

public sealed record Profile(string Id, int Rating, Guid? LastGame = null);
public sealed record Settings(MatchRules Rules, IReadOnlyList<Cell> Obstacles);
public sealed record RoomInfo(Guid Id, int Count, Settings Settings);
public sealed record Intent(string Player, PlayerAction Action);
public sealed record Receipt(int Tick, PlayerAction Action, string? Refusal);
public sealed record View(Guid Game, MatchObservation State, Receipt? Last);
public sealed record Replay(Guid Id, Settings Settings, string[] Players, int Seed, List<Intent[]> Ticks);
public sealed record Failure(string Error);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Request(string Op, Guid? Room = null, int? Size = null,
    PlayerAction? Action = null, Guid? Game = null, int? Tick = null);

public interface IUserRepository
{
    Profile Register(string tokenHash, int initialRating);
    Profile? Find(string tokenHash);
    MatchResult? Result(Guid game);
    void Complete(Guid game, MatchResult result, IReadOnlyDictionary<string, int> changes);
}

public interface ICheckpoints
{
    void Save(Replay replay);
    IEnumerable<Replay> Load();
    void Delete(Guid id);
}
