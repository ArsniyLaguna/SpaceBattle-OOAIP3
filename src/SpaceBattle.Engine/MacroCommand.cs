namespace SpaceBattle.Engine;

/// <summary>Выполняет последовательность команд; ошибка останавливает последующие шаги.</summary>
public sealed class MacroCommand : ICommand
{
    private readonly ICommand[] _steps;

    public MacroCommand(IEnumerable<ICommand> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        _steps = steps.ToArray();
        if (Array.Exists(_steps, step => step is null))
            throw new ArgumentException("Команда не может быть пустой.", nameof(steps));
    }

    public void Execute()
    {
        foreach (var step in _steps) step.Execute();
    }
}
