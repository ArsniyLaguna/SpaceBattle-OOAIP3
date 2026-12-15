namespace SpaceBattle.Game.Match;

public static class MatchRulesValidator
{
    public static void Validate(this MatchRules rules)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.Duration);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.TeamSize);
        ArgumentOutOfRangeException.ThrowIfLessThan(rules.Width, 5);
        ArgumentOutOfRangeException.ThrowIfLessThan(rules.Height, rules.TeamSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.MaxHull);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.MaxActionsPerPlayerPerTick);
        ArgumentOutOfRangeException.ThrowIfNegative(rules.TorpedoDamage);
        ArgumentOutOfRangeException.ThrowIfNegative(rules.ScorePerDeath);
        if (rules.CollisionDamage < 0) throw new ArgumentOutOfRangeException(nameof(rules.CollisionDamage));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.MeteorInterval);
        ArgumentOutOfRangeException.ThrowIfNegative(rules.MeteorRadius);
        if (!Enum.IsDefined(rules.MeteorShape)) throw new ArgumentOutOfRangeException(nameof(rules.MeteorShape));
        ArgumentOutOfRangeException.ThrowIfNegative(rules.SpawnInset);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rules.SpawnInset, rules.Width / 2);
        ValidateResources(rules);
        ValidateLimits(rules);
        ValidateGeometry(rules);
        ValidateSpawns(rules);
    }

    private static void ValidateResources(MatchRules rules)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.MaxAmmo);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.MaxFuel);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.AmmoPerShot);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.FuelPerMove);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rules.AmmoPerShot, rules.MaxAmmo);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rules.FuelPerMove, rules.MaxFuel);
        if (!(rules.InitialHullFraction <= 1 && rules.MaxHull * rules.InitialHullFraction >= 1))
            throw new ArgumentOutOfRangeException(nameof(rules.InitialHullFraction));
        if (!(rules.InitialFuelFraction >= 0 && rules.InitialFuelFraction <= 1))
            throw new ArgumentOutOfRangeException(nameof(rules.InitialFuelFraction));
        if (!(rules.InitialAmmoFraction >= 0 && rules.InitialAmmoFraction <= 1))
            throw new ArgumentOutOfRangeException(nameof(rules.InitialAmmoFraction));
    }

    private static void ValidateLimits(MatchRules rules)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.DeliverySeconds);
        ArgumentOutOfRangeException.ThrowIfNegative(rules.DeliveryCooldown);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rules.DeliverySeconds, int.MaxValue - rules.Duration);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rules.DeliveryCooldown, int.MaxValue - rules.Duration);

        // Один приказ может поразить сразу всю команду, как и один метеорит.
        // Широкая арифметика нужна для самой проверки предельных настроек.
        var orders = (System.Numerics.BigInteger)2 * rules.TeamSize * rules.MaxActionsPerPlayerPerTick * rules.Duration;
        var deaths = (orders + rules.Duration / rules.MeteorInterval) * rules.TeamSize;
        if (deaths > int.MaxValue || deaths * rules.ScorePerDeath > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(rules.ScorePerDeath), "Возможное переполнение статистики матча.");
    }

    private static void ValidateGeometry(MatchRules rules)
    {
        if (!double.IsFinite(rules.ShipSpeed) || rules.ShipSpeed < Cell.Resolution)
            throw new ArgumentOutOfRangeException(nameof(rules.ShipSpeed));
        if (!double.IsFinite(rules.TorpedoSpeed) || rules.TorpedoSpeed < Cell.Resolution)
            throw new ArgumentOutOfRangeException(nameof(rules.TorpedoSpeed));
        if (!(rules.TurnDegrees > 0 && rules.TurnDegrees <= 360)) throw new ArgumentOutOfRangeException(nameof(rules.TurnDegrees));
        if (!double.IsFinite(rules.ShipRadius) || rules.ShipRadius <= 0) throw new ArgumentOutOfRangeException(nameof(rules.ShipRadius));
        if (!double.IsFinite(rules.ObstacleRadius) || rules.ObstacleRadius <= 0) throw new ArgumentOutOfRangeException(nameof(rules.ObstacleRadius));
        if (!double.IsFinite(rules.TeamAInitialHeadingDegrees)) throw new ArgumentOutOfRangeException(nameof(rules.TeamAInitialHeadingDegrees));
        if (!double.IsFinite(rules.TeamBInitialHeadingDegrees)) throw new ArgumentOutOfRangeException(nameof(rules.TeamBInitialHeadingDegrees));
    }

    private static void ValidateSpawns(MatchRules rules)
    {
        if ((rules.TeamASpawnPoints is null) != (rules.TeamBSpawnPoints is null))
            throw new ArgumentException("Точки появления должны быть заданы для обеих команд.");
        if (rules.TeamASpawnPoints is not null && rules.TeamBSpawnPoints is not null)
        {
            var points = rules.TeamASpawnPoints.Concat(rules.TeamBSpawnPoints).ToArray();
            if (rules.TeamASpawnPoints.Count != rules.TeamSize || rules.TeamBSpawnPoints.Count != rules.TeamSize ||
                points.Any(p => p.IsOutside(rules.Width, rules.Height)) ||
                points.Distinct().Count() != points.Length)
                throw new ArgumentException("Некорректные точки появления.");
        }
    }
}
