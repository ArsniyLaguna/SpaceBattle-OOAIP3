using SpaceBattle.Configuration;

namespace SpaceBattle.Demo;

public sealed record DemoSettings
{
    public required int RandomSeed { get; init; }
    public required int MoveEveryTicks { get; init; }
    public required string ResultFile { get; init; }

    public static DemoSettings Load(string path)
    {
        var demo = SettingsFile.Read<DemoSettings>(path);
        if (demo.MoveEveryTicks <= 0 || string.IsNullOrWhiteSpace(demo.ResultFile))
            throw new InvalidDataException("Некорректные настройки демонстрации.");
        return demo;
    }
}
