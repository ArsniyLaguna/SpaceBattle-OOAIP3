using System.Text.RegularExpressions;

namespace SpaceBattle.CodeGen;

/// <summary>Создаёт исходники действия из отдельных шаблонов; не выполняет игровой код.</summary>
public sealed class CodeGenerator
{
    private static readonly string[] Names = ["Adapter", "Command", "Registration"];
    private static readonly Regex Placeholder = new(@"\{\{[A-Za-z]+\}\}", RegexOptions.CultureInvariant);

    public IReadOnlyDictionary<string, string> Generate(string templateDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateDirectory);
        var values = new Dictionary<string, string>
        {
            ["{{Action}}"] = "Move",
            ["{{Role}}"] = "IMovable",
            ["{{Method}}"] = "Move"
        };
        var result = new Dictionary<string, string>();
        foreach (var name in Names)
        {
            var template = File.ReadAllText(Path.Combine(templateDirectory, name + ".txt"));
            foreach (var (key, value) in values) template = template.Replace(key, value, StringComparison.Ordinal);
            if (Placeholder.IsMatch(template))
                throw new InvalidDataException($"Неизвестный заполнитель в {name}.txt");
            result.Add(name + ".g.cs", template);
        }
        return result;
    }

    public void Write(string templateDirectory, string outputDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        var files = Generate(templateDirectory); // Не создавать частичный вывод при ошибке шаблона.
        Directory.CreateDirectory(outputDirectory);
        foreach (var (name, content) in files)
            File.WriteAllText(Path.Combine(outputDirectory, name), content);
    }
}
