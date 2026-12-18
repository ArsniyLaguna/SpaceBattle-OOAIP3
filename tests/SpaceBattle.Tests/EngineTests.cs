using Xunit;

namespace SpaceBattle.Tests;

public class EngineTests
{
    private sealed class DrawCard(Stack<int> deck, List<int> hand) : ICommand
    {
        public void Execute() => hand.Add(deck.Pop());
    }

    [Fact]
    public void CardGameUsesOnlyEngineContracts()
    {
        Assert.DoesNotContain(typeof(ICommand).Assembly.GetReferencedAssemblies(),
            reference => reference.Name!.StartsWith("SpaceBattle."));
        var root = new Scope();
        root.RegisterFactory<ICommand>("draw", (s, _) =>
            new DrawCard(s.Resolve<Stack<int>>("deck"), s.Resolve<List<int>>("hand")));
        root.Seal();
        var ioc = new Ioc(root);
        var hand = new List<int>();
        var game = new Scope(root);
        game.Register("deck", new Stack<int>([1, 2]));
        game.Register("hand", hand);
        game.Seal();
        using (ioc.Enter(game))
            new MacroCommand([ioc.Resolve<ICommand>("draw"), ioc.Resolve<ICommand>("draw")]).Execute();
        Assert.Equal([2, 1], hand);
        Assert.Same(root, ioc.Current);
    }
}
