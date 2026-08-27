using PcBridge.Client.Services;
using PcBridge.Core.Security;

namespace PcBridge.Client.Tests;

public sealed class ProfilePersistenceQueueTests
{
    [Fact]
    public async Task Enqueued_profiles_are_persisted_in_order_and_flush_waits_for_the_latest_snapshot()
    {
        var firstWriteGate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var firstWriteStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var savedNames = new List<string>();
        var queue = new ProfilePersistenceQueue(async (profile, ct) =>
        {
            savedNames.Add(profile.DisplayName);
            if (profile.DisplayName == "첫 프로필")
            {
                firstWriteStarted.TrySetResult();
                await firstWriteGate.Task.WaitAsync(ct);
            }
        });

        var first = queue.EnqueueAsync(Profile("첫 프로필"));
        var second = queue.EnqueueAsync(Profile("마지막 신뢰 프로필"));
        await firstWriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(["첫 프로필"], savedNames);
        Assert.False(second.IsCompleted);

        firstWriteGate.TrySetResult();
        await queue.FlushAsync().WaitAsync(TimeSpan.FromSeconds(2));
        await Task.WhenAll(first, second);

        Assert.Equal(["첫 프로필", "마지막 신뢰 프로필"], savedNames);
    }

    private static PortableProfile Profile(string name) =>
        new(Guid.NewGuid(), "secret", name, string.Empty, false, true);
}
