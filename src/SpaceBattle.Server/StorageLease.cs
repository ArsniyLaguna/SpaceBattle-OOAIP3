namespace SpaceBattle.Server;

/// <summary>Один владелец каталога до завершения всех игровых обработчиков.</summary>
public sealed class StorageLease : IDisposable
{
    private readonly FileStream _handle;

    public StorageLease(string directory)
    {
        Directory.CreateDirectory(directory);
        _handle = new FileStream(Path.Combine(directory, "writer.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
    }

    public static async Task<StorageLease> Acquire(string directory, int retryMilliseconds, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try { return new StorageLease(directory); }
            catch (IOException) when (retryMilliseconds > 0)
            {
                await Task.Delay(retryMilliseconds, token);
            }
        }
    }

    public void Dispose() => _handle.Dispose();
}
