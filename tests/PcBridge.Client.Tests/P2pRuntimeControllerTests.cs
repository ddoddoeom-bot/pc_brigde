using PcBridge.Client.P2p;

namespace PcBridge.Client.Tests;

public sealed class P2pRuntimeControllerTests
{
    [Fact]
    public async Task Dispose_awaits_transfer_shutdown_before_disposing_the_session()
    {
        var order = new List<string>();
        var transferGate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var transfers = new AsyncDisposeProbe(async () =>
        {
            order.Add("transfers-start");
            await transferGate.Task;
            order.Add("transfers-end");
        });
        var session = new AsyncDisposeProbe(() =>
        {
            order.Add("session");
            return Task.CompletedTask;
        });
        var runtime = new P2pRuntimeController(transfers, session);

        var disposeTask = runtime.DisposeAsync().AsTask();
        await WaitUntilAsync(() => order.Contains("transfers-start"));
        Assert.DoesNotContain("session", order);

        transferGate.TrySetResult();
        await disposeTask.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(["transfers-start", "transfers-end", "session"], order);
        await runtime.DisposeAsync();
        Assert.Equal(1, transfers.DisposeCount);
        Assert.Equal(1, session.DisposeCount);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(2);
        while (!condition() && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(10);
        }
        Assert.True(condition());
    }

    private sealed class AsyncDisposeProbe(Func<Task> dispose) : IAsyncDisposable
    {
        public int DisposeCount { get; private set; }

        public async ValueTask DisposeAsync()
        {
            DisposeCount++;
            await dispose();
        }
    }
}
