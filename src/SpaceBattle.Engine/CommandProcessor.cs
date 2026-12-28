using System.Threading.Channels;

namespace SpaceBattle.Engine;

/// <summary>Один исполнитель. Ошибка возвращается отправителю конкретного задания.</summary>
public sealed class CommandProcessor
{
    private interface IWork : ICommand { void Cancel(); }

    private sealed class Work<T>(Func<T> run) : IWork
    {
        internal readonly TaskCompletionSource<T> Reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Cancel() => Reply.TrySetCanceled();
        public void Execute()
        {
            try { Reply.SetResult(run()); }
            catch (Exception error) { Reply.SetException(error); }
        }
    }

    private readonly Channel<IWork> _queue;
    private readonly Task _loop;
    private volatile Action<IWork> _processWork = static work => work.Execute();

    private CommandProcessor(int capacity)
    {
        _queue = Channel.CreateBounded<IWork>(new BoundedChannelOptions(capacity) { SingleReader = true });
        _loop = Process();
    }

    public static CommandProcessor Start(int capacity) => new(capacity);

    public Task<T> Submit<T>(Func<T> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var work = new Work<T>(run);
        QueueUnavailableException.ThrowIfUnavailable(!_queue.Writer.TryWrite(work));
        return work.Reply.Task;
    }

    // Служебные операции (например, остановка сессии) нельзя терять при заполнении.
    public async Task<T> EnqueueAsync<T>(Func<T> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var work = new Work<T>(run);
        await _queue.Writer.WriteAsync(work);
        return await work.Reply.Task;
    }

    private async Task Process()
    {
        await foreach (var work in _queue.Reader.ReadAllAsync())
            _processWork(work);
    }

    public Task SoftStop()
    {
        _queue.Writer.TryComplete();
        return _loop;
    }

    public Task HardStop()
    {
        _processWork = static work => work.Cancel();
        return SoftStop();
    }
}

public sealed class QueueUnavailableException : InvalidOperationException
{
    public static void ThrowIfUnavailable(bool unavailable)
    {
        if (unavailable) throw new QueueUnavailableException();
    }
}
