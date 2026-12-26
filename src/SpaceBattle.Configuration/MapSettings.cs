using SpaceBattle.Game.Match;

namespace SpaceBattle.Configuration;

public sealed record MapSettings
{
    /// <summary>Идентификатор штатной карты для выбора встроенного поля по имени.</summary>
    public const string DefaultId = "standard";

    public string Id { get; init; } = DefaultId;
    public required IReadOnlyList<Cell> Obstacles { get; init; }

    /// <summary>Вместимость поля: каждая пара команд занимает отдельную строку карты.</summary>
    public static int MaxTeamSize(int height) => height;

    public static MapSettings Load(string path)
    {
        var map = SettingsFile.Read<MapSettings>(path);
        if (map.Obstacles is null) throw new InvalidDataException("Не задан список препятствий.");
        if (string.IsNullOrWhiteSpace(map.Id) || map.Id.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            throw new InvalidDataException("Некорректный идентификатор карты.");
        return map;
    }
}
