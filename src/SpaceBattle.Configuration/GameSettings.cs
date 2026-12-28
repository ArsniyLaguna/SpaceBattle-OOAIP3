using SpaceBattle.Engine;
using System.Text.Json;
using System.Text.Json.Serialization;
using SpaceBattle.Game.Match;

namespace SpaceBattle.Configuration;

public sealed record GameSettings
{
    public required MatchRules Match { get; init; }

    public static GameSettings Load(string path)
    {
        var settings = SettingsFile.Read<GameSettings>(path);
        Guard.Data(settings.Match is not null, "Не заданы настройки матча.");
        settings.Match.Validate();
        return settings;
    }
}

public static class SettingsFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public static T BuiltIn<T>(string name) where T : class
    {
        using var stream = typeof(SettingsFile).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException($"Нет встроенных настроек {name}");
        return JsonSerializer.Deserialize<T>(stream, Options) ?? throw new InvalidDataException(name);
    }

    public static T Read<T>(string path) where T : class =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options)
        ?? throw new InvalidDataException($"Файл настроек пуст — {path}");
}
