namespace SpaceBattle.Engine;

/// <summary>
/// Именованные зависимости с явной родительской областью. Регистрации закрываются перед
/// публикацией; этот класс не синхронизирует доступ к изменяемым объектам внутри области.
/// </summary>
public sealed class Scope(Scope? parent = null)
{
    private readonly Dictionary<string, Func<Scope, object?[], object?>> _values = new(StringComparer.Ordinal);
    private bool _sealed;

    public void Register<T>(string name, T value) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(value);
        Add(name, (_, args) =>
        {
            if (args.Length != 0) throw new ArgumentException($"Зависимость '{name}' не принимает аргументы.");
            return value;
        });
    }

    /// <summary>Регистрирует фабрику; при наследовании она получает область, запросившую зависимость.</summary>
    public void RegisterFactory<T>(string name, Func<Scope, object?[], T> factory) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(factory);
        Add(name, (scope, args) => factory(scope, args));
    }

    private void Add(string name, Func<Scope, object?[], object?> resolve)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (_sealed) throw new InvalidOperationException("Область уже закрыта для изменений.");
        _values.Add(name, resolve);
    }

    public void Seal()
    {
        // Иначе после публикации дочерней области её зависимости можно изменить через родителя.
        if (parent is not null && !parent._sealed)
            throw new InvalidOperationException("Сначала закройте для изменений родительскую область.");
        _sealed = true;
    }

    public T Resolve<T>(string name, params object?[] args)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(args);
        var value = Find(name, this, args);
        return value is T typed ? typed : throw new InvalidOperationException($"Зависимость '{name}' имеет другой тип.");
    }

    private object? Find(string name, Scope requestingScope, object?[] args)
    {
        if (_values.TryGetValue(name, out var resolve))
            return resolve(requestingScope, args);
        return parent is not null ? parent.Find(name, requestingScope, args)
            : throw new KeyNotFoundException($"Зависимость '{name}' не найдена.");
    }

    /// <summary>Проверяет тип аргумента фабрики до построения команды.</summary>
    public static T Argument<T>(object?[] args, int index)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (index < 0 || index >= args.Length || args[index] is not T value)
            throw new ArgumentException($"Аргумент {index} должен иметь тип {typeof(T).Name}.", nameof(args));
        return value;
    }
}
