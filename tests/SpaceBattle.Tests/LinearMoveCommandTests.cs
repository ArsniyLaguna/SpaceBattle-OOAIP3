using SpaceBattle.Game;
using SpaceBattle.Game.Match;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class LinearMoveCommandTests
{
    private sealed class Body(Cell position, Cell velocity) : ILinearMovable
    {
        public Cell Position { get; set; } = position;
        public Cell Velocity { get; } = velocity;
    }

    private sealed class BrokenBody : ILinearMovable
    {
        public Cell Position { get => throw new InvalidOperationException("позиция недоступна"); set { } }
        public Cell Velocity => new(1, 0);
    }

    [Fact]
    public void MovesOnlyTheSuppliedObjectByItsVelocity()
    {
        var target = new Body(new Cell(12, 5), new Cell(-2, 4));
        var other = new Body(new Cell(3, 7), new Cell(1, 1));
        ICommand command = new LinearMoveCommand(target);
        command.Execute();
        Assert.Equal(new Cell(10, 9), target.Position);
        Assert.Equal(new Cell(3, 7), other.Position);
    }

    [Fact]
    public void CommandPropagatesInaccessiblePositionAndRejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => new LinearMoveCommand(null!));
        Assert.Throws<InvalidOperationException>(() => new LinearMoveCommand(new BrokenBody()).Execute());
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(45, 1)]
    [InlineData(90, 2.5)]
    [InlineData(225, 0.3)]
    public void VelocityAndPositionMatchExistingStepFormula(double heading, double speed)
    {
        var start = new Cell(2.4, 3.2);
        var body = new Body(start, Cell.Velocity(heading, speed));
        new LinearMoveCommand(body).Execute();
        var radians = heading * Math.PI / 180;
        var expected = new Cell(Math.Round(start.X + Math.Cos(radians) * speed, 12),
            Math.Round(start.Y + Math.Sin(radians) * speed, 12));
        Assert.Equal(expected, body.Position);
        Assert.Equal(expected, start.Step(heading, speed));
    }
}
