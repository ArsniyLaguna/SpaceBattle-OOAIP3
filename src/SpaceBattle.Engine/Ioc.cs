namespace SpaceBattle.Engine;

/// <summary>Разрешает зависимости в текущей области потока; областями управляет владелец контейнера.</summary>
public sealed class Ioc(Scope root)
{
    private readonly ThreadLocal<ScopeLease?> _current = new();
    public Scope Root { get; } = root ?? throw new ArgumentNullException(nameof(root));
    public Scope Current => _current.Value?.Scope ?? Root;

    public T Resolve<T>(string name, params object?[] args) => Current.Resolve<T>(name, args);

    /// <summary>Временный выбор области; вложенные вызовы и ошибки восстанавливают предыдущую область.</summary>
    public IDisposable Enter(Scope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var lease = new ScopeLease(this, scope, _current.Value, Environment.CurrentManagedThreadId);
        _current.Value = lease;
        return lease;
    }

    private sealed class ScopeLease(Ioc owner, Scope scope, ScopeLease? previous, int threadId) : IDisposable
    {
        private bool _disposed;
        public Scope Scope { get; } = scope;
        public void Dispose()
        {
            if (_disposed) return;
            if (Environment.CurrentManagedThreadId != threadId || !ReferenceEquals(owner._current.Value, this))
                throw new InvalidOperationException("Области следует закрывать в обратном порядке в том же потоке.");
            owner._current.Value = previous;
            _disposed = true;
        }
    }
}
