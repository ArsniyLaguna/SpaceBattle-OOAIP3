using SpaceBattle.Game;
using SpaceBattle.Game.Generated;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class ScopeTests
{
    [Fact]
    public void SeparateGamesResolveTheirOwnShipAndSharedFactory()
    {
        var common = new Scope();
        common.Register<Func<Ship, ICommand>>("move", MoveRegistration.Create);
        common.Seal();
        var gameA = new Scope(common);
        var gameB = new Scope(common);
        var shipA = new Ship(new(0, 0), new(2, 0));
        var shipB = new Ship(new(10, 0), new(3, 0));
        gameA.Register("ship", shipA);
        gameB.Register("ship", shipB);
        gameA.Resolve<Func<Ship, ICommand>>("move")(gameA.Resolve<Ship>("ship")).Execute();
        Assert.Equal(new Position(2, 0), shipA.Position);
        Assert.Equal(new Position(10, 0), shipB.Position);
        Assert.Same(shipB, gameB.Resolve<Ship>("ship"));
    }

    [Fact]
    public void ChildCanOverrideParentWithoutChangingIt()
    {
        var parent = new Scope(); parent.Register("rule", 1); parent.Seal();
        var child = new Scope(parent); child.Register("rule", 2);
        Assert.Equal(2, child.Resolve<int>("rule"));
        Assert.Equal(1, parent.Resolve<int>("rule"));
    }

    [Fact]
    public void RejectsMissingAndWrongTypeDependencies()
    {
        var scope = new Scope(); scope.Register("item", 4);
        Assert.Throws<KeyNotFoundException>(() => scope.Resolve<int>("missing"));
        Assert.Throws<InvalidOperationException>(() => scope.Resolve<string>("item"));
        Assert.Throws<ArgumentException>(() => scope.Resolve<int>(" "));
    }

    [Fact]
    public void RejectsInvalidDuplicateAndLateRegistrations()
    {
        var scope = new Scope();
        Assert.Throws<ArgumentException>(() => scope.Register("", 1));
        Assert.Throws<ArgumentNullException>(() => scope.Register<string>("empty", null!));
        scope.Register("x", 1);
        Assert.Throws<ArgumentException>(() => scope.Register("x", 2));
        scope.Seal();
        Assert.Throws<InvalidOperationException>(() => scope.Register("y", 3));
    }
}
