namespace SpaceBattle.Server;

/// <summary>Правило отображаемого имени: одна проверка для регистрации и загрузки профилей.</summary>
public static class DisplayName
{
    public const int MinLength = 2;
    public const int MaxLength = 20;

    public static string Default(string playerId) => "Игрок-" + playerId[..4].ToUpperInvariant();

    public static bool IsValid(string? name) =>
        name is not null && name.Length is >= MinLength and <= MaxLength &&
        name.Trim() == name && name.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ');

    /// <summary>Имя из запроса либо значение по умолчанию из идентификатора профиля.</summary>
    public static string For(string playerId, string? requested) =>
        requested is null ? Default(playerId)
        : IsValid(requested) ? requested
        : throw new ArgumentException("Некорректное имя игрока.", nameof(requested));
}
