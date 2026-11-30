using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SpaceBattle.CodeGen;

/// <summary>Читает описание игровых действий и создаёт исходники из трёх текстовых шаблонов.</summary>
public sealed class CodeGenerator
{
    private static readonly string[] Names = ["Adapter", "Command", "Registration"];
    private static readonly Regex Identifier = new(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);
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
    private sealed record ActionSpec
    {
        public required string Name { get; init; }
        public required string Role { get; init; }
        public required string Method { get; init; }
    }
    private sealed record Specification { public required ActionSpec[] Actions { get; init; } }

    /// <summary>Все результаты готовятся в памяти до какой-либо записи на диск.</summary>
    public IReadOnlyDictionary<string, string> Generate(string templateDirectory, string specificationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(specificationPath);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
        var spec = JsonSerializer.Deserialize<Specification>(File.ReadAllText(specificationPath), options)
                   ?? throw new InvalidDataException("Описание действий пусто.");
        if (spec.Actions is null || spec.Actions.Length == 0)
            throw new InvalidDataException("Нужно описать хотя бы одно действие.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var action in spec.Actions)
        {
            if (action is null || !Valid(action.Name) || !Valid(action.Role) || !Valid(action.Method))
                throw new InvalidDataException("Имена действия, роли и метода должны быть корректными идентификаторами C#.");
            if (!seen.Add(action.Name)) throw new InvalidDataException($"Имя действия '{action.Name}' повторяется.");
        }
        var templates = Names.ToDictionary(name => name, name => File.ReadAllText(Path.Combine(templateDirectory, name + ".txt")));
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var action in spec.Actions)
        {
            foreach (var (name, original) in templates)
            {
                var text = original.Replace("{{Action}}", action.Name, StringComparison.Ordinal)
                    .Replace("{{Role}}", action.Role, StringComparison.Ordinal)
                    .Replace("{{Method}}", action.Method, StringComparison.Ordinal);
                if (text.Contains("{{", StringComparison.Ordinal) || text.Contains("}}", StringComparison.Ordinal))
                    throw new InvalidDataException($"Неизвестный или незавершённый заполнитель в {name}.txt");
                result.Add($"{action.Name}.{name}.g.cs", text);
            }
        }
        return result;
    }

    public void Write(string templateDirectory, string outputDirectory, string specificationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        var files = Generate(templateDirectory, specificationPath);
        // Нельзя молча оставлять устаревшие .g.cs при удалении действия или шаблона.
        // Ничьи другие файлы не удаляем: явно просим убрать только лишний генерированный исходник.
        if (Directory.Exists(outputDirectory))
        {
            foreach (var existing in Directory.EnumerateFiles(outputDirectory, "*.g.cs"))
                if (!files.ContainsKey(Path.GetFileName(existing)))
                    throw new InvalidDataException($"Найден лишний файл генерации: {Path.GetFileName(existing)}. Удалите его после проверки.");
        }
        Directory.CreateDirectory(outputDirectory);
        foreach (var (name, content) in files)
            File.WriteAllText(Path.Combine(outputDirectory, name), content);
    }

    private static bool Valid(string? value) => value is not null && Identifier.IsMatch(value) && !Keywords.Contains(value);
}
