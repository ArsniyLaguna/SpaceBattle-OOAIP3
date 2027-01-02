namespace SpaceBattle.Game.Match;

public static class MatchRulesValidator
{
    public static void Validate(this MatchRules rules)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.TicksPerSecond);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.Duration);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rules.Duration, MatchRules.MaxDurationSeconds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.TeamSize);
        ArgumentOutOfRangeException.ThrowIfLessThan(rules.Width, 5);
        ArgumentOutOfRangeException.ThrowIfLessThan(rules.Height, rules.TeamSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.MaxHull);
        ArgumentOutOfRangeException.ThrowIfNotEqual(rules.MaxActionsPerPlayerPerTick, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(rules.TorpedoDamage);
        ArgumentOutOfRangeException.ThrowIfNegative(rules.ScorePerDeath);
        ArgumentOutOfRangeException.ThrowIfNegative(rules.MeteorDamage.GetValueOrDefault(), nameof(rules.MeteorDamage));
        ArgumentOutOfRangeException.ThrowIfNegative(rules.ObstacleDamage.GetValueOrDefault(), nameof(rules.ObstacleDamage));
        ArgumentOutOfRangeException.ThrowIfNegative(rules.CollisionDamage.GetValueOrDefault(), nameof(rules.CollisionDamage));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.MeteorInterval);
        ArgumentOutOfRangeException.ThrowIfNegative(rules.MeteorRadius);
        Guard.Range(Enum.IsDefined(rules.MeteorShape), nameof(rules.MeteorShape));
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
        Guard.Range(rules.InitialHullFraction <= 1 && rules.MaxHull * rules.InitialHullFraction >= 1,
            nameof(rules.InitialHullFraction));
        Guard.Range(rules.InitialFuelFraction is >= 0 and <= 1, nameof(rules.InitialFuelFraction));
        Guard.Range(rules.InitialAmmoFraction is >= 0 and <= 1, nameof(rules.InitialAmmoFraction));
    }

    private static void ValidateLimits(MatchRules rules)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rules.DeliverySeconds);
        ArgumentOutOfRangeException.ThrowIfNegative(rules.DeliveryCooldown);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rules.DeliverySeconds, int.MaxValue / rules.TicksPerSecond - rules.Duration);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rules.DeliveryCooldown, int.MaxValue / rules.TicksPerSecond - rules.Duration);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rules.TicksPerSecond, int.MaxValue / (rules.Duration + MatchRules.RespawnSeconds));

        ArgumentOutOfRangeException.ThrowIfGreaterThan(rules.MeteorInterval, int.MaxValue / rules.TicksPerSecond);

        // Один приказ может поразить сразу всю команду, как и один метеорит.
        // Широкая арифметика нужна для самой проверки предельных настроек.
        var orders = (System.Numerics.BigInteger)2 * rules.TeamSize * rules.MaxActionsPerPlayerPerTick * rules.Duration * rules.TicksPerSecond;
        var deaths = (orders + rules.Duration / rules.MeteorInterval) * rules.TeamSize;
        var largestCounter = deaths * Math.Max(1, rules.ScorePerDeath);
        Guard.Range(largestCounter <= int.MaxValue, nameof(rules.ScorePerDeath),
            "Возможное переполнение статистики матча.");
    }

    private static void ValidateGeometry(MatchRules rules)
    {
        Speed(rules.ShipSpeed, nameof(rules.ShipSpeed));
        Speed(rules.TorpedoStep(), nameof(rules.TorpedoSpeed));
        Guard.Range(rules.TurnDegrees is > 0 and <= 360, nameof(rules.TurnDegrees));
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

        static void Finite(double value, string name) => Guard.Range(double.IsFinite(value), name);
    }

    private static void ValidateSpawns(MatchRules rules)
    {
        IReadOnlyList<Cell>?[] byTeam = [rules.TeamASpawnPoints, rules.TeamBSpawnPoints];
        var specified = byTeam.OfType<IReadOnlyList<Cell>>().ToArray();
        Guard.Argument(specified.Length != 1, "Точки появления должны быть заданы для обеих команд.");
        var points = specified.SelectMany(team => team).ToArray();
        Guard.Argument(specified.All(team => team.Count == rules.TeamSize) &&
            points.All(point => point.IsOnMap(rules.Width, rules.Height)) &&
            points.Distinct().Count() == points.Length, "Некорректные точки появления.");
    }
}
