using System.Text.Json;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed partial class ServerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DuplicateFieldsAreRejectedInEitherCopy(bool primary)
    {
        var directory = _dir.FullName;
        var key = new string('A', 64);
        var user = new JsonUsers(directory).Register(key, 1000);
        var file = Path.Combine(directory, "users.json");
        var damaged = primary ? file : file + ".bak";
        var valid = File.ReadAllText(file);
        File.WriteAllText(damaged, "{\"Results\":{}," + valid[1..]);
        Assert.Equal(user, new JsonUsers(directory).Find(key));
        Assert.Equal(valid, File.ReadAllText(damaged));
    }

    [Fact]
    public void FormattingDoesNotChangeTheDatabase()
    {
        var directory = _dir.FullName;
        var key = new string('A', 64);
        var user = new JsonUsers(directory).Register(key, 1000, "Пилот");
        var path = Path.Combine(directory, "users.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        File.WriteAllText(path, JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        Assert.Equal(user, new JsonUsers(directory).Find(key));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NewestValidRevisionWinsRegardlessOfFilename(bool stalePrimary)
    {
        var directory = _dir.FullName;
        var key = new string('A', 64);
        var users = new JsonUsers(directory);
        users.Register(key, 1000);
        var file = Path.Combine(directory, "users.json");
        var older = File.ReadAllText(file);
        var renamed = users.Rename(key, "Новый");
        File.WriteAllText(stalePrimary ? file : file + ".bak", older);
        Assert.Equal(renamed, new JsonUsers(directory).Find(key));
        Assert.Equal(File.ReadAllText(file), File.ReadAllText(file + ".bak"));
    }

    [Fact]
    public void ConflictingSameRevisionDoesNotOverwriteEitherFile()
    {
        var directory = _dir.FullName;
        var key = new string('A', 64);
        var users = new JsonUsers(directory);
        users.Register(key, 1000);
        var file = Path.Combine(directory, "users.json");
        var fork = new JsonUsers(directory);
        users.Rename(key, "Первый");
        var first = File.ReadAllText(file);
        fork.Rename(key, "Второй");
        var second = File.ReadAllText(file);
        File.WriteAllText(file + ".bak", first);
        Assert.Throws<InvalidDataException>(() => new JsonUsers(directory));
        Assert.Equal(second, File.ReadAllText(file));
        Assert.Equal(first, File.ReadAllText(file + ".bak"));
    }
}
