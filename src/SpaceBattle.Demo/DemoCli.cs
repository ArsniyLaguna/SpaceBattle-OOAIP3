using System.Text.Json;
using SpaceBattle.Configuration;

namespace SpaceBattle.Demo;

public static class DemoCli
{
    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        if (args.Length > 2)
        {
            error.WriteLine("Использование: SpaceBattle.Demo [настройки.json] [результат.json]");
            return 2;
        }

        var operation = "загрузить настройки";
        try
        {
            var config = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine("config", "match.json"));
            var settings = GameSettings.Load(config);
            operation = "подготовить файл результата";
            var path = Path.GetFullPath(args.Length > 1 ? args[1] : settings.Demo.ResultFile);
            JsonResultWriter.Prepare(config, path);
            operation = "провести матч";
            var pilot = new SimplePilot(settings.Match, settings.Demo.MoveEveryTicks);
            var result = new AutonomousMatchRunner().Run(settings, output, pilot);
            operation = "сохранить результат";
            JsonResultWriter.Write(path, result);
            new MatchLogger(output).Saved(path);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or InvalidDataException or JsonException or InvalidOperationException or KeyNotFoundException or NotSupportedException)
        {
            var detail = ex switch
            {
                FileNotFoundException missing => $"Файл не найден: {missing.FileName}",
                ArgumentOutOfRangeException range => $"Недопустимое значение параметра {range.ParamName}. {range.Message}",
                _ => ex.Message
            };
            error.WriteLine($"Не удалось {operation}. {detail}");
            return 1;
        }
    }
}
