using SpaceBattle.Game.Match;
using System.Text.Json;

string[] roster(string team) => Enumerable.Range(1, 5).Select(i => team + i).ToArray();
var random = new Random(2026);
var rules = new MatchRules();
var match = new BattleMatch(roster("A"), roster("B"), rules,
    _ => new Cell(random.Next(rules.Width), random.Next(rules.Height)));
Console.WriteLine("Начало автоматического матча 5 на 5.");
while (match.Result is null)
{
    foreach (var ship in match.Players)
    {
        var action = ship.Ammo == 0 ? PlayerAction.RequestSupply : match.Elapsed % 3 == 0 ? PlayerAction.Move : PlayerAction.Fire;
        match.Submit(ship.Player, action);
    }
    foreach (var e in match.Tick()) Console.WriteLine($"{e.Second,3} с | {e.Kind,-17} | {e.Player ?? "-",-3} | {e.Position}");
}
var result = match.Result;
Console.WriteLine($"Итог: A {result.ScoreA} : {result.ScoreB} B; победитель: {(result.Winner is null ? "ничья" : result.Winner == 0 ? "A" : "B")}");
var path = args.Length > 0 ? args[0] : "match-result.json";
File.WriteAllText(path, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"Статистика записана: {path}");
