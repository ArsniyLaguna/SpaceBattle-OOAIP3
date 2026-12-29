using SpaceBattle.Engine;
using SpaceBattle.Configuration;

namespace SpaceBattle.Demo;

public sealed record DemoSettings
{
    public int TicksPerSecond { get; init; } = 1;
    public required int RandomSeed { get; init; }
    public required int MoveEveryTicks { get; init; }
    public required string ResultFile { get; init; }

    public static DemoSettings Load(string path)
    {
        var demo = SettingsFile.Read<DemoSettings>(path);
        Guard.Data(demo.MoveEveryTicks > 0 && !string.IsNullOrWhiteSpace(demo.ResultFile), "Некорректные настройки демонстрации.");
        return demo;
    }
}
