namespace SpaceBattle.Game.Match;

/// <summary>Правила демонстрационного матча; неуточнённые значения задаются извне.</summary>
public sealed record MatchRules
{
    public required int Duration { get; init; }
    public required int TeamSize { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required int MaxHull { get; init; }
    public required int MaxFuel { get; init; }
    public required int MaxAmmo { get; init; }
    public required int FuelPerMove { get; init; }
    public required int TorpedoDamage { get; init; }
    public required int AmmoPerShot { get; init; }
    public required int ScorePerDeath { get; init; }
    public required double InitialHullFraction { get; init; }
    public required int? CollisionDamage { get; init; }
    public required int DeliverySeconds { get; init; }
    public required int DeliveryCooldown { get; init; }
    public required int MeteorInterval { get; init; }
    public required int MeteorRadius { get; init; }
    public required MeteorShape MeteorShape { get; init; }
    public required int MaxActionsPerPlayerPerTick { get; init; }
    public required double ShipSpeed { get; init; }
    public required double TorpedoSpeed { get; init; }
    public required double TurnDegrees { get; init; }
    public required double ShipRadius { get; init; }
    public required double ObstacleRadius { get; init; }
    public required int SpawnInset { get; init; }
    private readonly IReadOnlyList<Cell>? _spawnA;
    public required IReadOnlyList<Cell>? TeamASpawnPoints
    {
        get => _spawnA;
        init => _spawnA = value?.ToList().AsReadOnly();
    }
    private readonly IReadOnlyList<Cell>? _spawnB;
    public required IReadOnlyList<Cell>? TeamBSpawnPoints
    {
        get => _spawnB;
        init => _spawnB = value?.ToList().AsReadOnly();
    }
    public required double InitialFuelFraction { get; init; }
    public required double InitialAmmoFraction { get; init; }
    public required double TeamAInitialHeadingDegrees { get; init; }
    public required double TeamBInitialHeadingDegrees { get; init; }

    public void Validate()
    {
        if (Duration < 1 || TeamSize < 1 || Width < 5 || Height < TeamSize || MaxHull < 1 ||
            MaxFuel < 1 || MaxAmmo < 1 || FuelPerMove < 1 || TorpedoDamage < 0 || AmmoPerShot < 1 || ScorePerDeath < 0 || CollisionDamage < 0 ||
            !double.IsFinite(InitialHullFraction) || InitialHullFraction <= 0 || InitialHullFraction > 1 ||
            Math.Floor(MaxHull * InitialHullFraction) < 1 ||
            DeliverySeconds < 1 || DeliveryCooldown < 0 ||
            MeteorInterval < 1 || MeteorRadius < 0 || !Enum.IsDefined(MeteorShape) || MaxActionsPerPlayerPerTick < 1 || SpawnInset < 0 || SpawnInset >= Width / 2 ||
            !double.IsFinite(ShipSpeed) || ShipSpeed <= 0 || !double.IsFinite(TorpedoSpeed) || TorpedoSpeed <= 0 ||
            !double.IsFinite(TurnDegrees) || TurnDegrees <= 0 || TurnDegrees > 360 ||
            !double.IsFinite(ShipRadius) || ShipRadius <= 0 || !double.IsFinite(ObstacleRadius) || ObstacleRadius <= 0 ||
            !double.IsFinite(InitialFuelFraction) || InitialFuelFraction < 0 || InitialFuelFraction > 1 ||
            !double.IsFinite(InitialAmmoFraction) || InitialAmmoFraction < 0 || InitialAmmoFraction > 1 ||
            !double.IsFinite(TeamAInitialHeadingDegrees) || !double.IsFinite(TeamBInitialHeadingDegrees))
            throw new ArgumentOutOfRangeException(nameof(MatchRules), "Некорректные настройки матча.");
        if ((TeamASpawnPoints is null) != (TeamBSpawnPoints is null))
            throw new ArgumentException("Точки появления должны быть заданы для обеих команд.");
        if (TeamASpawnPoints is not null && TeamBSpawnPoints is not null)
        {
            var points = TeamASpawnPoints.Concat(TeamBSpawnPoints).ToArray();
            if (TeamASpawnPoints.Count != TeamSize || TeamBSpawnPoints.Count != TeamSize ||
                points.Any(p => p.IsOutside(Width, Height)) ||
                points.Distinct().Count() != points.Length)
                throw new ArgumentException("Некорректные точки появления.");
        }
    }
}

/// <summary>Координаты с дробной частью. Угол: 0° вправо, 90° вниз.</summary>
public readonly record struct Cell(double X, double Y)
{
    internal bool IsOutside(int width, int height) =>
        !double.IsFinite(X) || !double.IsFinite(Y) || X < 0 || Y < 0 || X > width - 1 || Y > height - 1;

    public static Cell Velocity(double degrees, double distance)
    {
        var radians = degrees * Math.PI / 180.0;
        return new Cell(Math.Cos(radians) * distance, Math.Sin(radians) * distance);
    }

    public Cell Add(Cell velocity)
    {
        // Округление устраняет ошибки представления для кратных 90° направлений.
        return new Cell(Math.Round(X + velocity.X, 12), Math.Round(Y + velocity.Y, 12));
    }

    public Cell Step(double degrees, double distance) => Add(Velocity(degrees, distance));
}
public enum MeteorShape { Square, Circle }
public sealed record GameEvent(int Second, string Kind, string? Player, Cell Position);
public sealed record PlayerState(string Player, int Team, Cell Position, Cell Spawn, double HeadingDegrees, int Hull, int Fuel, int Ammo, int Kills, int Deaths, int? DeliveryAt, int SupplyReadyAt);
public sealed record PlayerResult(string Player, int Team, int Kills, int Deaths);
public sealed record MatchResult(int ScoreA, int ScoreB, IReadOnlyList<PlayerResult> Players)
{
    public int? Winner => ScoreA == ScoreB ? null : ScoreA > ScoreB ? 0 : 1;
}
