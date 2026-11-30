namespace SpaceBattle.Game;

public readonly record struct Position(int X, int Y);

public sealed class Ship(Position position, Position velocity) : IMovable
{
    public Position Position { get; private set; } = position;
    public Position Velocity { get; } = velocity;

    public void Move() => Position = new(Position.X + Velocity.X, Position.Y + Velocity.Y);
}

public interface IMovable { void Move(); }
public interface ICommand { void Execute(); }
