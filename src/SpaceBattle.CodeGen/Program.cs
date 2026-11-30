using SpaceBattle.CodeGen;

if (args.Length != 2)
{
    Console.Error.WriteLine("Использование: CodeGen <папка шаблонов> <папка результата>");
    return 1;
}
try
{
    new CodeGenerator().Write(args[0], args[1]);
    Console.WriteLine("Созданы адаптер, команда и регистрация движения.");
    return 0;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
{
    Console.Error.WriteLine($"Ошибка генерации: {error.Message}");
    return 1;
}
