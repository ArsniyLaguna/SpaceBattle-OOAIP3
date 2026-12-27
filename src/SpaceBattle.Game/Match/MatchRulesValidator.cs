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
        ArgumentOutOfRangeException.ThrowIfNotEqual(rules.MaxActionsPerPlayerPerTick, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(rules.TorpedoDamage);
        ArgumentOutOfRangeException.ThrowIfNegative(rules.ScorePerDeath);
        ArgumentOutOfRangeException.ThrowIfNegative(rules.CollisionDamage.GetValueOrDefault(), nameof(rules.CollisionDamage));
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
        Fraction(rules.InitialFuelFraction, nameof(rules.InitialFuelFraction));
        Fraction(rules.InitialAmmoFraction, nameof(rules.InitialAmmoFraction));

        static void Fraction(double value, string name)
        {
            if (!(value >= 0 && value <= 1)) throw new ArgumentOutOfRangeException(name);
        }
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
        Speed(rules.ShipSpeed, nameof(rules.ShipSpeed));
        Speed(rules.TorpedoSpeed, nameof(rules.TorpedoSpeed));
        if (!(rules.TurnDegrees > 0 && rules.TurnDegrees <= 360)) throw new ArgumentOutOfRangeException(nameof(rules.TurnDegrees));
        Radius(rules.ShipRadius, nameof(rules.ShipRadius));
        Radius(rules.ObstacleRadius, nameof(rules.ObstacleRadius));
        Finite(rules.TeamAInitialHeadingDegrees, nameof(rules.TeamAInitialHeadingDegrees));
        Finite(rules.TeamBInitialHeadingDegrees, nameof(rules.TeamBInitialHeadingDegrees));

        static void Speed(double value, string name)
        {
            Finite(value, name);
            ArgumentOutOfRangeException.ThrowIfLessThan(value, Cell.Resolution, name);
        }

        static void Radius(double value, string name)
        {
            Finite(value, name);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, name);
        }

        static void Finite(double value, string name)
        {
            if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(name);
        }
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
