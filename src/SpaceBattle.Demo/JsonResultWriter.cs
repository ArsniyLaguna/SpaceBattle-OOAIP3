using System.Text.Json;
using SpaceBattle.Game.Match;

namespace SpaceBattle.Demo;

internal static class JsonResultWriter
{
    public static void Prepare(string output, params string[] inputs)
    {
        output = Path.GetFullPath(output);
        if (Directory.Exists(output)) throw new IOException("Вместо файла результата указан каталог.");
        var target = PhysicalPath(output);
        if (inputs.Any(input => string.Equals(PhysicalPath(input), target, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Файлы настроек и результата должны различаться.");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    }

    // Учитываем ссылки как на сам файл, так и на его родительские каталоги.
    private static string PhysicalPath(string path, int remaining = 40)
    {
        if (remaining == 0) throw new IOException("Слишком много символических ссылок.");
        var root = Path.GetPathRoot(path)!;
        var current = root;
        foreach (var part in path[root.Length..].Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, part);
            FileSystemInfo entry = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (entry.LinkTarget != null)
                current = PhysicalPath(entry.ResolveLinkTarget(true)!.FullName, remaining - 1);
        }
        return current;
    }

    public static void Write(string path, MatchResult result)
    {
        var fullPath = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(fullPath)!, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                JsonSerializer.Serialize(stream, result, new JsonSerializerOptions { WriteIndented = true });
            File.Move(temporary, fullPath, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
