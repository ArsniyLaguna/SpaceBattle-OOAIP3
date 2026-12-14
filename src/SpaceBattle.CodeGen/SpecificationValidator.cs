using System.Text.Json.Nodes;
using static SpaceBattle.CodeGen.SpecificationFields;

namespace SpaceBattle.CodeGen;

internal static class SpecificationValidator
{
    public static IReadOnlyList<RuleStageSpec> Rules(JsonNode? root)
    {
        if (root is not JsonObject specification || specification["pipeline"] is not JsonArray list)
            throw new InvalidDataException("Спецификация не содержит этапов матча.");
        ValidateProperties(specification, "pipeline");
        var stages = new List<RuleStageSpec>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in list)
        {
            if (node is not JsonObject entry) throw new InvalidDataException("Этап должен быть объектом.");
            ValidateProperties(entry, "name", "when");
            var name = ReadString(entry, "name");
            if (!IsIdentifier(name) || !names.Add(name!)) throw new InvalidDataException("Некорректное или повторное имя этапа.");
            stages.Add(new RuleStageSpec(name!, ReadOptionalString(entry, "when")));
        }
        return stages.AsReadOnly();
    }

    public static IReadOnlyList<ActionSpec> Actions(JsonNode? root)
    {
        if (root is not JsonObject specification || specification["actions"] is not JsonArray list || list.Count == 0)
            throw new InvalidDataException("Спецификация не содержит действий.");
        ValidateProperties(specification, "actions");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var codes = new HashSet<int>();
        var result = new List<ActionSpec>(list.Count);
        foreach (var node in list)
        {
            if (node is not JsonObject entry)
                throw new InvalidDataException("Действие должно быть объектом.");
            ValidateProperties(entry, "name", "code", "role", "method", "adapterParams", "adapterArgs", "effects");
            var action = ReadString(entry, "name");
            if (entry["code"] is not JsonValue codeValue || !codeValue.TryGetValue<int>(out var code) || code < 0 || !codes.Add(code))
                throw new InvalidDataException("Код действия должен быть уникальным неотрицательным целым числом.");
            var role = ReadString(entry, "role");
            var method = ReadString(entry, "method");
            var adapterParams = ReadString(entry, "adapterParams");
            var adapterArgs = ReadString(entry, "adapterArgs");
            if (!IsIdentifier(action) || !IsIdentifier(role) || !IsIdentifier(method))
                throw new InvalidDataException("Действие, роль и метод должны быть идентификаторами.");
            if (string.IsNullOrWhiteSpace(adapterParams))
                throw new InvalidDataException($"У действия '{action}' не заданы параметры адаптера.");
            var parameters = ParameterNames(adapterParams!);
            if (!IsArgumentList(adapterArgs))
                throw new InvalidDataException($"Некорректный список аргументов у действия '{action}'.");
            if (!parameters.SequenceEqual(adapterArgs!.Split(',').Select(part => part.Trim()), StringComparer.Ordinal) ||
                !adapterParams!.Split(',').Any(part => part.Trim() == "MatchShip ship"))
                throw new InvalidDataException($"У действия '{action}' параметры и аргументы адаптера должны совпадать и включать MatchShip ship.");
            if (!names.Add(action!))
                throw new InvalidDataException($"Действие '{action}' указано дважды.");
            var effects = EffectValidator.Read(entry, action!, parameters);
            result.Add(new ActionSpec(action!, code, role!, method!, adapterParams!, adapterArgs!, effects));
        }
        return result;
    }

    private static IReadOnlyList<string> ParameterNames(string adapterParams)
    {
        var names = new List<string>();
        foreach (var part in adapterParams.Split(','))
        {
            var tokens = part.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length != 2 || !IsIdentifier(tokens[0]) || !IsIdentifier(tokens[1]))
                throw new InvalidDataException("Некорректные параметры адаптера.");
            if (names.Contains(tokens[^1], StringComparer.Ordinal))
                throw new InvalidDataException("Параметр адаптера указан дважды.");
            names.Add(tokens[^1]);
        }
        return names;
    }

    private static bool IsArgumentList(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        return value.Split(',').All(part => IsIdentifier(part.Trim()));
    }
}
