using SpaceBattle.Game;
using SpaceBattle.Game.Generated;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class MacroCommandTests
{
    private sealed class Step(Action action) : ICommand { public void Execute() => action(); }

    [Fact]
    public void ExecutesGeneratedCommandsInOrderAndSnapshotsInput()
    {
        var ship = new Ship(new(0, 0), new(2, 1));
        var seen = new List<Position>();
        var steps = new List<ICommand> { MoveRegistration.Create(ship), new Step(() => seen.Add(ship.Position)), MoveRegistration.Create(ship) };
        var macro = new MacroCommand(steps);
        steps.Clear();
        macro.Execute();
        Assert.Equal(new Position(2, 1), Assert.Single(seen));
        Assert.Equal(new Position(4, 2), ship.Position);
    }

    [Fact]
    public void ExceptionStopsLaterStepsAndPropagates()
    {
        var reached = false;
        var macro = new MacroCommand([new Step(() => throw new InvalidOperationException("failure")), new Step(() => reached = true)]);
        Assert.Throws<InvalidOperationException>(macro.Execute);
        Assert.False(reached);
    }

    [Fact]
    public void RejectsNullSequenceAndNullCommand()
    {
        Assert.Throws<ArgumentNullException>(() => new MacroCommand(null!));
        Assert.Throws<ArgumentException>(() => new MacroCommand([null!]));
    }

    [Fact]
    public void EmptyMacroIsValid()
    {
        new MacroCommand([]).Execute();
    }
}
