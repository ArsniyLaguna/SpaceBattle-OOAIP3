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
        foreach (var name in files.Keys)
            SpecificationFields.Require(!Directory.Exists(Path.Combine(outputDirectory, name)),
                $"Вместо файла {name} найден каталог.");
        foreach (var (name, content) in files)
            File.WriteAllText(Path.Combine(outputDirectory, name), content);
    }
}
