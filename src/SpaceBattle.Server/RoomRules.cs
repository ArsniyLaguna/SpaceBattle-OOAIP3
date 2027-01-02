using System.Text.Json.Serialization;

namespace SpaceBattle.Server;

// Разрешённые параметры комнаты. Карта, состав и частота часов задаются сервером.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RoomRules(
    int? Duration = null, int? MaxHull = null, int? MaxFuel = null, int? MaxAmmo = null,
    int? FuelPerMove = null, int? AmmoPerShot = null, int? ScorePerDeath = null,
    int? TorpedoDamage = null, int? CollisionDamage = null, int? MeteorDamage = null, int? ObstacleDamage = null,
    int? DeliverySeconds = null, int? DeliveryCooldown = null, int? MeteorInterval = null, int? MeteorRadius = null,
    MeteorShape? MeteorShape = null, double? ShipSpeed = null, double? TorpedoSpeed = null,
    double? InitialHullFraction = null, double? InitialFuelFraction = null, double? InitialAmmoFraction = null)
{
    internal Settings Apply(Settings defaults)
    {
        var r = defaults.Rules;
        var rules = r with
        {
            Duration = Duration ?? r.Duration,
            MaxHull = MaxHull ?? r.MaxHull,
            MaxFuel = MaxFuel ?? r.MaxFuel,
            MaxAmmo = MaxAmmo ?? r.MaxAmmo,
            FuelPerMove = FuelPerMove ?? r.FuelPerMove,
            AmmoPerShot = AmmoPerShot ?? r.AmmoPerShot,
            ScorePerDeath = ScorePerDeath ?? r.ScorePerDeath,
            TorpedoDamage = TorpedoDamage ?? r.TorpedoDamage,
            CollisionDamage = CollisionDamage ?? r.CollisionDamage,
            MeteorDamage = MeteorDamage ?? r.MeteorDamage,
            ObstacleDamage = ObstacleDamage ?? r.ObstacleDamage,
            DeliverySeconds = DeliverySeconds ?? r.DeliverySeconds,
            DeliveryCooldown = DeliveryCooldown ?? r.DeliveryCooldown,
            MeteorInterval = MeteorInterval ?? r.MeteorInterval,
            MeteorRadius = MeteorRadius ?? r.MeteorRadius,
            MeteorShape = MeteorShape ?? r.MeteorShape,
            ShipSpeed = ShipSpeed ?? r.ShipSpeed,
            TorpedoSpeed = TorpedoSpeed ?? r.TorpedoSpeed,
            InitialHullFraction = InitialHullFraction ?? r.InitialHullFraction,
            InitialFuelFraction = InitialFuelFraction ?? r.InitialFuelFraction,
            InitialAmmoFraction = InitialAmmoFraction ?? r.InitialAmmoFraction
        };
        rules.Validate();
        return defaults with { Rules = rules };
    }
}
