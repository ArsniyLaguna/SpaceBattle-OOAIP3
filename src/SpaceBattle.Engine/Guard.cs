using System.Diagnostics.CodeAnalysis;

namespace SpaceBattle.Engine;

/// <summary>Общие проверки контрактов с сохранением типа и сообщения ошибки.</summary>
public static class Guard
{
    public static void Data([DoesNotReturnIf(false)] bool valid, string message) =>
        Require(valid, message, static text => new InvalidDataException(text));

    public static void Argument([DoesNotReturnIf(false)] bool valid, string message, string? paramName = null) =>
        Require(valid, (message, paramName), static info => new ArgumentException(info.message, info.paramName));

    public static void State([DoesNotReturnIf(false)] bool valid, string message) =>
        Require(valid, message, static text => new InvalidOperationException(text));

    public static void Range([DoesNotReturnIf(false)] bool valid, string paramName) =>
        Require(valid, paramName, static name => new ArgumentOutOfRangeException(name));

    public static void Range([DoesNotReturnIf(false)] bool valid, string paramName, string message) =>
        Require(valid, (paramName, message), static info => new ArgumentOutOfRangeException(info.paramName, info.message));

    public static void Io([DoesNotReturnIf(false)] bool valid, string message) =>
        Require(valid, message, static text => new IOException(text));

    internal static void Require<T>([DoesNotReturnIf(false)] bool valid, T details, Func<T, Exception> error)
    {
        if (!valid) throw error(details);
    }
}
