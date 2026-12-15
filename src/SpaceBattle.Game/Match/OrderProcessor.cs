namespace SpaceBattle.Game.Match;

/// <summary>Принимает приказы одного такта и выполняет их в порядке поступления.</summary>
internal sealed class OrderProcessor(MatchWorld world, MatchActionFactory actions)
{
    private readonly List<(MatchShip Ship, PlayerAction Action)> _orders = [];
    private readonly HashSet<string> _submitted = new(StringComparer.Ordinal);
    public bool HasOrders => _orders.Count != 0;

    public void Submit(string player, PlayerAction action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(player);
        var ship = world.FindShip(player);
        if (!Enum.IsDefined(action)) throw new ArgumentOutOfRangeException(nameof(action));
        if (!_submitted.Add(player))
            throw new InvalidOperationException("Достигнут лимит команд игрока на такт.");
        _orders.Add((ship, action));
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
        _submitted.Clear();
    }
}
