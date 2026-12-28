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
        var error = $"Зависимость '{name}' не принимает аргументы.";
        Add(name, (_, args) =>
        {
            Guard.Argument(args.Length == 0, error);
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
        Guard.State(!_sealed, "Область уже закрыта для изменений.");
        _values.Add(name, resolve);
    }

    public void Seal()
    {
        // Иначе после публикации дочерней области её зависимости можно изменить через родителя.
        Guard.State(parent is not { _sealed: false }, "Сначала закройте для изменений родительскую область.");
        _sealed = true;
    }

    public T Resolve<T>(string name, params object?[] args)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(args);
        var resolve = Find(name) ?? throw new KeyNotFoundException($"Зависимость '{name}' не найдена.");
        var value = resolve(this, args);
        Guard.Require(value is T, name, static key =>
            new InvalidOperationException($"Зависимость '{key}' имеет другой тип."));
        return (T)value;
    }

    private Func<Scope, object?[], object?>? Find(string name) =>
        _values.GetValueOrDefault(name) ?? parent?.Find(name);

    /// <summary>Проверяет тип аргумента фабрики до построения команды.</summary>
    public static T Argument<T>(object?[] args, int index)
    {
        ArgumentNullException.ThrowIfNull(args);
        Guard.Require((uint)index < (uint)args.Length && args[index] is T, index, static position =>
            new ArgumentException($"Аргумент {position} должен иметь тип {typeof(T).Name}.", nameof(args)));
        return (T)args[index]!;
    }
}
