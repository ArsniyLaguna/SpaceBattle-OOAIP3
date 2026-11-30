namespace SpaceBattle.Game.Match;

/// <summary>Правила демонстрационного матча; неуточнённые значения задаются извне.</summary>
public sealed record MatchRules
{
    public int Duration { get; init; } = 120;
    public int TeamSize { get; init; } = 5;
    public int Width { get; init; } = 31;
    public int Height { get; init; } = 11;
    public int MaxHull { get; init; } = 100;
    public int MaxFuel { get; init; } = 100;
    public int MaxAmmo { get; init; } = 10;
    public int FuelPerMove { get; init; } = 2;
    public int TorpedoDamage { get; init; } = 100;
    public int? CollisionDamage { get; init; } // null: максимум прочности
    public int DeliverySeconds { get; init; } = 6;
    public int DeliveryCooldown { get; init; } = 20;
    public int MeteorInterval { get; init; } = 10;
    public int MeteorRadius { get; init; } = 1;

    public void Validate()
    {
        if (Duration < 1 || TeamSize < 1 || Width < 5 || Height < TeamSize || MaxHull < 1 ||
            MaxFuel < 1 || MaxAmmo < 1 || FuelPerMove < 1 || TorpedoDamage < 0 || CollisionDamage < 0 ||
            DeliverySeconds < 1 || DeliveryCooldown < 0 ||
            MeteorInterval < 1 || MeteorRadius < 0)
            throw new ArgumentOutOfRangeException(nameof(MatchRules), "Некорректные настройки матча.");
    }
}

public readonly record struct Cell(int X, int Y)
{
    public Cell Step(Direction direction) => direction switch
    {
        Direction.East => this with { X = X + 1 },
        Direction.South => this with { Y = Y + 1 },
        Direction.West => this with { X = X - 1 },
        Direction.North => this with { Y = Y - 1 },
        _ => throw new ArgumentOutOfRangeException(nameof(direction))
    };
}
public enum Direction { East, South, West, North }
public enum PlayerAction { Move, TurnRight, Fire, RequestSupply }
public sealed record GameEvent(int Second, string Kind, string? Player, Cell Position);
public sealed record PlayerState(string Player, int Team, Cell Position, Cell Spawn, Direction Direction, int Hull, int Fuel, int Ammo, int Kills, int Deaths, int? DeliveryAt, int SupplyReadyAt);
public sealed record PlayerResult(string Player, int Team, int Kills, int Deaths);
public sealed record MatchResult(int ScoreA, int ScoreB, IReadOnlyList<PlayerResult> Players)
{
    public int? Winner => ScoreA == ScoreB ? null : ScoreA > ScoreB ? 0 : 1;
}
