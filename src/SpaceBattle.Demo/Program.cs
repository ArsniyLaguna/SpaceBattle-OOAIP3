using SpaceBattle.Game.Match;
using SpaceBattle.Configuration;
using System.Text.Json;

var configPath = args.Length > 0 ? args[0] : Path.Combine("config", "match.json");
var settings = GameSettings.Load(configPath);
var rules = settings.Match;
string[] roster(string team) => Enumerable.Range(1, rules.TeamSize).Select(i => team + i).ToArray();
var random = new Random(settings.Demo.RandomSeed);
var match = new BattleMatch(roster("A"), roster("B"), rules,
    _ => new Cell(random.Next(rules.Width), random.Next(rules.Height)), settings.Demo.Obstacles);
Console.WriteLine($"Начало автоматического матча {rules.TeamSize} на {rules.TeamSize}.");
while (match.Result is null)
{
    foreach (var ship in match.Players)
    {
        var action = ship.Ammo < rules.AmmoPerShot ? PlayerAction.RequestSupply : match.Elapsed % settings.Demo.MoveEveryTicks == 0 ? PlayerAction.Move : PlayerAction.Fire;
        match.Submit(ship.Player, action);
    }
    foreach (var e in match.Tick()) Console.WriteLine($"{e.Second,3} с | {e.Kind,-17} | {e.Player ?? "-",-3} | {e.Position}");
}
var result = match.Result;
Console.WriteLine($"Итог: A {result.ScoreA} : {result.ScoreB} B; победитель: {(result.Winner is null ? "ничья" : result.Winner == 0 ? "A" : "B")}");
var path = args.Length > 1 ? args[1] : settings.Demo.ResultFile;
File.WriteAllText(path, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"Статистика записана: {path}");
