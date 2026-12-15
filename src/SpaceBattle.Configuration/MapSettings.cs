using SpaceBattle.Game.Match;

namespace SpaceBattle.Configuration;

public sealed record MapSettings
{
    public required IReadOnlyList<Cell> Obstacles { get; init; }

    public static MapSettings Load(string path)
    {
        var map = SettingsFile.Read<MapSettings>(path);
        if (map.Obstacles is null) throw new InvalidDataException("Не задан список препятствий.");
        return map;
    }
}
