namespace SpaceBattle.Game.Match;

/// <summary>Определяет область поражения метеорита и передаёт урон обработчику.</summary>
internal sealed class MeteorService(MatchWorld world, IDamageService damage)
{
    public void Apply(Cell center)
    {
        if (world.Outside(center)) throw new InvalidOperationException("Точка метеорита за пределами карты.");
        world.Log("meteor", null, center);
        var targets = world.Ships.Values.Where(s => Math.Abs((long)s.Position.X - center.X) <= world.Rules.MeteorRadius && Math.Abs((long)s.Position.Y - center.Y) <= world.Rules.MeteorRadius).ToArray();
        foreach (var target in targets) damage.Apply(target, world.Rules.MaxHull, null);
    }
}
