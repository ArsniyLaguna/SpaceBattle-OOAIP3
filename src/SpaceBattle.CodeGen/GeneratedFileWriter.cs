namespace SpaceBattle.CodeGen;

internal static class GeneratedFileWriter
{
    public static void Write(string outputDirectory, IReadOnlyDictionary<string, string> files)
    {
        Directory.CreateDirectory(outputDirectory);
        foreach (var path in Directory.EnumerateFiles(outputDirectory, "*.g.cs"))
        {
            var name = Path.GetFileName(path);
            SpecificationFields.Require(files.ContainsKey(name),
                $"Найден лишний файл генерации: {name}. Удалите его после проверки.");
        }
        foreach (var (name, content) in files)
            File.WriteAllText(Path.Combine(outputDirectory, name), content);
    }
}
