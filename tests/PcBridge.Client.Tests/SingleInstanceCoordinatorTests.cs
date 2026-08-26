using PcBridge.Client.Services;

namespace PcBridge.Client.Tests;

public sealed class SingleInstanceCoordinatorTests
{
    [Fact]
    public async Task Second_instance_signals_the_primary_instead_of_remaining_running()
    {
        var instanceKey = $"pcbridge-test-{Guid.NewGuid():N}";
        using var primary = new SingleInstanceCoordinator(instanceKey);
        using var secondary = new SingleInstanceCoordinator(instanceKey);
        var restored = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        Assert.True(primary.IsPrimary);
        Assert.False(secondary.IsPrimary);
        primary.StartListening(() => restored.TrySetResult(true));

        secondary.SignalPrimary();

        await restored.Task.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Installed_and_separate_portable_locations_use_distinct_instance_keys()
    {
        var first = SingleInstanceCoordinator.CreateInstanceKey(
            PcBridge.Client.Distribution.AppDistributionKind.Installed,
            @"C:\Program Files\PCBridge");
        var same = SingleInstanceCoordinator.CreateInstanceKey(
            PcBridge.Client.Distribution.AppDistributionKind.Installed,
            @"c:\program files\pcbridge\");
        var portable = SingleInstanceCoordinator.CreateInstanceKey(
            PcBridge.Client.Distribution.AppDistributionKind.Portable,
            @"E:\PCBridge");

        Assert.Equal(first, same);
        Assert.NotEqual(first, portable);
    }
}
