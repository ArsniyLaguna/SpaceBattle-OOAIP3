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
            catch (IOException error) when (retryMilliseconds > 0)
            {
                if (lastError != error.HResult)
                {
                    lastError = error.HResult;
                    var busy = OperatingSystem.IsWindows() ? (error.HResult & 0xffff) is 32 or 33
                        : error.HResult == (OperatingSystem.IsMacOS() ? 35 : 11);
                    var reason = busy ? "Active writer" : "Storage error";
                    Console.Error.WriteLine($"{reason}, retrying {directory} ({error.HResult}): {error.Message}");
                }
                await Task.Delay(retryMilliseconds, token);
            }
        }
    }

    public void Dispose() => _handle.Dispose();
}
