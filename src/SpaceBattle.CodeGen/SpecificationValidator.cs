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
            Require(IsIdentifier(name) && names.Add(name!), "Некорректное или повторное имя этапа.");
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
            const string invalidCode = "Код действия должен быть уникальным неотрицательным целым числом.";
            var codeValue = RequireNode<JsonValue>(entry["code"], invalidCode);
            Require(codeValue.TryGetValue<int>(out var code) && code >= 0 && codes.Add(code), invalidCode);
            var role = ReadString(entry, "role");
            var method = ReadString(entry, "method");
            var adapterParams = ReadString(entry, "adapterParams");
            Require(AreIdentifiers(action, role, method), "Действие, роль и метод должны быть идентификаторами.");
            Require(action != "value__", "Имя value__ зарезервировано для перечисления.");
            Require(!string.IsNullOrWhiteSpace(adapterParams), $"У действия '{action}' не заданы параметры адаптера.");
            var parameters = ReadAdapterParameters(adapterParams, argument);
            Require(names.Add(action!), $"Действие '{action}' указано дважды.");
            var effects = EffectValidator.Read(entry, action!, parameters.Select(parameter => parameter.Name).ToArray());
            result.Add(new ActionSpec(action!, code, role!, method!, argument, adapterParams, parameters, effects));
        }
        return result;
    }

    private static AdapterParameter ParseParameter(string declaration)
    {
        var tokens = declaration.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        Require(tokens.Length == 2 && tokens.All(IsIdentifier), "Некорректная декларация параметра.");
        return new(tokens[0], tokens[1]);
    }

    private static IReadOnlyList<AdapterParameter> ReadAdapterParameters(string declarations, AdapterParameter argument)
    {
        var parameters = declarations.Split(',').Select(ParseParameter).ToArray();
        Require(parameters.DistinctBy(p => p.Name).Count() == parameters.Length && parameters.Contains(argument),
            "Ожидается один входной аргумент и уникальные имена параметров.");
        return parameters;
    }
}
