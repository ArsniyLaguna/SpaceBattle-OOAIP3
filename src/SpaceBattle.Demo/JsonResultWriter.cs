using System.Text.Json;
using SpaceBattle.Game.Match;

namespace SpaceBattle.Demo;

internal static class JsonResultWriter
{
    public static void Write(string path, MatchResult result) =>
        File.WriteAllText(path, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
}
