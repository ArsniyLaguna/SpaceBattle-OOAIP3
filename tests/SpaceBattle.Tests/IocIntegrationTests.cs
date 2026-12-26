using SpaceBattle.Configuration;
using SpaceBattle.Game;
using SpaceBattle.Game.Generated;
using SpaceBattle.Game.Match;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class IocIntegrationTests
{
    [Fact]
    public void GeneratedBindingsRejectMissingOrIncorrectServiceBeforeFirstTick()
    {
        var scope = new Scope();
        var missing = Assert.Throws<KeyNotFoundException>(() => ActionCommands.ValidateDependencies(scope));
        Assert.Contains(nameof(MatchWorld), missing.Message);
        scope.Register(nameof(MatchWorld), new object());
        scope.Seal();
        var wrong = Assert.Throws<InvalidOperationException>(() => ActionCommands.ValidateDependencies(scope));
        Assert.Contains(nameof(MatchWorld), wrong.Message);
    }

    [Fact]
    public void ParentFactoryReceivesArgumentsAndDependenciesFromRequestingMatch()
    {
        var root = new Scope();
        root.RegisterFactory<string>("make", (scope, args) =>
            $"{scope.Resolve<string>("match")}:{Scope.Argument<int>(args, 0)}");
        root.Seal();
        var first = new Scope(root); first.Register("match", "first"); first.Seal();
        var second = new Scope(root); second.Register("match", "second"); second.Seal();
        var ioc = new Ioc(root);

        using (ioc.Enter(first)) Assert.Equal("first:42", ioc.Resolve<string>("make", 42));
        using (ioc.Enter(second)) Assert.Equal("second:7", ioc.Resolve<string>("make", 7));
        using (ioc.Enter(first)) Assert.Throws<ArgumentException>(() => ioc.Resolve<string>("make", "wrong"));
        Assert.Same(root, ioc.Current);
    }

    [Fact]
    public void NestedScopesRestoreAfterErrorsAndRequireLifoDisposal()
    {
        var root = new Scope(); root.Seal();
        var child = new Scope(root); child.Seal();
        var ioc = new Ioc(root);
        var outer = ioc.Enter(child);
        var inner = ioc.Enter(child);
        Assert.Throws<InvalidOperationException>(outer.Dispose);
        inner.Dispose();
        Assert.Same(child, ioc.Current);
        outer.Dispose();
        Assert.Same(root, ioc.Current);
        Assert.Throws<InvalidOperationException>((Action)(() =>
        {
            using var lease = ioc.Enter(child);
            throw new InvalidOperationException("ошибка команды");
        }));
        Assert.Same(root, ioc.Current);
    }

    [Fact]
    public void CurrentScopeIsLocalToEachThread()
    {
        var root = new Scope(); root.Seal();
        var first = new Scope(root); first.Register("name", "first"); first.Seal();
        var second = new Scope(root); second.Register("name", "second"); second.Seal();
        var ioc = new Ioc(root);
        using var barrier = new Barrier(2);
        var results = new string?[2];
        var errors = new Exception?[2];
        Thread Start(int index, Scope scope)
        {
            var thread = new Thread(() =>
            {
                try
                {
                    using (ioc.Enter(scope))
                    {
                        if (!barrier.SignalAndWait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
                        results[index] = ioc.Resolve<string>("name");
                    }
                    if (!ReferenceEquals(root, ioc.Current)) throw new InvalidOperationException("Scope не восстановлен.");
                }
                catch (Exception error) { errors[index] = error; }
            });
            thread.Start();
            return thread;
        }
        var a = Start(0, first);
        var b = Start(1, second);
        Assert.True(a.Join(TimeSpan.FromSeconds(10)));
        Assert.True(b.Join(TimeSpan.FromSeconds(10)));
        Assert.All(errors, Assert.Null);
        Assert.Equal(new[] { "first", "second" }, results);
        Assert.Same(root, ioc.Current);
    }

    [Fact]
    public void ScopeLeaseCannotBeDisposedOnAnotherThread()
    {
        var root = new Scope(); root.Seal();
        var child = new Scope(root); child.Seal();
        var ioc = new Ioc(root);
        var lease = ioc.Enter(child);
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { lease.Dispose(); }
            catch (Exception caught) { error = caught; }
        });
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(5)));
        Assert.IsType<InvalidOperationException>(error);
        Assert.Same(child, ioc.Current);
        lease.Dispose();
        Assert.Same(root, ioc.Current);
    }

    [Fact]
    public void FactoriesAndValuesRejectIncorrectRegistrationAndArguments()
    {
        var scope = new Scope();
        scope.Register("value", 1);
        Assert.Throws<ArgumentException>(() => scope.Resolve<int>("value", 42));
        Assert.Throws<ArgumentNullException>(() => scope.RegisterFactory<int>("invalid", null!));
        scope.RegisterFactory<int>("factory", (_, _) => 42);
        Assert.Throws<ArgumentException>(() => scope.RegisterFactory<int>("factory", (_, _) => 0));
        scope.Seal();
        Assert.Throws<InvalidOperationException>(() => scope.RegisterFactory<int>("later", (_, _) => 0));
        Assert.Equal(42, scope.Resolve<int>("factory"));
    }

    [Fact]
    public void GeneratedFactoriesOperateOnTheMatchThatSubmittedTheCommand()
    {
        var rules = GameSettings.Load(Path.Combine(AppContext.BaseDirectory, "config", "match.json")).Match with
        {
            TeamSize = 1, Width = 15, Height = 5, MeteorInterval = 1000,
            TeamASpawnPoints = null, TeamBSpawnPoints = null
        };
        var first = new BattleMatch(["A"], ["B"], rules, _ => new Cell(7, 0));
        var second = new BattleMatch(["A"], ["B"], rules with { ShipSpeed = 2 }, _ => new Cell(7, 0));
        first.Submit("A", PlayerAction.Move); first.Tick();
        second.Submit("A", PlayerAction.Move); second.Tick();
        Assert.Equal(new Cell(2, 2), first.Players.Single(p => p.Player == "A").Position);
        Assert.Equal(new Cell(3, 2), second.Players.Single(p => p.Player == "A").Position);
        first.Submit("A", PlayerAction.TurnRight); first.Tick();
        Assert.Equal(0, second.Players.Single(p => p.Player == "A").HeadingDegrees);
    }
}
