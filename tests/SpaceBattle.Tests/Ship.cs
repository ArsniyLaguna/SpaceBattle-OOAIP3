using SpaceBattle.Game;

namespace SpaceBattle.Tests;

internal readonly record struct Position(int X, int Y);

internal sealed class Ship(Position position, Position velocity) : IMovable
{
    public Position Position { get; private set; } = position;
    public Position Velocity { get; } = velocity;

    public void Move() => Position = new(Position.X + Velocity.X, Position.Y + Velocity.Y);
}
