using PcBridge.Core.Domain;
using static PcBridge.Core.Tests.TransferLifecycleTests;

namespace PcBridge.Core.Tests;

public sealed class HistoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 21, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void GetHistory_returns_only_transfers_involving_the_viewer()
    {
        var fixture = BridgeFixture.Create();
        fixture.Service.CreateTransfer(fixture.Sender, [fixture.Receiver], fixture.Manifest, Now);

        var receiverHistory = fixture.Service.GetHistory(fixture.Receiver);
        var unrelatedHistory = fixture.Service.GetHistory(fixture.Unrelated);

        Assert.Single(receiverHistory);
        Assert.Empty(unrelatedHistory);
    }

    [Fact]
    public void DeleteHistory_removes_the_record_for_every_participant()
    {
        var fixture = BridgeFixture.Create();
        var transfer = fixture.Service.CreateTransfer(
            fixture.Sender,
            [fixture.Receiver],
            fixture.Manifest,
            Now).Value!;

        var deleted = fixture.Service.DeleteHistory(fixture.Receiver, [transfer.Id]);

        Assert.True(deleted.IsSuccess);
        Assert.Equal(1, deleted.Value);
        Assert.Empty(fixture.Service.GetHistory(fixture.Sender));
        Assert.Empty(fixture.Service.GetHistory(fixture.Receiver));
    }
}
