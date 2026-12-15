namespace SpaceBattle.Game.Match;

/// <summary>Принимает приказы одного такта и выполняет их в порядке поступления.</summary>
internal sealed class OrderProcessor(MatchWorld world, MatchActionFactory actions)
{
    private readonly List<(MatchShip Ship, PlayerAction Action)> _orders = [];
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);

    public void Submit(string player, PlayerAction action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(player);
        var ship = world.FindShip(player);
        if (!Enum.IsDefined(action)) throw new ArgumentOutOfRangeException(nameof(action));
        var count = _counts.GetValueOrDefault(player);
        if (count >= world.Rules.MaxActionsPerPlayerPerTick)
            throw new InvalidOperationException("Достигнут лимит команд игрока на такт.");
        _orders.Add((ship, action));
        _counts[player] = count + 1;
    }

    private sealed class Tracked(MatchShip ship, ICommand command) : ICommand
    {
        public void Execute()
        {
            ship.BeginAction();
            command.Execute();
        }
    }

    public void Execute()
    {
        var macro = new MacroCommand(_orders.Select(order => new Tracked(order.Ship, actions.Create(order.Ship, order.Action))));
        macro.Execute();
        _orders.Clear();
        _counts.Clear();
    }
}
