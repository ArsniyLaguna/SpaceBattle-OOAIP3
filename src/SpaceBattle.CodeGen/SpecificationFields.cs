using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SpaceBattle.CodeGen;

internal static class SpecificationFields
{
    private static readonly Regex Identifier = new(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);

    internal static T RequireNode<T>(JsonNode? node, string error) where T : JsonNode =>
        node as T ?? throw new InvalidDataException(error);

    internal static JsonArray RequireNonEmptyArray(JsonNode? node, string error) =>
        node is JsonArray { Count: > 0 } list ? list : throw new InvalidDataException(error);

    internal static string? ReadString(JsonObject entry, string property)
    {
        try
        {
            return entry[property]?.GetValue<string>();
        }
        catch (InvalidOperationException)
        {
            throw new InvalidDataException($"Поле '{property}' должно быть строкой.");
        }
    }

    internal static void ValidateProperties(JsonObject entry, params string[] allowed)
    {
        foreach (var property in entry)
            if (!allowed.Contains(property.Key, StringComparer.Ordinal))
                throw new InvalidDataException($"Неизвестное поле '{property.Key}'.");
    }

    internal static string? ReadOptionalString(JsonObject entry, string property)
    {
        var node = entry[property];
        if (node is null || node.GetValueKind() == JsonValueKind.Null)
            return null;
        var value = ReadString(entry, property);
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidDataException($"Поле '{property}' не должно быть пустым.");
        return value;
    }

    internal static bool IsIdentifier(string? value) => value is not null && Identifier.IsMatch(value) && !Keywords.Contains(value);
    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
        "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit",
        "extern", "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int",
        "interface", "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out",
        "override", "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed",
        "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try",
        "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while"
    };
}
