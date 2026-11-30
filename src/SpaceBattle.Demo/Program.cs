using SpaceBattle.Configuration;
using SpaceBattle.Demo;

var configPath = args.Length > 0 ? args[0] : Path.Combine("config", "match.json");
var settings = GameSettings.Load(configPath);
var resultPath = args.Length > 1 ? args[1] : settings.Demo.ResultFile;
new AutonomousMatchRunner().Run(settings, Console.Out, resultPath, new SimplePilot(settings.Match, settings.Demo.MoveEveryTicks));
