using System.Text.Json.Nodes;
using static SpaceBattle.CodeGen.SpecificationFields;

namespace SpaceBattle.CodeGen;

internal static class SpecificationValidator
{
    public static IReadOnlyList<RuleStageSpec> Rules(JsonNode? root)
    {
        const string missingPipeline = "Спецификация не содержит этапов матча.";
        var specification = RequireNode<JsonObject>(root, missingPipeline);
        var list = RequireNode<JsonArray>(specification["pipeline"], missingPipeline);
        ValidateProperties(specification, "pipeline");
        var stages = new List<RuleStageSpec>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in list)
        {
            var entry = RequireNode<JsonObject>(node, "Этап должен быть объектом.");
            ValidateProperties(entry, "name", "when");
            var name = ReadString(entry, "name");
            if (!IsIdentifier(name) || !names.Add(name!)) throw new InvalidDataException("Некорректное или повторное имя этапа.");
            stages.Add(new RuleStageSpec(name!, ReadOptionalString(entry, "when")));
        }
        return stages.AsReadOnly();
    }

    public static IReadOnlyList<ActionSpec> Actions(JsonNode? root)
    {
        const string missingActions = "Спецификация не содержит действий.";
        var specification = RequireNode<JsonObject>(root, missingActions);
        var list = RequireNonEmptyArray(specification["actions"], missingActions);
        ValidateProperties(specification, "actions", "argument");
        var argument = ParseParameter(ReadString(specification, "argument") ?? "");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var codes = new HashSet<int>();
        var result = new List<ActionSpec>(list.Count);
        foreach (var node in list)
        {
            var entry = RequireNode<JsonObject>(node, "Действие должно быть объектом.");
            ValidateProperties(entry, "name", "code", "role", "method", "adapterParams", "effects");
            var action = ReadString(entry, "name");
            if (entry["code"] is not JsonValue codeValue || !codeValue.TryGetValue<int>(out var code) || code < 0 || !codes.Add(code))
                throw new InvalidDataException("Код действия должен быть уникальным неотрицательным целым числом.");
            var role = ReadString(entry, "role");
            var method = ReadString(entry, "method");
            var adapterParams = ReadString(entry, "adapterParams");
            if (!IsIdentifier(action) || !IsIdentifier(role) || !IsIdentifier(method))
                throw new InvalidDataException("Действие, роль и метод должны быть идентификаторами.");
            if (string.IsNullOrWhiteSpace(adapterParams))
                throw new InvalidDataException($"У действия '{action}' не заданы параметры адаптера.");
            var parameters = ReadAdapterParameters(adapterParams, argument);
            if (!names.Add(action!))
                throw new InvalidDataException($"Действие '{action}' указано дважды.");
            var effects = EffectValidator.Read(entry, action!, parameters.Select(parameter => parameter.Name).ToArray());
            result.Add(new ActionSpec(action!, code, role!, method!, argument, adapterParams, parameters, effects));
        }
        return result;
    }

    private static AdapterParameter ParseParameter(string declaration)
    {
        var tokens = declaration.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length != 2 || !tokens.All(IsIdentifier))
            throw new InvalidDataException("Некорректная декларация параметра.");
        return new(tokens[0], tokens[1]);
    }

    private static IReadOnlyList<AdapterParameter> ReadAdapterParameters(string declarations, AdapterParameter argument)
    {
        var parameters = declarations.Split(',').Select(ParseParameter).ToArray();
        if (parameters.DistinctBy(p => p.Name).Count() != parameters.Length || !parameters.Contains(argument))
            throw new InvalidDataException("Ожидается один входной аргумент и уникальные имена параметров.");
        return parameters;
    }
}
