using Xunit;

namespace SpaceBattle.Tests;

public class ProcessorTests
{
    [Fact]
    public async Task SerializesConcurrentProducersAndDrainsAfterErrors()
    {
        var queue = CommandProcessor.Start(8);
        var count = 0;
        await Assert.ThrowsAsync<FormatException>(() => queue.Submit<int>(() => throw new FormatException()));
        await Task.WhenAll(Enumerable.Range(0, 500).Select(_ => Task.Run(() => queue.EnqueueAsync(() => ++count))));
        var last = queue.Submit(() => ++count);
        await queue.SoftStop();
        Assert.Equal(501, await last);
        Assert.Throws<QueueUnavailableException>(() => { _ = queue.Submit(() => 0); });
    }

    [Fact]
    public async Task HardStopCancelsPendingWorkButLetsCurrentCommandFinish()
    {
        var queue = CommandProcessor.Start(1);
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = queue.Submit(() => { entered.SetResult(); return release.Wait(TimeSpan.FromSeconds(5)); });
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var pending = queue.Submit(() => 1);
        Assert.Throws<QueueUnavailableException>(() => { _ = queue.Submit(() => 0); });
        var stop = queue.HardStop();
        release.Set();
        await stop;
        Assert.True(await running);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }
}
