using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SpaceBattle.CodeGen;

internal static class SpecificationValidator
{
    private static readonly Regex Identifier = new(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);
    private static readonly Regex StringLiteral = new(@"^""[^""\r\n]*""$", RegexOptions.CultureInvariant);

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
        // Порядок и условия обязательных этапов — контракт игрового такта, а не изменяемые игровые параметры.
        RuleStageSpec[] required = [
            new("ExecuteOrders", null), new("AdvanceProjectiles", null), new("TickClock", null),
            new("ApplyMeteor", "tick.Elapsed % tick.Rules.MeteorInterval == 0"),
            new("DeliverSupplies", null), new("RecordResult", "tick.Elapsed == tick.Rules.Duration")];
        var actualRequired = stages.Where(stage => required.Any(requiredStage => requiredStage.Name == stage.Name));
        if (!actualRequired.SequenceEqual(required))
            throw new InvalidDataException("Обязательные этапы матча должны присутствовать в правильном порядке и с заданными условиями.");
        return stages;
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
            var effects = LoadEffects(entry, action!, parameters);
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

    private static IReadOnlyList<EffectSpec> LoadEffects(JsonObject entry, string action, IReadOnlyList<string> parameters)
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
            var args = ReadArgs(effectEntry, action);
            var when = ReadOptionalString(effectEntry, "when");
            result.Add(new EffectSpec(verb!, receiver!, args, when));
        }
        return result;
    }

    private static IReadOnlyList<string> ReadArgs(JsonObject entry, string action)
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
            if (!IsIdentifier(token) && !StringLiteral.IsMatch(token ?? string.Empty))
                throw new InvalidDataException($"У действия '{action}' некорректный аргумент '{token}'.");
            result.Add(token!);
        }
        return result;
    }

    private static string? ReadString(JsonObject entry, string property)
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

    private static void ValidateProperties(JsonObject entry, params string[] allowed)
    {
        foreach (var property in entry)
            if (!allowed.Contains(property.Key, StringComparer.Ordinal))
                throw new InvalidDataException($"Неизвестное поле '{property.Key}'.");
    }

    private static string? ReadOptionalString(JsonObject entry, string property)
    {
        var node = entry[property];
        if (node is null || node.GetValueKind() == JsonValueKind.Null)
            return null;
        var value = ReadString(entry, property);
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidDataException($"Поле '{property}' не должно быть пустым.");
        return value;
    }

    private static bool IsIdentifier(string? value) => value is not null && Identifier.IsMatch(value) && !Keywords.Contains(value);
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

    private static bool IsArgumentList(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        return value.Split(',').All(part => IsIdentifier(part.Trim()));
    }
}
