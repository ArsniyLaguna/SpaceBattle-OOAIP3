using System.Text.Json;
using System.Text.Json.Serialization;

using SpaceBattle.Game.Match;

namespace SpaceBattle.Configuration;

/// <summary>Загружает настройки матча и демонстрации из единого JSON-файла.</summary>
public sealed record GameSettings
{
    [JsonIgnore] public string? SourcePath { get; private init; }
    public required MatchRules Match { get; init; }
    public required DemoSettings Demo { get; init; }

    public static GameSettings Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
        options.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        var settings = JsonSerializer.Deserialize<GameSettings>(File.ReadAllText(path), options)
            ?? throw new InvalidDataException("Файл настроек пуст.");
        if (settings.Match is null || settings.Demo is null) throw new InvalidDataException("Не заданы настройки матча или демонстрации.");
        settings.Match.Validate();
        settings.Demo.Validate();
        return settings with { SourcePath = Path.GetFullPath(path) };
    }
}

public sealed record DemoSettings
{
    public required int RandomSeed { get; init; }
    public required int MoveEveryTicks { get; init; }
    public required string ResultFile { get; init; }
    public required Cell[] Obstacles { get; init; }
    public void Validate()
    {
        if (MoveEveryTicks <= 0 || string.IsNullOrWhiteSpace(ResultFile) || Obstacles is null)
            throw new InvalidDataException("Некорректные настройки демонстрации.");
    }
}
