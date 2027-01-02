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
        int? lastError = null;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try { return new StorageLease(directory); }
            catch (IOException error) when (retryMilliseconds > 0 && IsContention(error))
            {
                if (lastError != error.HResult)
                {
                    lastError = error.HResult;
                    Console.Error.WriteLine($"Cannot acquire writer.lock, retrying {directory} ({error.HResult}): {error.Message}");
                }
                await Task.Delay(retryMilliseconds, token);
            }
        }
    }

    // ERROR_SHARING_VIOLATION либо EWOULDBLOCK от flock.
    private static bool IsContention(IOException error) =>
        (error.HResult & 0xffff) == (OperatingSystem.IsWindows() ? 32 : OperatingSystem.IsMacOS() ? 35 : 11);

    public void Dispose() => _handle.Dispose();
}
