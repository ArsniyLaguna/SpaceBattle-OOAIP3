using SpaceBattle.Configuration;
using SpaceBattle.Game;
using SpaceBattle.Game.Match;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class ScopeIntegrationTests
{
    private sealed class ResolveCommand(Scope scope, string key, List<int> result) : ICommand
    {
        public void Execute() => result.Add(scope.Resolve<int>(key));
    }

    [Fact]
    public void NestedScopesUseNearestValueAndInheritOtherParentDependencies()
    {
        var root = new Scope();
        root.Register("movement", 1);
        root.Register("shared", 10);
        root.Seal();
        var match = new Scope(root);
        match.Register("movement", 2);
        match.Seal();
        var nested = new Scope(match);
        nested.Register("local", 3);
        nested.Seal();

        var observed = new List<int>();
        new MacroCommand([
            new ResolveCommand(root, "movement", observed),
            new ResolveCommand(nested, "movement", observed),
            new ResolveCommand(nested, "shared", observed),
            new ResolveCommand(nested, "local", observed)
        ]).Execute();

        Assert.Equal(new[] { 1, 2, 10, 3 }, observed);
    }

    [Fact]
    public void ChildCannotBePublishedWhileParentStillAllowsChanges()
    {
        var parent = new Scope();
        var match = new Scope(parent);
        Assert.Throws<InvalidOperationException>(match.Seal);
        match.Register("ship", 1); // неудачная публикация не закрыла дочернюю область
        parent.Register("rule", 2);
        parent.Seal();
        match.Seal();
        Assert.Equal(1, match.Resolve<int>("ship"));
        Assert.Equal(2, match.Resolve<int>("rule"));
        Assert.Throws<InvalidOperationException>(() => parent.Register("new", 3));
        Assert.Throws<InvalidOperationException>(() => match.Register("new", 3));
    }

    [Fact]
    public void FailedMacroDoesNotChangeExplicitScopeOfAnotherMatch()
    {
        var root = new Scope();
        root.Register("shared", 10);
        root.Seal();
        var first = new Scope(root);
        first.Register("value", 1);
        first.Seal();
        var second = new Scope(root);
        second.Register("value", 2);
        second.Seal();
        var observed = new List<int>();

        var command = new MacroCommand([
            new ResolveCommand(first, "value", observed),
            new ResolveCommand(first, "missing", observed),
            new ResolveCommand(first, "shared", observed)
        ]);
        Assert.Throws<KeyNotFoundException>(command.Execute);
        Assert.Equal(new[] { 1 }, observed); // выполненный шаг не откатывается, следующий не запускается
        Assert.Equal(2, second.Resolve<int>("value"));
        Assert.Equal(10, second.Resolve<int>("shared"));
    }

    [Fact]
    public void ErrorInOneRealMatchDoesNotAffectAnotherMatch()
    {
        var settings = GameSettings.Load(Path.Combine(AppContext.BaseDirectory, "config", "match.json"));
        var rules = settings.Match with { TeamSize = 1, TeamASpawnPoints = null, TeamBSpawnPoints = null, MeteorInterval = 1, MeteorRadius = 0 };
        var failed = new BattleMatch(["A"], ["B"], rules, _ => throw new InvalidOperationException("сбой источника"));
        var healthy = new BattleMatch(["A"], ["B"], rules, _ => new Cell(10, 0));

        failed.Submit("A", PlayerAction.Move);
        Assert.Throws<InvalidOperationException>(() => failed.Tick());
        Assert.True(failed.Faulted);
        Assert.False(healthy.Faulted);
        healthy.Submit("A", PlayerAction.Move);
        healthy.Tick();
        Assert.Equal(1, healthy.Elapsed);
        Assert.Equal(new Cell(rules.SpawnInset + rules.ShipSpeed, rules.Height / 2), healthy.Players.Single(player => player.Player == "A").Position);
        Assert.Null(healthy.Result);
        Assert.Throws<InvalidOperationException>(() => failed.Submit("A", PlayerAction.Move));
    }
}
