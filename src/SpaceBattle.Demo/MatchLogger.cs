using SpaceBattle.Game.Match;

namespace SpaceBattle.Demo;

internal sealed class MatchLogger(TextWriter output)
{
    public void Start(int size) => output.WriteLine($"Начало автоматического матча {size} на {size}.");

    public void Event(GameEvent e) =>
        output.WriteLine($"{e.Second,3} с | {e.Kind,-17} | {e.Player ?? "-",-3} | {e.Position}");

    public void Finish(MatchResult result)
    {
        var winner = result.Winner switch { null => "ничья", 0 => "A", _ => "B" };
        foreach (var player in result.Players)
            output.WriteLine($"{player.Player} | убийства {player.Kills} | смерти {player.Deaths}");
        output.WriteLine($"Итог: A {result.ScoreA} : {result.ScoreB} B; победитель: {winner}");
    }

    public void Saved(string path) => output.WriteLine($"Статистика записана: {path}");
}
