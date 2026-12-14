namespace SpaceBattle.Game.Match;

/// <summary>Принимает приказы одного такта и выполняет их в порядке поступления.</summary>
internal sealed class OrderProcessor(MatchWorld world, MatchActionFactory actions)
{
    private readonly List<(MatchShip Ship, PlayerAction Action)> _orders = [];
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);

    public void Submit(string player, PlayerAction action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(player);
        if (!world.Ships.TryGetValue(player, out var ship)) throw new KeyNotFoundException("Игрок не участвует в матче.");
        if (!Enum.IsDefined(action)) throw new ArgumentOutOfRangeException(nameof(action));
        var count = _counts.GetValueOrDefault(player);
        if (count >= world.Rules.MaxActionsPerPlayerPerTick)
            throw new InvalidOperationException("Достигнут лимит команд игрока на такт.");
        _orders.Add((ship, action));
        _counts[player] = count + 1;
    }

    public void Execute()
    {
        var macro = new MacroCommand(_orders.Select(order => actions.Create(order.Ship, order.Action)));
        macro.Execute();
        _orders.Clear();
        _counts.Clear();
    }
}
