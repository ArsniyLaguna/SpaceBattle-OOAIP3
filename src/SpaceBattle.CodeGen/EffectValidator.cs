using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static SpaceBattle.CodeGen.SpecificationFields;

namespace SpaceBattle.CodeGen;

internal static class EffectValidator
{
    private static readonly Regex StringLiteral = new(@"^""[^""\r\n]*""$", RegexOptions.CultureInvariant);

    public static IReadOnlyList<EffectSpec> Read(JsonObject entry, string action, IReadOnlyList<string> parameters)
    {
        if (entry["effects"] is not JsonArray list || list.Count == 0)
            throw new InvalidDataException($"У действия '{action}' не заданы эффекты.");
        var result = new List<EffectSpec>(list.Count);
        foreach (var node in list)
        {
            if (node is not JsonObject effectEntry)
                throw new InvalidDataException("Эффект должен быть объектом.");
            ValidateProperties(effectEntry, "verb", "receiver", "args", "when");
            var verb = ReadString(effectEntry, "verb");
            var receiver = ReadString(effectEntry, "receiver");
            if (!IsIdentifier(verb) || !IsIdentifier(receiver))
                throw new InvalidDataException($"У действия '{action}' эффект должен иметь метод и получателя-идентификатора.");
            if (!parameters.Contains(receiver!, StringComparer.Ordinal))
                throw new InvalidDataException($"У действия '{action}' получатель '{receiver}' не является параметром адаптера.");
            var args = ReadArgs(effectEntry, action, parameters);
            var when = ReadOptionalString(effectEntry, "when");
            result.Add(new EffectSpec(verb!, receiver!, args, when));
        }
        return result;
    }

    private static IReadOnlyList<string> ReadArgs(JsonObject entry, string action, IReadOnlyList<string> parameters)
    {
        var node = entry["args"];
        if (node is null || node.GetValueKind() == JsonValueKind.Null)
            return [];
        if (node is not JsonArray list)
            throw new InvalidDataException($"У действия '{action}' список аргументов должен быть массивом.");
        var result = new List<string>(list.Count);
        foreach (var item in list)
        {
            string? token;
            try
            {
                token = item?.GetValue<string>();
            }
            catch (InvalidOperationException)
            {
                throw new InvalidDataException($"У действия '{action}' аргумент должен быть строкой.");
            }
            if (!parameters.Contains(token, StringComparer.Ordinal) && !StringLiteral.IsMatch(token ?? string.Empty))
                throw new InvalidDataException($"У действия '{action}' некорректный аргумент '{token}'.");
            result.Add(token!);
        }
        return result;
    }
}
