using System.Text.Json.Serialization;

namespace SpaceBattle.Game.Match;

/// <summary>Правила одного матча.</summary>
public sealed record MatchRules
{
    // Старые снимки и пошаговые симуляции используют один такт в секунду.
    public int TicksPerSecond { get; init; } = 1;
    public int Ticks(int seconds) => checked(seconds * TicksPerSecond);
    public const int MaxDurationSeconds = 20 * 60;
    internal const int RespawnSeconds = 2;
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
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MeteorDamage { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ObstacleDamage { get; init; }
    public required int? CollisionDamage { get; init; }
    public required int DeliverySeconds { get; init; }
    public required int DeliveryCooldown { get; init; }
    public required int MeteorInterval { get; init; }
    public required int MeteorRadius { get; init; }
    public required MeteorShape MeteorShape { get; init; }
    public required int MaxActionsPerPlayerPerTick { get; init; }
    public required double ShipSpeed { get; init; }
    internal double TorpedoStep() => TorpedoSpeed / TicksPerSecond;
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

    /// <summary>Верфь выставляет четыре направления. Торпеда летит по стволу, поэтому выстрел требует осевого курса.</summary>
    public bool IsAxisAligned(double heading) => Math.Abs(heading % 90) < Cell.Resolution;
    public bool HasFuelForMove(int fuel) => fuel >= FuelPerMove;
    public bool HasAmmoForShot(int ammo) => ammo >= AmmoPerShot;
    public static bool CourierAvailable(int? deliveryAt, int readyAt, int now) =>
        SupplyRefusal(deliveryAt, readyAt, now) is null;

    internal static string? SupplyRefusal(int? deliveryAt, int readyAt, int now) =>
        deliveryAt.HasValue ? "delivering" : now < readyAt ? "cooldown" : null;
}
