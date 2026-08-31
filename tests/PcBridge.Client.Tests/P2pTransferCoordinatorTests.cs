using PcBridge.Client.P2p;
using PcBridge.Client.Services;
using PcBridge.Core.Contracts;
using PcBridge.Core.P2p;
using PcBridge.Core.Portable;
using PcBridge.Core.Security;
using System.Security.Cryptography;

namespace PcBridge.Client.Tests;

public sealed class P2pTransferCoordinatorTests : IDisposable
{
    private static readonly Guid DefaultSpaceId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"pcbridge-direct-transfer-{Guid.NewGuid():N}");

    [Fact]
    public async Task Sender_does_not_send_chunks_until_receiver_accepts_and_resumes()
    {
        var context = CreateContext();
        var data = CreateData(DirectTransferSession.ChunkSize * 2);
        var source = Path.Combine(_root, "보낼자료.bin");
        await File.WriteAllBytesAsync(source, data);
        var payload = Prepared(source, data);

        var handle = await context.Coordinator.OfferAsync(context.Peer, payload);
        Assert.Empty(context.Transport.SentChunks);

        context.Session.Deliver(
            handle.ConnectionId,
            context.Peer,
            P2pTransferMessageKinds.Decision,
            new TransferDecision(handle.TransferId, true));
        Assert.Empty(context.Transport.SentChunks);
        context.Session.Deliver(
            handle.ConnectionId,
            context.Peer,
            P2pTransferMessageKinds.Resume,
            new TransferResume(handle.TransferId, 0));
        await context.Coordinator.WaitForIdleAsync();

        Assert.Equal(2, context.Transport.SentChunks.Count);
        Assert.All(context.Transport.SentChunks, chunk =>
            Assert.Equal(DirectTransferSession.ChunkSize, chunk.Data.Length));
    }

    [Fact]
    public async Task Sender_rejects_an_oversized_manifest_before_sending_the_offer()
    {
        var context = CreateContext();
        var data = CreateData(1);
        var source = Path.Combine(_root, "too-many-files.zip");
        await File.WriteAllBytesAsync(source, data);
        var manifest = new TransferManifestDto(
            Path.GetFileName(source),
            data.LongLength,
            Convert.ToHexString(SHA256.HashData(data)),
            Enumerable.Repeat(new TransferFileDto("item.txt", 1), P2pProtocolLimits.MaximumManifestFiles + 1).ToArray());

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            context.Coordinator.OfferAsync(context.Peer, new PreparedPayload(source, manifest, false)));

        Assert.Empty(context.Session.SentControls);
        Assert.Empty(await context.History.LoadAsync());
    }

    [Fact]
    public async Task A_different_trusted_peer_cannot_accept_or_resume_an_outgoing_transfer()
    {
        var context = CreateContext();
        var attacker = Peer("와이프 PC", Guid.NewGuid());
        context.Session.AddConnection(attacker, "attacker-connection");
        var data = CreateData(DirectTransferSession.ChunkSize);
        var source = Path.Combine(_root, "보낼자료.bin");
        await File.WriteAllBytesAsync(source, data);
        var statuses = new List<P2pTransferStatus>();
        context.Coordinator.TransferChanged += (_, args) => statuses.Add(args.Status);
        var handle = await context.Coordinator.OfferAsync(context.Peer, Prepared(source, data));

        context.Session.Deliver(
            "attacker-connection",
            attacker,
            P2pTransferMessageKinds.Decision,
            new TransferDecision(handle.TransferId, true));
        context.Session.Deliver(
            "attacker-connection",
            attacker,
            P2pTransferMessageKinds.Resume,
            new TransferResume(handle.TransferId, 0));
        await context.Coordinator.WaitForIdleAsync();

        Assert.DoesNotContain(P2pTransferStatus.Accepted, statuses);
        Assert.Empty(context.Transport.SentChunks);
    }

    [Fact]
    public async Task The_expected_peer_on_a_stale_connection_cannot_accept_an_outgoing_transfer()
    {
        var context = CreateContext();
        var data = CreateData(1024);
        var source = Path.Combine(_root, "연결검증.bin");
        await File.WriteAllBytesAsync(source, data);
        var statuses = new List<P2pTransferStatus>();
        context.Coordinator.TransferChanged += (_, args) => statuses.Add(args.Status);
        var handle = await context.Coordinator.OfferAsync(context.Peer, Prepared(source, data));

        context.Session.Deliver(
            "stale-connection",
            context.Peer,
            P2pTransferMessageKinds.Decision,
            new TransferDecision(handle.TransferId, true));
        await context.Coordinator.WaitForIdleAsync();

        Assert.DoesNotContain(P2pTransferStatus.Accepted, statuses);
    }

    [Fact]
    public async Task A_different_trusted_peer_cannot_acknowledge_an_outgoing_transfer()
    {
        var context = CreateContext();
        var attacker = Peer("와이프 PC", Guid.NewGuid());
        context.Session.AddConnection(attacker, "attacker-connection");
        var data = CreateData(8 * 1024 * 1024 + DirectTransferSession.ChunkSize);
        var source = Path.Combine(_root, "ACK검증.bin");
        await File.WriteAllBytesAsync(source, data);
        var handle = await context.Coordinator.OfferAsync(context.Peer, Prepared(source, data));
        context.Session.Deliver(
            handle.ConnectionId,
            context.Peer,
            P2pTransferMessageKinds.Decision,
            new TransferDecision(handle.TransferId, true));
        context.Session.Deliver(
            handle.ConnectionId,
            context.Peer,
            P2pTransferMessageKinds.Resume,
            new TransferResume(handle.TransferId, 0));
        await WaitUntilAsync(
            () => context.Transport.SentChunks.Count == 128,
            TimeSpan.FromSeconds(5));

        context.Session.Deliver(
            "attacker-connection",
            attacker,
            P2pTransferMessageKinds.Ack,
            new TransferAck(handle.TransferId, 8 * 1024 * 1024));
        await Task.Delay(150);

        Assert.Equal(128, context.Transport.SentChunks.Count);
        await context.Coordinator.DisposeAsync();
    }

    [Fact]
    public async Task A_different_trusted_peer_cannot_complete_or_cancel_an_outgoing_transfer()
    {
        var context = CreateContext();
        var attacker = Peer("와이프 PC", Guid.NewGuid());
        context.Session.AddConnection(attacker, "attacker-connection");
        var data = CreateData(1024);
        var source = Path.Combine(_root, "완료검증.bin");
        await File.WriteAllBytesAsync(source, data);
        var statuses = new List<P2pTransferStatus>();
        context.Coordinator.TransferChanged += (_, args) => statuses.Add(args.Status);
        var handle = await context.Coordinator.OfferAsync(context.Peer, Prepared(source, data));
        var hash = Convert.ToHexString(SHA256.HashData(data));

        context.Session.Deliver(
            "attacker-connection",
            attacker,
            P2pTransferMessageKinds.Completed,
            new TransferCompleted(handle.TransferId, hash));
        context.Session.Deliver(
            "attacker-connection",
            attacker,
            P2pTransferMessageKinds.Cancelled,
            new TransferCancelled(handle.TransferId, "공격자가 취소했습니다."));
        await context.Coordinator.WaitForIdleAsync();

        Assert.DoesNotContain(P2pTransferStatus.Completed, statuses);
        Assert.DoesNotContain(P2pTransferStatus.Cancelled, statuses);
    }

    [Fact]
    public async Task A_different_trusted_peer_cannot_cancel_an_incoming_transfer()
    {
        var context = CreateContext();
        var attacker = Peer("와이프 PC", Guid.NewGuid());
        context.Session.AddConnection(attacker, "attacker-connection");
        var data = CreateData(1024);
        var offer = Offer(Guid.NewGuid(), context.Peer, "받을자료.bin", data);
        var statuses = new List<P2pTransferStatus>();
        context.Coordinator.TransferChanged += (_, args) => statuses.Add(args.Status);
        context.Session.Deliver(
            "trusted-connection",
            context.Peer,
            P2pTransferMessageKinds.Offer,
            offer);
        await context.Coordinator.WaitForIdleAsync();

        context.Session.Deliver(
            "attacker-connection",
            attacker,
            P2pTransferMessageKinds.Cancelled,
            new TransferCancelled(offer.TransferId, "공격자가 취소했습니다."));
        await context.Coordinator.WaitForIdleAsync();

        Assert.DoesNotContain(P2pTransferStatus.Cancelled, statuses);
        await context.Coordinator.AcceptAsync(offer.TransferId);
        Assert.Contains(context.Session.SentControls, sent =>
            sent.PeerDeviceId == context.Peer.DeviceId &&
            sent.Kind == P2pTransferMessageKinds.Resume);
    }

    [Fact]
    public async Task Incoming_transfer_writes_only_after_acceptance_then_verifies_moves_and_records_history()
    {
        var context = CreateContext();
        var data = CreateData(DirectTransferSession.ChunkSize + 1234);
        var transferId = Guid.NewGuid();
        var offer = Offer(transferId, context.Peer, "받을자료.zip", data) with
        {
            Manifest = Manifest("받을자료.zip", data) with
            {
                Files =
                [
                    new TransferFileDto("첫째.txt", DirectTransferSession.ChunkSize),
                    new TransferFileDto("둘째.txt", 1234)
                ]
            }
        };
        IncomingTransferRequestedEventArgs? requested = null;
        context.Coordinator.IncomingTransferRequested += (_, args) => requested = args;

        context.Session.Deliver(
            "trusted-connection",
            context.Peer,
            P2pTransferMessageKinds.Offer,
            offer);
        await context.Coordinator.WaitForIdleAsync();
        Assert.NotNull(requested);
        Assert.False(File.Exists(context.Store.GetPartialPath(transferId)));

        await context.Coordinator.AcceptAsync(transferId);
        context.Transport.DeliverChunk(
            "trusted-connection",
            transferId,
            0,
            0,
            data[..DirectTransferSession.ChunkSize]);
        context.Transport.DeliverChunk(
            "trusted-connection",
            transferId,
            1,
            DirectTransferSession.ChunkSize,
            data[DirectTransferSession.ChunkSize..]);
        await context.Coordinator.WaitForIdleAsync();

        var finalPath = Path.Combine(context.Paths.DownloadDirectory, "받을자료.zip");
        Assert.True(File.Exists(finalPath));
        Assert.Equal(data, await File.ReadAllBytesAsync(finalPath));
        Assert.Contains(context.Session.SentControls, item =>
            item.Kind == P2pTransferMessageKinds.Completed);
        var history = await context.History.LoadAsync();
        var entry = Assert.Single(history);
        Assert.Equal("Receive", entry.Direction);
        Assert.Equal("Completed", entry.Status);
        Assert.Equal(2, entry.FileCount);
        Assert.Equal(DefaultSpaceId, entry.SpaceId);
        Assert.Equal("학원 PC 연결 공간", entry.SpaceName);
    }

    [Fact]
    public async Task Incoming_offer_with_a_path_instead_of_a_filename_is_ignored()
    {
        var context = CreateContext();
        var data = CreateData(1024);
        var offer = Offer(Guid.NewGuid(), context.Peer, "../stolen.zip", data);
        IncomingTransferRequestedEventArgs? requested = null;
        context.Coordinator.IncomingTransferRequested += (_, args) => requested = args;

        context.Session.Deliver(
            "trusted-connection",
            context.Peer,
            P2pTransferMessageKinds.Offer,
            offer);
        await context.Coordinator.WaitForIdleAsync();

        Assert.Null(requested);
        Assert.Empty(await context.History.LoadAsync());
    }

    [Fact]
    public async Task Resume_starts_at_the_confirmed_partial_length()
    {
        var paths = PortablePaths.Create(_root);
        var store = new PartialTransferStore(paths, _ => null);
        var data = CreateData(DirectTransferSession.ChunkSize * 2);
        var transferId = Guid.NewGuid();
        await File.WriteAllBytesAsync(
            store.GetPartialPath(transferId),
            data[..DirectTransferSession.ChunkSize]);

        var offset = await store.PrepareAsync(Offer(
            transferId,
            Peer(),
            "resume.bin",
            data));

        Assert.Equal(DirectTransferSession.ChunkSize, offset);
    }

    [Fact]
    public async Task Hash_mismatch_preserves_partial_file_for_diagnosis_or_retry()
    {
        var paths = PortablePaths.Create(_root);
        var store = new PartialTransferStore(paths, _ => null);
        var transferId = Guid.NewGuid();
        var data = CreateData(1024);
        await File.WriteAllBytesAsync(store.GetPartialPath(transferId), data);
        var manifest = new TransferManifestDto(
            "corrupt.bin",
            data.Length,
            new string('0', 64),
            [new TransferFileDto("corrupt.bin", data.Length)]);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            store.CompleteAsync(transferId, manifest));

        Assert.True(File.Exists(store.GetPartialPath(transferId)));
    }

    [Fact]
    public async Task Completion_uses_collision_safe_name_and_atomic_move()
    {
        var paths = PortablePaths.Create(_root);
        var store = new PartialTransferStore(paths, _ => null);
        var transferId = Guid.NewGuid();
        var data = CreateData(1024);
        await File.WriteAllBytesAsync(store.GetPartialPath(transferId), data);
        await File.WriteAllTextAsync(Path.Combine(paths.DownloadDirectory, "자료.bin"), "existing");
        var manifest = Manifest("자료.bin", data);

        var finalPath = await store.CompleteAsync(transferId, manifest);

        Assert.Equal("자료 (1).bin", Path.GetFileName(finalPath));
        Assert.False(File.Exists(store.GetPartialPath(transferId)));
        Assert.Equal(data, await File.ReadAllBytesAsync(finalPath));
    }

    [Fact]
    public async Task Acceptance_fails_before_writing_when_storage_validator_rejects_size()
    {
        var paths = PortablePaths.Create(_root);
        var store = new PartialTransferStore(paths, _ => "저장 공간이 부족합니다.");
        var offer = Offer(Guid.NewGuid(), Peer(), "large.bin", CreateData(1024));

        var error = await Assert.ThrowsAsync<IOException>(() => store.PrepareAsync(offer));

        Assert.Contains("저장 공간", error.Message);
        Assert.False(File.Exists(store.GetPartialPath(offer.TransferId)));
    }

    [Fact]
    public async Task Incoming_offer_without_an_active_space_relation_is_ignored()
    {
        var context = CreateContext();
        var data = CreateData(1024);
        var offer = Offer(Guid.NewGuid(), context.Peer, "차단.bin", data) with
        {
            SpaceId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
            SpaceName = "알 수 없는 공간",
            SpaceOwnerDeviceId = context.Peer.DeviceId
        };
        IncomingTransferRequestedEventArgs? requested = null;
        context.Coordinator.IncomingTransferRequested += (_, args) => requested = args;

        context.Session.Deliver(
            "trusted-connection",
            context.Peer,
            P2pTransferMessageKinds.Offer,
            offer);
        await context.Coordinator.WaitForIdleAsync();

        Assert.Null(requested);
        Assert.Empty(await context.History.LoadAsync());
    }

    [Fact]
    public async Task Decisions_for_two_hosts_are_independent()
    {
        var context = CreateContext();
        var wife = Peer("와이프 PC", Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));
        context.Session.AddConnection(wife, "wife-connection");
        var data = CreateData(2048);
        var source = Path.Combine(_root, "두곳.bin");
        await File.WriteAllBytesAsync(source, data);
        var payload = Prepared(source, data);
        var changes = new List<P2pTransferChangedEventArgs>();
        context.Coordinator.TransferChanged += (_, args) => changes.Add(args);

        var laptopHandle = await context.Coordinator.OfferAsync(
            context.Peer,
            Assert.Single(context.Peer.SpaceRelations!),
            payload);
        var wifeHandle = await context.Coordinator.OfferAsync(
            wife,
            Assert.Single(wife.SpaceRelations!),
            payload);
        context.Session.Deliver(
            laptopHandle.ConnectionId,
            context.Peer,
            P2pTransferMessageKinds.Decision,
            new TransferDecision(laptopHandle.TransferId, true));
        context.Session.Deliver(
            wifeHandle.ConnectionId,
            wife,
            P2pTransferMessageKinds.Decision,
            new TransferDecision(wifeHandle.TransferId, false));
        await context.Coordinator.WaitForIdleAsync();

        Assert.Contains(changes, change =>
            change.TransferId == laptopHandle.TransferId && change.Status == P2pTransferStatus.Accepted);
        Assert.Contains(changes, change =>
            change.TransferId == wifeHandle.TransferId && change.Status == P2pTransferStatus.Rejected);
    }

    [Fact]
    public async Task Shared_temporary_payload_is_deleted_only_after_every_recipient_finishes()
    {
        var context = CreateContext();
        var wife = Peer("와이프 PC", Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));
        context.Session.AddConnection(wife, "wife-connection");
        var data = CreateData(2048);
        var source = Path.Combine(_root, "공유묶음.zip");
        await File.WriteAllBytesAsync(source, data);
        var payload = new PreparedPayload(source, Manifest(Path.GetFileName(source), data), true);
        var preparationUse = payload.AcquireUse();

        var laptopHandle = await context.Coordinator.OfferAsync(
            context.Peer,
            Assert.Single(context.Peer.SpaceRelations!),
            payload);
        var wifeHandle = await context.Coordinator.OfferAsync(
            wife,
            Assert.Single(wife.SpaceRelations!),
            payload);
        preparationUse.Dispose();

        context.Session.Deliver(
            laptopHandle.ConnectionId,
            context.Peer,
            P2pTransferMessageKinds.Completed,
            new TransferCompleted(laptopHandle.TransferId, payload.Manifest.Sha256));
        await context.Coordinator.WaitForIdleAsync();

        Assert.True(File.Exists(source));

        context.Session.Deliver(
            wifeHandle.ConnectionId,
            wife,
            P2pTransferMessageKinds.Completed,
            new TransferCompleted(wifeHandle.TransferId, payload.Manifest.Sha256));
        await context.Coordinator.WaitForIdleAsync();

        Assert.False(File.Exists(source));
    }

    [Fact]
    public async Task Unexpected_chunk_send_failure_marks_the_transfer_failed_without_leaking_the_task_exception()
    {
        var context = CreateContext();
        var data = CreateData(1024);
        var source = Path.Combine(_root, "송신오류.bin");
        await File.WriteAllBytesAsync(source, data);
        var changes = new List<P2pTransferChangedEventArgs>();
        context.Coordinator.TransferChanged += (_, args) => changes.Add(args);
        var handle = await context.Coordinator.OfferAsync(context.Peer, Prepared(source, data));
        context.Transport.SendChunkException = new NotSupportedException("데이터 채널 송신 실패");

        context.Session.Deliver(
            handle.ConnectionId,
            context.Peer,
            P2pTransferMessageKinds.Decision,
            new TransferDecision(handle.TransferId, true));
        context.Session.Deliver(
            handle.ConnectionId,
            context.Peer,
            P2pTransferMessageKinds.Resume,
            new TransferResume(handle.TransferId, 0));
        await context.Coordinator.WaitForIdleAsync();

        var failed = Assert.Single(changes, change =>
            change.TransferId == handle.TransferId && change.Status == P2pTransferStatus.Failed);
        Assert.Contains("데이터 채널 송신 실패", failed.ErrorMessage);
    }

    [Fact]
    public async Task Unexpected_receive_ack_failure_marks_the_transfer_failed_without_leaking_the_task_exception()
    {
        var context = CreateContext();
        var data = CreateData(1024);
        var transferId = Guid.NewGuid();
        var offer = Offer(transferId, context.Peer, "수신오류.bin", data);
        var changes = new List<P2pTransferChangedEventArgs>();
        context.Coordinator.TransferChanged += (_, args) => changes.Add(args);
        context.Session.Deliver(
            "trusted-connection",
            context.Peer,
            P2pTransferMessageKinds.Offer,
            offer);
        await context.Coordinator.WaitForIdleAsync();
        await context.Coordinator.AcceptAsync(transferId);
        context.Session.SendControlException = new NotSupportedException("수신 확인 송신 실패");

        context.Transport.DeliverChunk(
            "trusted-connection",
            transferId,
            0,
            0,
            data);
        await context.Coordinator.WaitForIdleAsync();

        var failed = Assert.Single(changes, change =>
            change.TransferId == transferId && change.Status == P2pTransferStatus.Failed);
        Assert.Contains("수신 확인 송신 실패", failed.ErrorMessage);
    }

    [Fact]
    public async Task Malformed_authenticated_control_payload_is_observed_and_reported()
    {
        var context = CreateContext();
        P2pBackgroundErrorEventArgs? reported = null;
        context.Coordinator.BackgroundError += (_, args) => reported = args;

        context.Session.DeliverRaw(
            "trusted-connection",
            context.Peer,
            P2pTransferMessageKinds.Decision,
            "{not-json");
        await context.Coordinator.WaitForIdleAsync();

        Assert.NotNull(reported);
        Assert.Contains("제어 메시지", reported.Message);
    }

    [Fact]
    public async Task Unexpected_accept_notification_failure_marks_the_incoming_transfer_failed()
    {
        var context = CreateContext();
        var data = CreateData(1024);
        var transferId = Guid.NewGuid();
        var changes = new List<P2pTransferChangedEventArgs>();
        context.Coordinator.TransferChanged += (_, args) => changes.Add(args);
        context.Session.Deliver(
            "trusted-connection",
            context.Peer,
            P2pTransferMessageKinds.Offer,
            Offer(transferId, context.Peer, "수락오류.bin", data));
        await context.Coordinator.WaitForIdleAsync();
        context.Session.SendControlException = new NotSupportedException("수락 알림 송신 실패");

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            context.Coordinator.AcceptAsync(transferId));

        var failed = Assert.Single(changes, change =>
            change.TransferId == transferId && change.Status == P2pTransferStatus.Failed);
        Assert.Contains("수락 알림 송신 실패", failed.ErrorMessage);
    }

    [Fact]
    public async Task Rejection_can_be_retried_when_the_first_notification_fails()
    {
        var context = CreateContext();
        var data = CreateData(1024);
        var transferId = Guid.NewGuid();
        context.Session.Deliver(
            "trusted-connection",
            context.Peer,
            P2pTransferMessageKinds.Offer,
            Offer(transferId, context.Peer, "거절재시도.bin", data));
        await context.Coordinator.WaitForIdleAsync();
        context.Session.SendControlException = new IOException("일시적인 연결 오류");
        await Assert.ThrowsAsync<IOException>(() => context.Coordinator.RejectAsync(transferId));

        context.Session.SendControlException = null;
        await context.Coordinator.RejectAsync(transferId);

        Assert.Contains(context.Session.SentControls, item =>
            item.Kind == P2pTransferMessageKinds.Decision);
        Assert.Contains(await context.History.LoadAsync(), entry => entry.Status == "Rejected");
    }

    [Fact]
    public async Task Offer_notification_failure_is_recorded_as_failed_instead_of_staying_pending()
    {
        var context = CreateContext();
        var data = CreateData(1024);
        var source = Path.Combine(_root, "요청송신오류.bin");
        await File.WriteAllBytesAsync(source, data);
        context.Session.SendControlException = new IOException("전송 요청 송신 실패");

        await Assert.ThrowsAsync<IOException>(() =>
            context.Coordinator.OfferAsync(context.Peer, Prepared(source, data)));

        var history = Assert.Single(await context.History.LoadAsync());
        Assert.Equal("Failed", history.Status);
    }

    [Fact]
    public async Task Incoming_offer_can_be_retried_after_a_history_write_failure()
    {
        var context = CreateContext();
        var data = CreateData(1024);
        var offer = Offer(Guid.NewGuid(), context.Peer, "기록재시도.bin", data);
        Directory.CreateDirectory(context.Paths.HistoryFile + ".new");
        P2pBackgroundErrorEventArgs? reported = null;
        context.Coordinator.BackgroundError += (_, args) => reported = args;
        context.Session.Deliver(
            "trusted-connection",
            context.Peer,
            P2pTransferMessageKinds.Offer,
            offer);
        await context.Coordinator.WaitForIdleAsync();
        Assert.NotNull(reported);

        Directory.Delete(context.Paths.HistoryFile + ".new");
        IncomingTransferRequestedEventArgs? requested = null;
        context.Coordinator.IncomingTransferRequested += (_, args) => requested = args;
        context.Session.Deliver(
            "trusted-connection",
            context.Peer,
            P2pTransferMessageKinds.Offer,
            offer);
        await context.Coordinator.WaitForIdleAsync();

        Assert.NotNull(requested);
        Assert.Equal(offer.TransferId, requested.Offer.TransferId);
    }

    [Fact]
    public async Task Dispose_cancels_and_awaits_an_active_send_without_reporting_a_background_error()
    {
        var context = CreateContext();
        var data = CreateData(DirectTransferSession.ChunkSize);
        var source = Path.Combine(_root, "종료중전송.bin");
        await File.WriteAllBytesAsync(source, data);
        context.Transport.SendChunkStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        context.Transport.SendChunkGate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var backgroundErrors = new List<P2pBackgroundErrorEventArgs>();
        context.Coordinator.BackgroundError += (_, args) => backgroundErrors.Add(args);

        var handle = await context.Coordinator.OfferAsync(context.Peer, Prepared(source, data));
        context.Session.Deliver(
            handle.ConnectionId,
            context.Peer,
            P2pTransferMessageKinds.Decision,
            new TransferDecision(handle.TransferId, true));
        context.Session.Deliver(
            handle.ConnectionId,
            context.Peer,
            P2pTransferMessageKinds.Resume,
            new TransferResume(handle.TransferId, 0));
        await context.Transport.SendChunkStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        try
        {
            await context.Coordinator.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));

            Assert.True(context.Transport.SendChunkCancellationObserved);
            Assert.Empty(backgroundErrors);
            Assert.Empty(context.Transport.SentChunks);
        }
        finally
        {
            context.Transport.SendChunkGate.TrySetResult();
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private TestContext CreateContext()
    {
        var paths = PortablePaths.Create(_root);
        var peer = Peer();
        var session = new FakeTrustedPeerSession();
        session.AddConnection(peer, "trusted-connection");
        var transport = new FakeP2pTransport();
        var store = new PartialTransferStore(paths, _ => null);
        var history = new LocalHistoryRepository(paths.HistoryFile);
        var coordinator = new P2pTransferCoordinator(
            session,
            transport,
            store,
            history,
            TimeProvider.System);
        return new TestContext(paths, peer, session, transport, store, history, coordinator);
    }

    private static PreparedPayload Prepared(string path, byte[] data) =>
        new(path, Manifest(Path.GetFileName(path), data), false);

    private static TransferOffer Offer(
        Guid transferId,
        TrustedPeerProfile peer,
        string name,
        byte[] data)
    {
        var relation = Assert.Single(peer.SpaceRelations!);
        return new TransferOffer(
            transferId,
            peer.DeviceId,
            peer.DisplayName,
            peer.HostName,
            Manifest(name, data),
            DateTimeOffset.UtcNow)
        {
            SpaceId = relation.SpaceId,
            SpaceName = relation.SpaceName,
            SpaceOwnerDeviceId = relation.OwnerDeviceId
        };
    }

    private static TransferManifestDto Manifest(string name, byte[] data) =>
        new(
            name,
            data.LongLength,
            Convert.ToHexString(SHA256.HashData(data)),
            [new TransferFileDto(name, data.LongLength)]);

    private static byte[] CreateData(int length)
    {
        var data = new byte[length];
        for (var index = 0; index < data.Length; index++)
        {
            data[index] = (byte)((index * 19 + 7) % 251);
        }
        return data;
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException("테스트 조건을 기다리는 시간이 초과되었습니다.");
            }
            await Task.Delay(10);
        }
    }

    private static TrustedPeerProfile Peer() => Peer("학원 PC", DefaultSpaceId);

    private static TrustedPeerProfile Peer(string name, Guid spaceId)
    {
        var deviceId = Guid.NewGuid();
        return new TrustedPeerProfile(
            deviceId,
            name,
            name.Replace(" ", "-").ToUpperInvariant(),
            $"public-key-{name}",
            $"peer-id-{name}",
            [new ConnectionSpaceRelation(spaceId, $"{name} 연결 공간", deviceId)]);
    }

    private sealed record TestContext(
        PortablePaths Paths,
        TrustedPeerProfile Peer,
        FakeTrustedPeerSession Session,
        FakeP2pTransport Transport,
        PartialTransferStore Store,
        LocalHistoryRepository History,
        P2pTransferCoordinator Coordinator);
}
