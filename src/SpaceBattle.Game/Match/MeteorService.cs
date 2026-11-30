namespace SpaceBattle.Game.Match;

/// <summary>Определяет область поражения метеорита и передаёт урон обработчику.</summary>
internal sealed class MeteorService(MatchWorld world, IDamageService damage)
{
    public void Apply(Cell center)
    {
        if (world.Outside(center)) throw new InvalidOperationException("Точка метеорита за пределами карты.");
        world.Log("meteor", null, center);
        var targets = world.Ships.Values.Where(s => InRange(s.Position, center)).ToArray();
        foreach (var target in targets) damage.Apply(target, world.Rules.MaxHull, null);
    }
    private bool InRange(Cell position, Cell center)
    {
        var dx = Math.Abs(position.X - center.X);
        var dy = Math.Abs(position.Y - center.Y);
        var radius = world.Rules.MeteorRadius;
        return world.Rules.MeteorShape switch
        {
            MeteorShape.Square => dx <= radius && dy <= radius,
            MeteorShape.Circle => dx * dx + dy * dy <= (double)radius * radius,
            _ => throw new InvalidOperationException("Неизвестная форма области метеорита.")
        };
    }
}
