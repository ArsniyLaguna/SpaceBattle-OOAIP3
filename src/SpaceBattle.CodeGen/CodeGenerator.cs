using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SpaceBattle.CodeGen;

/// <summary>
/// Создаёт адаптеры, команды, регистрации, перечисление действий, их отображение,
/// правила-эффекты и этапы матча из шаблонов и спецификаций
/// actions.json и rules.json; не выполняет игровой код.
/// </summary>
public sealed class CodeGenerator
{
    private static readonly string[] PerActionTemplates = ["Adapter", "Command", "Registration"];
    private static readonly Regex Identifier = new(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);
    private static readonly Regex StringLiteral = new(@"^""[^""\r\n]*""$", RegexOptions.CultureInvariant);

    /// <summary>Читает спецификации и шаблоны и возвращает все файлы, не записывая их на диск.</summary>
    public IReadOnlyDictionary<string, string> Generate(string templateDirectory, string specificationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(specificationPath);
        var actions = LoadActions(specificationPath);
        var templates = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in PerActionTemplates)
            templates.Add(name, File.ReadAllText(Path.Combine(templateDirectory, name + ".txt")));
        var effectTemplate = File.ReadAllText(Path.Combine(templateDirectory, "Effect.txt"));
        var enumTemplate = File.ReadAllText(Path.Combine(templateDirectory, "Enum.txt"));
        var mappingTemplate = File.ReadAllText(Path.Combine(templateDirectory, "Mapping.txt"));
        var pipelineTemplate = File.ReadAllText(Path.Combine(templateDirectory, "Pipeline.txt"));

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var action in actions)
        {
            foreach (var (name, template) in templates)
            {
                var content = Replace(template, action, effectTemplate);
                EnsureNoPlaceholders(content, name);
                result.Add(action.Action + "." + name + ".g.cs", content);
            }
        }

        var enumContent = enumTemplate.Replace("{{Members}}", string.Join(", ", actions.Select(action => $"{action.Action} = {action.Code}")), StringComparison.Ordinal);
        EnsureNoPlaceholders(enumContent, "Enum");
        result.Add("PlayerActions.g.cs", enumContent);

        var registrations = string.Join("\n        ", actions.Select(action =>
        {
            var parameters = action.AdapterParams.Split(',').Select(part => part.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToArray();
            var arguments = parameters.Select(parameter => parameter[1] == "ship"
                ? "ShipArgument(args)"
                : $"scope.Resolve<{parameter[0]}>(\"{parameter[1]}\")");
            return $"root.RegisterFactory<ICommand>(\"command.{action.Action}\", (scope, args) => {action.Action}Registration.Create({string.Join(", ", arguments)}));";
        }));
        var mappingContent = mappingTemplate.Replace("{{Registrations}}", registrations, StringComparison.Ordinal);
        EnsureNoPlaceholders(mappingContent, "Mapping");
        result.Add("ActionCommands.g.cs", mappingContent);

        var rulesPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(specificationPath))!, "rules.json");
        var stages = LoadRules(rulesPath);
        var steps = string.Join("\n        ", stages.Select(stage => stage.When is null
            ? $"tick.{stage.Name}();"
            : $"if ({stage.When}) tick.{stage.Name}();"));
        var pipeline = pipelineTemplate.Replace("{{Steps}}", steps, StringComparison.Ordinal);
        EnsureNoPlaceholders(pipeline, "Pipeline");
        result.Add("MatchPipeline.g.cs", pipeline);
        return result;
    }

    /// <summary>Сначала проверяет всю спецификацию и шаблоны, затем записывает файлы.</summary>
    public void Write(string templateDirectory, string outputDirectory, string specificationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        var files = Generate(templateDirectory, specificationPath);
        if (Directory.Exists(outputDirectory))
            foreach (var existing in Directory.EnumerateFiles(outputDirectory, "*.g.cs"))
                if (!files.ContainsKey(Path.GetFileName(existing)))
                    throw new InvalidDataException($"Найден лишний файл генерации: {Path.GetFileName(existing)}. Удалите его после проверки.");
        Directory.CreateDirectory(outputDirectory);
        foreach (var (name, content) in files)
            File.WriteAllText(Path.Combine(outputDirectory, name), content);
    }

    private static IReadOnlyList<RuleStageSpec> LoadRules(string path)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(File.ReadAllText(path)); }
        catch (JsonException error) { throw new InvalidDataException("Спецификация этапов имеет неверный формат.", error); }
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

    private static IReadOnlyList<ActionSpec> LoadActions(string path)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(File.ReadAllText(path));
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Спецификация действий имеет неверный формат.", error);
        }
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

    private static void EnsureNoPlaceholders(string content, string template)
    {
        if (content.Contains("{{", StringComparison.Ordinal) || content.Contains("}}", StringComparison.Ordinal))
            throw new InvalidDataException($"Неизвестный заполнитель в {template}.txt.");
    }

    private static string Replace(string template, ActionSpec action, string effectTemplate) => template
        .Replace("{{Action}}", action.Action, StringComparison.Ordinal)
        .Replace("{{Role}}", action.Role, StringComparison.Ordinal)
        .Replace("{{Method}}", action.Method, StringComparison.Ordinal)
        .Replace("{{AdapterParams}}", action.AdapterParams, StringComparison.Ordinal)
        .Replace("{{AdapterArgs}}", action.AdapterArgs, StringComparison.Ordinal)
        .Replace("{{Effects}}", RenderEffects(action, effectTemplate), StringComparison.Ordinal);

    private static string RenderEffects(ActionSpec action, string template)
    {
        var lines = action.Effects.Select(effect => RenderEffect(effect, template)).ToArray();
        return string.Join("\n        ", lines);
    }

    private static string RenderEffect(EffectSpec effect, string template)
    {
        var guard = string.IsNullOrEmpty(effect.When) ? "" : $"if ({effect.When}) ";
        return template
            .Replace("{{Guard}}", guard, StringComparison.Ordinal)
            .Replace("{{Receiver}}", effect.Receiver, StringComparison.Ordinal)
            .Replace("{{Verb}}", effect.Verb, StringComparison.Ordinal)
            .Replace("{{Args}}", string.Join(", ", effect.Args), StringComparison.Ordinal);
    }

    private sealed record ActionSpec(string Action, int Code, string Role, string Method,
        string AdapterParams, string AdapterArgs, IReadOnlyList<EffectSpec> Effects);
    private sealed record EffectSpec(string Verb, string Receiver, IReadOnlyList<string> Args, string? When);
    private sealed record RuleStageSpec(string Name, string? When);
}
