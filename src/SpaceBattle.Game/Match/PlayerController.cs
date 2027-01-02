namespace SpaceBattle.Game.Match;

/// <summary>Снимок матча для вызывающей программы; не является снимком восстановления.</summary>
public sealed record MatchObservation(
    int Elapsed,
    int ScoreA,
    int ScoreB,
    IReadOnlyList<PlayerState> Players,
    IReadOnlyList<TorpedoState> Torpedoes,
    MatchRules Rules,
    IReadOnlyList<Cell> Obstacles,
    MatchResult? Result,
    MeteorImpact? LastMeteor = null);

public sealed record MeteorImpact(int Tick, Cell Center);

public sealed record TorpedoState(string Owner, Cell Position, double HeadingDegrees);

/// <summary>Контракт стратегии игрока: состояние и его идентификатор → игровой приказ.</summary>
public interface IPlayerController
{
    PlayerAction Decide(string player, MatchObservation observation);
}
