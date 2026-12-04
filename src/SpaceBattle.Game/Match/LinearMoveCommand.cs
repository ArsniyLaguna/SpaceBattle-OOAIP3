namespace SpaceBattle.Game.Match;

/// <summary>Минимальная роль объекта с положением и скоростью за один игровой шаг.</summary>
public interface ILinearMovable
{
    Cell Position { get; set; }
    Cell Velocity { get; }
}

/// <summary>Изменяет положение на вектор скорости; правила допуска движения проверяются отдельно.</summary>
public sealed class LinearMoveCommand : ICommand
{
    private readonly ILinearMovable _target;
    public LinearMoveCommand(ILinearMovable target) => _target = target ?? throw new ArgumentNullException(nameof(target));
    public void Execute() => _target.Position = _target.Position.Add(_target.Velocity);
}
