using System.Text.Json;
using System.Text.Json.Nodes;

namespace SpaceBattle.CodeGen;

internal static class SpecificationReader
{
    public static JsonNode? Read(string path)
    {
        try { return JsonNode.Parse(File.ReadAllText(path)); }
        catch (JsonException error)
        {
            throw new InvalidDataException($"Некорректный JSON в {Path.GetFileName(path)}.", error);
        }
    }
}
