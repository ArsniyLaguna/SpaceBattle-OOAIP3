namespace SpaceBattle.Game.Match;

public static class MeteorSequence
{
    // Два значения на метеорит. Восстанавливаем только позицию в последовательности Random.
    public static Func<int, Cell> Create(MatchRules rules, int seed, int elapsed = 0)
    {
        Guard.Data(elapsed >= 0 && elapsed <= rules.Ticks(rules.Duration) && rules.MeteorInterval > 0, "Некорректное время матча.");
        var random = new Random(seed);
        Cell Next(int _) => new(random.Next(rules.Width), random.Next(rules.Height));
        for (var i = 0; i < elapsed / rules.Ticks(rules.MeteorInterval); i++) Next(0);
        return Next;
    }
}
