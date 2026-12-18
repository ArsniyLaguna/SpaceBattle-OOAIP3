namespace SpaceBattle.CodeGen;

internal static class GeneratedFileWriter
{
    public static void Write(string outputDirectory, IReadOnlyDictionary<string, string> files)
    {
        if (Directory.Exists(outputDirectory))
            foreach (var existing in Directory.EnumerateFiles(outputDirectory, "*.g.cs"))
                if (!files.ContainsKey(Path.GetFileName(existing)))
                    throw new InvalidDataException($"Найден лишний файл генерации: {Path.GetFileName(existing)}. Удалите его после проверки.");
        Directory.CreateDirectory(outputDirectory);
        foreach (var (name, content) in files)
            File.WriteAllText(Path.Combine(outputDirectory, name), content);
    }
}
