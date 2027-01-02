namespace SpaceBattle.Game.Match;

/// <summary>Определяет область поражения метеорита и передаёт урон обработчику.</summary>
internal sealed class MeteorService(MatchWorld world, IDamageService damage)
{
    private static readonly IReadOnlyDictionary<MeteorShape, Func<double, double, int, bool>> Shapes =
        new Dictionary<MeteorShape, Func<double, double, int, bool>>
        {
            [MeteorShape.Square] = (dx, dy, radius) => dx <= radius && dy <= radius,
            [MeteorShape.Circle] = (dx, dy, radius) => dx * dx + dy * dy <= (double)radius * radius
        };

    private readonly Func<double, double, int, bool> _contains = Shapes[world.Rules.MeteorShape];

    public void Apply(Cell center)
    {
        Guard.State(!world.Map.Outside(center), "Точка метеорита за пределами карты.");
        world.LastMeteor = new MeteorImpact(world.Elapsed, center);
        world.Log("meteor", null, center);
        var targets = world.Ships.Where(s => InRange(s.Position, center)).ToArray();
        foreach (var target in targets) damage.Apply(target, world.Rules.MeteorDamage ?? world.Rules.MaxHull, null);
    }
    private bool InRange(Cell position, Cell center)
    {
        var dx = Math.Abs(position.X - center.X);
        var dy = Math.Abs(position.Y - center.Y);
        return _contains(dx, dy, world.Rules.MeteorRadius);
    }
}
