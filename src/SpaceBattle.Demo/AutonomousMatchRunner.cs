using System.Text.Json;
using SpaceBattle.Configuration;
using SpaceBattle.Game.Match;

namespace SpaceBattle.Demo;

/// <summary>Запускает матч с контроллерами, выводит настоящие события и сохраняет итог.</summary>
public sealed class AutonomousMatchRunner
{
    public MatchResult Run(GameSettings settings, TextWriter output, string resultPath, IPlayerController controller)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentException.ThrowIfNullOrWhiteSpace(resultPath);
        ArgumentNullException.ThrowIfNull(controller);
        var rules = settings.Match;
        string[] Roster(string team) => Enumerable.Range(1, rules.TeamSize).Select(i => team + i).ToArray();
        var random = new Random(settings.Demo.RandomSeed);
        var match = new BattleMatch(Roster("A"), Roster("B"), rules,
            _ => new Cell(random.Next(rules.Width), random.Next(rules.Height)), settings.Demo.Obstacles);
        output.WriteLine($"Начало автоматического матча {rules.TeamSize} на {rules.TeamSize}.");
        while (match.Result is null)
        {
            var snapshot = match.Observe();
            foreach (var ship in snapshot.Players)
                match.Submit(ship.Player, controller.Decide(ship.Player, snapshot));
            foreach (var e in match.Tick()) output.WriteLine($"{e.Second,3} с | {e.Kind,-17} | {e.Player ?? "-",-3} | {e.Position}");
        }
        var result = match.Result;
        output.WriteLine($"Итог: A {result.ScoreA} : {result.ScoreB} B; победитель: {(result.Winner is null ? "ничья" : result.Winner == 0 ? "A" : "B")}");
        File.WriteAllText(resultPath, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        output.WriteLine($"Статистика записана: {resultPath}");
        return result;
    }
}
