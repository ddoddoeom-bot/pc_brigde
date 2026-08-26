using PcBridge.Core.Domain;

namespace PcBridge.Core.Tests;

public sealed class TransferLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 21, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateTransfer_rejects_a_receive_only_sender()
    {
        var fixture = BridgeFixture.Create(senderReceiveOnly: true);

        var result = fixture.Service.CreateTransfer(
            fixture.Sender,
            [fixture.Receiver],
            fixture.Manifest,
            Now);

        Assert.False(result.IsSuccess);
        Assert.Equal(BridgeError.ReceiveOnly, result.Error);
    }

    [Fact]
    public void MarkUploaded_rejects_file_bytes_before_any_recipient_accepts()
    {
        var fixture = BridgeFixture.Create();
        var transfer = fixture.Service.CreateTransfer(
            fixture.Sender,
            [fixture.Receiver],
            fixture.Manifest,
            Now).Value!;

        var result = fixture.Service.MarkUploaded(fixture.Sender, transfer.Id, Now.AddSeconds(10));

        Assert.False(result.IsSuccess);
        Assert.Equal(BridgeError.AcceptanceRequired, result.Error);
    }

    [Fact]
    public void CompleteDelivery_requires_ready_payload_and_matching_hash()
    {
        var fixture = BridgeFixture.Create();
        var transfer = fixture.Service.CreateTransfer(
            fixture.Sender,
            [fixture.Receiver],
            fixture.Manifest,
            Now).Value!;
        fixture.Service.RespondToTransfer(fixture.Receiver, transfer.Id, true, Now.AddSeconds(5));
        fixture.Service.MarkUploaded(fixture.Sender, transfer.Id, Now.AddSeconds(10));

        var mismatch = fixture.Service.CompleteDelivery(
            fixture.Receiver,
            transfer.Id,
            "BAD-HASH",
            Now.AddSeconds(20));
        var completed = fixture.Service.CompleteDelivery(
            fixture.Receiver,
            transfer.Id,
            fixture.Manifest.Sha256,
            Now.AddSeconds(25));

        Assert.Equal(BridgeError.HashMismatch, mismatch.Error);
        Assert.True(completed.IsSuccess);
        Assert.Equal(DeliveryStatus.Completed, completed.Value!.Deliveries[fixture.Receiver].Status);
        Assert.Equal(Now.AddSeconds(25), completed.Value.Deliveries[fixture.Receiver].CompletedAtUtc);
    }

    [Fact]
    public void Recipient_accepting_after_upload_is_immediately_ready_to_download()
    {
        var fixture = BridgeFixture.Create();
        fixture.State.Devices[fixture.Sender].TrustedDeviceIds.Add(fixture.Unrelated);
        fixture.State.Devices[fixture.Unrelated].TrustedDeviceIds.Add(fixture.Sender);
        var transfer = fixture.Service.CreateTransfer(
            fixture.Sender,
            [fixture.Receiver, fixture.Unrelated],
            fixture.Manifest,
            Now).Value!;
        fixture.Service.RespondToTransfer(fixture.Receiver, transfer.Id, true, Now.AddSeconds(5));
        fixture.Service.MarkUploaded(fixture.Sender, transfer.Id, Now.AddSeconds(10));

        var lateAcceptance = fixture.Service.RespondToTransfer(
            fixture.Unrelated,
            transfer.Id,
            true,
            Now.AddSeconds(20));

        Assert.True(lateAcceptance.IsSuccess);
        Assert.Equal(DeliveryStatus.Ready, lateAcceptance.Value!.Deliveries[fixture.Unrelated].Status);
    }

    [Fact]
    public void Recipient_can_cancel_an_accepted_or_ready_delivery()
    {
        var fixture = BridgeFixture.Create();
        var transfer = fixture.Service.CreateTransfer(
            fixture.Sender,
            [fixture.Receiver],
            fixture.Manifest,
            Now).Value!;
        fixture.Service.RespondToTransfer(fixture.Receiver, transfer.Id, true, Now.AddSeconds(5));
        fixture.Service.MarkUploaded(fixture.Sender, transfer.Id, Now.AddSeconds(10));

        var cancelled = fixture.Service.CancelTransfer(
            fixture.Receiver,
            transfer.Id,
            Now.AddSeconds(15));

        Assert.True(cancelled.IsSuccess);
        Assert.Equal(DeliveryStatus.Cancelled, cancelled.Value!.Deliveries[fixture.Receiver].Status);
        Assert.Equal(Now.AddSeconds(15), cancelled.Value.Deliveries[fixture.Receiver].RespondedAtUtc);
    }

    [Fact]
    public void Sender_cancel_marks_every_unfinished_delivery_cancelled()
    {
        var fixture = BridgeFixture.Create();
        var transfer = fixture.Service.CreateTransfer(
            fixture.Sender,
            [fixture.Receiver],
            fixture.Manifest,
            Now).Value!;

        var cancelled = fixture.Service.CancelTransfer(
            fixture.Sender,
            transfer.Id,
            Now.AddSeconds(5));

        Assert.True(cancelled.IsSuccess);
        Assert.All(cancelled.Value!.Deliveries.Values, delivery =>
            Assert.Equal(DeliveryStatus.Cancelled, delivery.Status));
    }

    internal sealed record BridgeFixture(
        BridgeState State,
        BridgeService Service,
        Guid Sender,
        Guid Receiver,
        Guid Unrelated,
        TransferManifest Manifest)
    {
        public static BridgeFixture Create(bool senderReceiveOnly = false)
        {
            var state = new BridgeState();
            var service = new BridgeService(state, new RandomCodeGenerator());
            var sender = Guid.NewGuid();
            var receiver = Guid.NewGuid();
            var unrelated = Guid.NewGuid();
            service.RegisterDevice(sender, "sender", "집 USB", "HOME-PC", senderReceiveOnly, Now);
            service.RegisterDevice(receiver, "receiver", "학원 USB", "ACADEMY-PC", false, Now);
            service.RegisterDevice(unrelated, "unrelated", "와이프 USB", "WIFE-PC", false, Now);
            state.Devices[sender].TrustedDeviceIds.Add(receiver);
            state.Devices[receiver].TrustedDeviceIds.Add(sender);

            var manifest = new TransferManifest(
                "수업자료.zip",
                1_820_000_000,
                "6B86B273FF34FCE19D6B804EFF5A3F5747ADA4EAA22F1D49C01E52DDB7875B4B",
                [new TransferFile("수업자료.zip", 1_820_000_000)]);
            return new BridgeFixture(state, service, sender, receiver, unrelated, manifest);
        }
    }
}
