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
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Duration);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(TeamSize);
        ArgumentOutOfRangeException.ThrowIfLessThan(Width, 5);
        ArgumentOutOfRangeException.ThrowIfLessThan(Height, TeamSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxHull);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxActionsPerPlayerPerTick);
        ArgumentOutOfRangeException.ThrowIfNegative(TorpedoDamage);
        ArgumentOutOfRangeException.ThrowIfNegative(ScorePerDeath);
        if (CollisionDamage < 0) throw new ArgumentOutOfRangeException(nameof(CollisionDamage));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MeteorInterval);
        ArgumentOutOfRangeException.ThrowIfNegative(MeteorRadius);
        if (!Enum.IsDefined(MeteorShape)) throw new ArgumentOutOfRangeException(nameof(MeteorShape));
        ArgumentOutOfRangeException.ThrowIfNegative(SpawnInset);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(SpawnInset, Width / 2);
        ValidateResources();
        ValidateLimits();
        ValidateGeometry();
        ValidateSpawns();
    }

    private void ValidateResources()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxAmmo);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxFuel);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(AmmoPerShot);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(FuelPerMove);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(AmmoPerShot, MaxAmmo);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(FuelPerMove, MaxFuel);
        if (!(InitialHullFraction <= 1 && MaxHull * InitialHullFraction >= 1))
            throw new ArgumentOutOfRangeException(nameof(InitialHullFraction));
        if (!(InitialFuelFraction >= 0 && InitialFuelFraction <= 1))
            throw new ArgumentOutOfRangeException(nameof(InitialFuelFraction));
        if (!(InitialAmmoFraction >= 0 && InitialAmmoFraction <= 1))
            throw new ArgumentOutOfRangeException(nameof(InitialAmmoFraction));
    }

    private void ValidateLimits()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(DeliverySeconds);
        ArgumentOutOfRangeException.ThrowIfNegative(DeliveryCooldown);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(DeliverySeconds, int.MaxValue - Duration);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(DeliveryCooldown, int.MaxValue - Duration);

        // Один приказ может поразить сразу всю команду, как и один метеорит.
        // Широкая арифметика нужна для самой проверки предельных настроек.
        var orders = (System.Numerics.BigInteger)2 * TeamSize * MaxActionsPerPlayerPerTick * Duration;
        var deaths = (orders + Duration / MeteorInterval) * TeamSize;
        if (deaths > int.MaxValue || deaths * ScorePerDeath > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(ScorePerDeath), "Возможное переполнение статистики матча.");
    }

    private void ValidateGeometry()
    {
        if (!double.IsFinite(ShipSpeed) || ShipSpeed < Cell.Resolution)
            throw new ArgumentOutOfRangeException(nameof(ShipSpeed));
        if (!double.IsFinite(TorpedoSpeed) || TorpedoSpeed < Cell.Resolution)
            throw new ArgumentOutOfRangeException(nameof(TorpedoSpeed));
        if (!(TurnDegrees > 0 && TurnDegrees <= 360)) throw new ArgumentOutOfRangeException(nameof(TurnDegrees));
        if (!double.IsFinite(ShipRadius) || ShipRadius <= 0) throw new ArgumentOutOfRangeException(nameof(ShipRadius));
        if (!double.IsFinite(ObstacleRadius) || ObstacleRadius <= 0) throw new ArgumentOutOfRangeException(nameof(ObstacleRadius));
        if (!double.IsFinite(TeamAInitialHeadingDegrees)) throw new ArgumentOutOfRangeException(nameof(TeamAInitialHeadingDegrees));
        if (!double.IsFinite(TeamBInitialHeadingDegrees)) throw new ArgumentOutOfRangeException(nameof(TeamBInitialHeadingDegrees));
    }

    private void ValidateSpawns()
    {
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

public enum MeteorShape { Square, Circle }
public sealed record GameEvent(int Second, string Kind, string? Player, Cell Position);
public sealed record PlayerState(string Player, int Team, Cell Position, Cell Spawn, double HeadingDegrees, int Hull, int Fuel, int Ammo, int Kills, int Deaths, int? DeliveryAt, int SupplyReadyAt);
public sealed record PlayerResult(string Player, int Team, int Kills, int Deaths);
public sealed record MatchResult(int ScoreA, int ScoreB, IReadOnlyList<PlayerResult> Players)
{
    public int? Winner => ScoreA == ScoreB ? null : ScoreA > ScoreB ? 0 : 1;
}
