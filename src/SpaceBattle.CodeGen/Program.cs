using System.Text.Json;
using SpaceBattle.CodeGen;

if (args.Length is < 2 or > 3)
{
    Console.Error.WriteLine("Использование: CodeGen <папка шаблонов> <папка результата> [путь к спецификации]");
    return 1;
}
try
{
    var specification = args.Length == 3 ? args[2] : Path.Combine("codegen", "actions.json");
    new CodeGenerator().Write(args[0], args[1], specification);
    Console.WriteLine("Исходники действий созданы по шаблонам и спецификации.");
    return 0;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or JsonException or InvalidDataException)
{
    Console.Error.WriteLine($"Ошибка генерации: {error.Message}");
    return 1;
}
