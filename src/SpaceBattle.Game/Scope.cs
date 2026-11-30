namespace SpaceBattle.Game;

/// <summary>
/// Именованные зависимости с явной родительской областью. Регистрации закрываются перед
/// публикацией; этот класс не синхронизирует доступ к изменяемым объектам внутри области.
/// </summary>
public sealed class Scope(Scope? parent = null)
{
    private readonly Dictionary<string, object> _values = new(StringComparer.Ordinal);
    private bool _sealed;

    public void Register<T>(string name, T value) where T : notnull
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(value);
        if (_sealed) throw new InvalidOperationException("Область уже закрыта для изменений.");
        _values.Add(name, value);
    }

    public void Seal()
    {
        // Иначе после публикации дочерней области её зависимости можно изменить через родителя.
        if (parent is not null && !parent._sealed)
            throw new InvalidOperationException("Сначала закройте для изменений родительскую область.");
        _sealed = true;
    }

    public T Resolve<T>(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (_values.TryGetValue(name, out var value))
            return value is T typed ? typed : throw new InvalidOperationException($"Зависимость '{name}' имеет другой тип.");
        return parent is not null ? parent.Resolve<T>(name) : throw new KeyNotFoundException($"Зависимость '{name}' не найдена.");
    }
}
