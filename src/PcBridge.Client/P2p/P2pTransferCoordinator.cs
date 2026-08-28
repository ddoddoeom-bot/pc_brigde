using PcBridge.Client.Services;
using PcBridge.Core.P2p;
using PcBridge.Core.Security;
using PcBridge.Core.Transfer;
using System.IO;
using System.Text.Json;

namespace PcBridge.Client.P2p;

public sealed class P2pTransferCoordinator : IAsyncDisposable
{
    private const long MaximumUnacknowledgedBytes = 8L * 1024 * 1024;
    private const long ResumeUnacknowledgedBytes = 2L * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ITrustedPeerSession _session;
    private readonly IP2pTransport _transport;
    private readonly PartialTransferStore _store;
    private readonly LocalHistoryRepository _history;
    private readonly TimeProvider _timeProvider;
    private readonly object _tasksSync = new();
    private readonly object _disposeSync = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly HashSet<Task> _activeTasks = [];
    private readonly Dictionary<Guid, OutgoingTransfer> _outgoing = [];
    private readonly Dictionary<Guid, IncomingTransfer> _incoming = [];
    private Task? _disposeTask;
    private bool _disposed;

    public P2pTransferCoordinator(
        ITrustedPeerSession session,
        IP2pTransport transport,
        PartialTransferStore store,
        LocalHistoryRepository history,
        TimeProvider? timeProvider = null)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _history = history ?? throw new ArgumentNullException(nameof(history));
        _timeProvider = timeProvider ?? TimeProvider.System;
        _session.TrustedControlMessageReceived += OnTrustedControlMessageReceived;
        _transport.ChunkReceived += OnChunkReceived;
    }

    public event EventHandler<IncomingTransferRequestedEventArgs>? IncomingTransferRequested;
    public event EventHandler<P2pTransferChangedEventArgs>? TransferChanged;
    public event EventHandler<P2pBackgroundErrorEventArgs>? BackgroundError;

    public async Task<P2pTransferHandle> OfferAsync(
        TrustedPeerProfile peer,
        PreparedPayload payload,
        CancellationToken ct = default) =>
        await OfferAsync(peer, ConnectionSpaceProfiles.GetRelation(peer), payload, ct);

    public async Task<P2pTransferHandle> OfferAsync(
        TrustedPeerProfile peer,
        ConnectionSpaceRelation relation,
        PreparedPayload payload,
        CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(peer);
        ArgumentNullException.ThrowIfNull(relation);
        ArgumentNullException.ThrowIfNull(payload);
        if (!ConnectionSpaceProfiles.HasActiveRelation(peer, relation.SpaceId) ||
            peer.SpaceRelations!.All(item => item != relation))
        {
            throw new InvalidOperationException("상대 PC와 활성 연결 공간 관계가 없습니다.");
        }
        if (!_session.TryGetAuthenticatedConnection(peer.DeviceId, out var connection))
        {
            throw new InvalidOperationException("상대 PC가 온라인 직접 연결 상태가 아닙니다.");
        }
        if (!File.Exists(payload.Path))
        {
            throw new FileNotFoundException("보낼 원본 파일을 찾을 수 없습니다.", payload.Path);
        }
        if (new FileInfo(payload.Path).Length != payload.Manifest.TotalBytes)
        {
            throw new InvalidDataException("보낼 파일 크기가 준비된 전송 정보와 달라졌습니다.");
        }

        var payloadUse = payload.AcquireUse();
        var transferId = Guid.NewGuid();
        var now = _timeProvider.GetUtcNow();
        var offer = new TransferOffer(
            transferId,
            _session.LocalDeviceId,
            _session.LocalDisplayName,
            _session.LocalHostName,
            payload.Manifest,
            now)
        {
            SpaceId = relation.SpaceId,
            SpaceName = relation.SpaceName,
            SpaceOwnerDeviceId = relation.OwnerDeviceId
        };
        var outgoing = new OutgoingTransfer(
            connection.ConnectionId,
            peer,
            payload,
            payloadUse,
            offer,
            new TransferRateEstimator(payload.Manifest.TotalBytes));
        try
        {
            await WriteHistoryAsync(outgoing, "Send", "Offered", now, null, null, ct);
            _outgoing.Add(transferId, outgoing);
            await _session.SendTrustedControlAsync(
                peer.DeviceId,
                P2pTransferMessageKinds.Offer,
                offer,
                ct);
        }
        catch (Exception exception)
        {
            outgoing.MarkTerminal();
            _outgoing.Remove(transferId);
            try
            {
                await WriteHistoryAsync(
                    outgoing,
                    "Send",
                    "Failed",
                    now,
                    null,
                    _timeProvider.GetUtcNow(),
                    CancellationToken.None);
            }
            catch
            {
                // Preserve the transfer failure as the primary error.
            }
            RaiseChanged(outgoing, "Send", P2pTransferStatus.Failed, errorMessage: exception.Message);
            throw;
        }
        RaiseChanged(outgoing, "Send", P2pTransferStatus.WaitingForAcceptance);
        return new P2pTransferHandle(transferId, connection.ConnectionId);
    }

    public async Task AcceptAsync(Guid transferId, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var incoming = GetIncoming(transferId);
        await incoming.Gate.WaitAsync(ct);
        try
        {
            if (incoming.Session.State != DirectTransferState.Offered)
            {
                throw new InvalidOperationException("대기 중인 파일 요청만 수락할 수 있습니다.");
            }

            var offset = await _store.PrepareAsync(incoming.Session.Offer, ct);
            incoming.Session.Accept();
            incoming.Session.ResumeFrom(offset);
            incoming.Estimator.AddSample(offset, _timeProvider.GetUtcNow());
            incoming.AcceptedAtUtc = _timeProvider.GetUtcNow();
            await _session.SendTrustedControlAsync(
                incoming.Peer.DeviceId,
                P2pTransferMessageKinds.Decision,
                new TransferDecision(transferId, true),
                ct);
            await _session.SendTrustedControlAsync(
                incoming.Peer.DeviceId,
                P2pTransferMessageKinds.Resume,
                new TransferResume(transferId, offset),
                ct);
            await WriteHistoryAsync(
                incoming,
                "Receive",
                "Accepted",
                incoming.StartedAtUtc,
                incoming.AcceptedAtUtc,
                null,
                ct);
            RaiseChanged(incoming, "Receive", P2pTransferStatus.Accepted, incoming.Estimator.Snapshot);

            if (offset == incoming.Session.Offer.Manifest.TotalBytes)
            {
                await CompleteIncomingAsync(incoming, ct);
            }
        }
        catch (Exception exception)
        {
            incoming.Session.Fail();
            RaiseChanged(incoming, "Receive", P2pTransferStatus.Failed, errorMessage: exception.Message);
            throw;
        }
        finally
        {
            incoming.Gate.Release();
        }
    }

    public async Task RejectAsync(Guid transferId, CancellationToken ct = default)
    {
        var incoming = GetIncoming(transferId);
        await _session.SendTrustedControlAsync(
            incoming.Peer.DeviceId,
            P2pTransferMessageKinds.Decision,
            new TransferDecision(transferId, false),
            ct);
        incoming.Session.Reject();
        await WriteHistoryAsync(
            incoming,
            "Receive",
            "Rejected",
            incoming.StartedAtUtc,
            null,
            _timeProvider.GetUtcNow(),
            ct);
        RaiseChanged(incoming, "Receive", P2pTransferStatus.Rejected);
    }

    public async Task CancelAsync(Guid transferId, CancellationToken ct = default)
    {
        if (_outgoing.TryGetValue(transferId, out var outgoing))
        {
            outgoing.Cancelled = true;
            await _session.SendTrustedControlAsync(
                outgoing.Peer.DeviceId,
                P2pTransferMessageKinds.Cancelled,
                new TransferCancelled(transferId, "보낸 사람이 전송을 취소했습니다."),
                ct);
            await WriteHistoryAsync(
                outgoing,
                "Send",
                "Cancelled",
                outgoing.StartedAtUtc,
                outgoing.AcceptedAtUtc,
                _timeProvider.GetUtcNow(),
                ct);
            RaiseChanged(outgoing, "Send", P2pTransferStatus.Cancelled);
            return;
        }

        var incoming = GetIncoming(transferId);
        incoming.Session.Cancel();
        await _session.SendTrustedControlAsync(
            incoming.Peer.DeviceId,
            P2pTransferMessageKinds.Cancelled,
            new TransferCancelled(transferId, "받는 사람이 전송을 취소했습니다."),
            ct);
        await WriteHistoryAsync(
            incoming,
            "Receive",
            "Cancelled",
            incoming.StartedAtUtc,
            incoming.AcceptedAtUtc,
            _timeProvider.GetUtcNow(),
            ct);
        RaiseChanged(incoming, "Receive", P2pTransferStatus.Cancelled);
    }

    public async Task WaitForIdleAsync()
    {
        while (true)
        {
            Task[] tasks;
            lock (_tasksSync)
            {
                tasks = _activeTasks.ToArray();
            }
            if (tasks.Length == 0)
            {
                return;
            }
            await Task.WhenAll(tasks);
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (_disposeSync)
        {
            return new ValueTask(_disposeTask ??= DisposeCoreAsync());
        }
    }

    private async Task DisposeCoreAsync()
    {
        _disposed = true;
        _session.TrustedControlMessageReceived -= OnTrustedControlMessageReceived;
        _transport.ChunkReceived -= OnChunkReceived;
        _shutdown.Cancel();

        await WaitForIdleAsync();

        foreach (var incoming in _incoming.Values)
        {
            incoming.Gate.Dispose();
        }
        foreach (var outgoing in _outgoing.Values)
        {
            outgoing.MarkTerminal();
        }
        _shutdown.Dispose();
    }

    private void OnTrustedControlMessageReceived(
        object? sender,
        TrustedControlMessageEventArgs args) =>
        Track(HandleTrustedControlAsync(args));

    private async Task HandleTrustedControlAsync(TrustedControlMessageEventArgs args)
    {
        try
        {
            P2pProtocolLimits.ValidateControlMessage(args.Kind, args.PayloadJson);
        }
        catch (InvalidDataException)
        {
            return;
        }

        switch (args.Kind)
        {
            case P2pTransferMessageKinds.Offer:
                await ReceiveOfferAsync(args, Deserialize<TransferOffer>(args.PayloadJson));
                break;
            case P2pTransferMessageKinds.Decision:
                await ReceiveDecisionAsync(args, Deserialize<TransferDecision>(args.PayloadJson));
                break;
            case P2pTransferMessageKinds.Resume:
                ReceiveResume(args, Deserialize<TransferResume>(args.PayloadJson));
                break;
            case P2pTransferMessageKinds.Ack:
                ReceiveAck(args, Deserialize<TransferAck>(args.PayloadJson));
                break;
            case P2pTransferMessageKinds.Completed:
                await ReceiveCompletedAsync(args, Deserialize<TransferCompleted>(args.PayloadJson));
                break;
            case P2pTransferMessageKinds.Cancelled:
                await ReceiveCancelledAsync(args, Deserialize<TransferCancelled>(args.PayloadJson));
                break;
        }
    }

    private async Task ReceiveOfferAsync(
        TrustedControlMessageEventArgs args,
        TransferOffer offer)
    {
        try
        {
            P2pProtocolLimits.ValidateOffer(offer);
        }
        catch (InvalidDataException)
        {
            return;
        }

        if (offer.SenderDeviceId != args.Peer.DeviceId ||
            _incoming.ContainsKey(offer.TransferId) ||
            !HasMatchingRelation(args.Peer, offer))
        {
            return;
        }

        var incoming = new IncomingTransfer(
            args.ConnectionId,
            args.Peer,
            DirectTransferSession.CreateIncoming(offer),
            new TransferRateEstimator(offer.Manifest.TotalBytes),
            _timeProvider.GetUtcNow());
        _incoming.Add(offer.TransferId, incoming);
        try
        {
            await WriteHistoryAsync(
                incoming,
                "Receive",
                "Offered",
                incoming.StartedAtUtc,
                null,
                null,
                CancellationToken.None);
        }
        catch
        {
            _incoming.Remove(offer.TransferId);
            incoming.Gate.Dispose();
            throw;
        }
        IncomingTransferRequested?.Invoke(this, new IncomingTransferRequestedEventArgs(
            args.ConnectionId,
            args.Peer,
            offer));
        RaiseChanged(incoming, "Receive", P2pTransferStatus.WaitingForAcceptance);
    }

    private async Task ReceiveDecisionAsync(
        TrustedControlMessageEventArgs args,
        TransferDecision decision)
    {
        if (!_outgoing.TryGetValue(decision.TransferId, out var outgoing) ||
            outgoing.Terminal ||
            !MatchesAuthenticatedPeer(outgoing, args))
        {
            return;
        }
        if (!decision.Accepted)
        {
            outgoing.MarkTerminal();
            await WriteHistoryAsync(
                outgoing,
                "Send",
                "Rejected",
                outgoing.StartedAtUtc,
                null,
                _timeProvider.GetUtcNow(),
                CancellationToken.None);
            RaiseChanged(outgoing, "Send", P2pTransferStatus.Rejected);
            return;
        }

        outgoing.Accepted = true;
        outgoing.AcceptedAtUtc = _timeProvider.GetUtcNow();
        await WriteHistoryAsync(
            outgoing,
            "Send",
            "Accepted",
            outgoing.StartedAtUtc,
            outgoing.AcceptedAtUtc,
            null,
            CancellationToken.None);
        RaiseChanged(outgoing, "Send", P2pTransferStatus.Accepted);
    }

    private void ReceiveResume(TrustedControlMessageEventArgs args, TransferResume resume)
    {
        if (!_outgoing.TryGetValue(resume.TransferId, out var outgoing) ||
            !outgoing.Accepted || outgoing.SendingStarted || outgoing.Terminal ||
            !MatchesAuthenticatedPeer(outgoing, args))
        {
            return;
        }
        if (resume.Offset < 0 || resume.Offset > outgoing.Offer.Manifest.TotalBytes ||
            (resume.Offset != outgoing.Offer.Manifest.TotalBytes &&
             resume.Offset % DirectTransferSession.ChunkSize != 0))
        {
            FailOutgoing(outgoing, "상대 PC의 이어받기 위치가 올바르지 않습니다.");
            return;
        }

        outgoing.SendingStarted = true;
        outgoing.AcknowledgedOffset = resume.Offset;
        outgoing.SentOffset = resume.Offset;
        Track(SendFileAsync(outgoing, resume.Offset));
    }

    private void ReceiveAck(TrustedControlMessageEventArgs args, TransferAck ack)
    {
        if (!_outgoing.TryGetValue(ack.TransferId, out var outgoing) || outgoing.Terminal ||
            !MatchesAuthenticatedPeer(outgoing, args) ||
            ack.Offset < outgoing.AcknowledgedOffset || ack.Offset > outgoing.SentOffset)
        {
            return;
        }

        outgoing.AcknowledgedOffset = ack.Offset;
        outgoing.Estimator.AddSample(ack.Offset, _timeProvider.GetUtcNow());
        outgoing.ReleaseAckWaiter();
        RaiseChanged(outgoing, "Send", P2pTransferStatus.Transferring, outgoing.Estimator.Snapshot);
    }

    private async Task ReceiveCompletedAsync(
        TrustedControlMessageEventArgs args,
        TransferCompleted completed)
    {
        if (!_outgoing.TryGetValue(completed.TransferId, out var outgoing) ||
            outgoing.Terminal ||
            !MatchesAuthenticatedPeer(outgoing, args))
        {
            return;
        }
        if (!string.Equals(
            completed.Sha256,
            outgoing.Offer.Manifest.Sha256,
            StringComparison.OrdinalIgnoreCase))
        {
            FailOutgoing(outgoing, "상대 PC의 완료 확인값이 일치하지 않습니다.");
            return;
        }

        outgoing.MarkTerminal();
        await WriteHistoryAsync(
            outgoing,
            "Send",
            "Completed",
            outgoing.StartedAtUtc,
            outgoing.AcceptedAtUtc,
            _timeProvider.GetUtcNow(),
            CancellationToken.None);
        RaiseChanged(outgoing, "Send", P2pTransferStatus.Completed);
    }

    private async Task ReceiveCancelledAsync(
        TrustedControlMessageEventArgs args,
        TransferCancelled cancelled)
    {
        try
        {
            P2pProtocolLimits.ValidateCancellationReason(cancelled.Reason);
        }
        catch (InvalidDataException)
        {
            return;
        }

        if (_outgoing.TryGetValue(cancelled.TransferId, out var outgoing) &&
            !outgoing.Terminal &&
            MatchesAuthenticatedPeer(outgoing, args))
        {
            outgoing.MarkTerminal();
            outgoing.Cancelled = true;
            await WriteHistoryAsync(
                outgoing,
                "Send",
                "Cancelled",
                outgoing.StartedAtUtc,
                outgoing.AcceptedAtUtc,
                _timeProvider.GetUtcNow(),
                CancellationToken.None);
            RaiseChanged(outgoing, "Send", P2pTransferStatus.Cancelled, errorMessage: cancelled.Reason);
        }
        if (_incoming.TryGetValue(cancelled.TransferId, out var incoming) &&
            MatchesAuthenticatedPeer(incoming, args))
        {
            incoming.Session.Cancel();
            await WriteHistoryAsync(
                incoming,
                "Receive",
                "Cancelled",
                incoming.StartedAtUtc,
                incoming.AcceptedAtUtc,
                _timeProvider.GetUtcNow(),
                CancellationToken.None);
            RaiseChanged(incoming, "Receive", P2pTransferStatus.Cancelled, errorMessage: cancelled.Reason);
        }
    }

    private void OnChunkReceived(object? sender, P2pChunkEventArgs args)
    {
        if (_incoming.TryGetValue(args.TransferId, out var incoming) &&
            string.Equals(incoming.ConnectionId, args.ConnectionId, StringComparison.Ordinal))
        {
            Track(ReceiveChunkAsync(incoming, args));
        }
    }

    private async Task ReceiveChunkAsync(IncomingTransfer incoming, P2pChunkEventArgs args)
    {
        await incoming.Gate.WaitAsync(_shutdown.Token);
        try
        {
            var header = new TransferChunkHeader(
                args.TransferId,
                args.Sequence,
                args.Offset,
                args.Data.Length);
            var protocolError = incoming.Session.AcceptChunk(header);
            if (protocolError is not null)
            {
                throw new InvalidDataException(protocolError);
            }

            await _store.WriteChunkAsync(
                args.TransferId,
                args.Offset,
                args.Data,
                _shutdown.Token);
            var newOffset = args.Offset + args.Data.Length;
            incoming.Session.RecordDiskWrite(newOffset);
            incoming.Estimator.AddSample(newOffset, _timeProvider.GetUtcNow());
            RaiseChanged(incoming, "Receive", P2pTransferStatus.Transferring, incoming.Estimator.Snapshot);

            if (newOffset == incoming.Session.Offer.Manifest.TotalBytes ||
                newOffset - incoming.LastAcknowledgedOffset >= DirectTransferSession.AckInterval)
            {
                incoming.LastAcknowledgedOffset = newOffset;
                await _session.SendTrustedControlAsync(
                    incoming.Peer.DeviceId,
                    P2pTransferMessageKinds.Ack,
                    new TransferAck(args.TransferId, newOffset),
                    _shutdown.Token);
            }

            if (incoming.Session.State == DirectTransferState.Verifying)
            {
                await CompleteIncomingAsync(incoming, _shutdown.Token);
            }
        }
        catch (OperationCanceledException) when (_disposed)
        {
            // Normal application shutdown preserves the partial file for a later resume.
        }
        catch (Exception exception)
        {
            incoming.Session.Fail();
            var errorMessage = exception.Message;
            try
            {
                await WriteHistoryAsync(
                    incoming,
                    "Receive",
                    "Failed",
                    incoming.StartedAtUtc,
                    incoming.AcceptedAtUtc,
                    _timeProvider.GetUtcNow(),
                    CancellationToken.None);
            }
            catch (Exception historyException)
            {
                errorMessage = $"{errorMessage} (실패 기록 저장 오류: {historyException.Message})";
            }
            RaiseChanged(incoming, "Receive", P2pTransferStatus.Failed, errorMessage: errorMessage);
        }
        finally
        {
            incoming.Gate.Release();
        }
    }

    private async Task CompleteIncomingAsync(IncomingTransfer incoming, CancellationToken ct)
    {
        RaiseChanged(incoming, "Receive", P2pTransferStatus.Verifying, incoming.Estimator.Snapshot);
        var finalPath = await _store.CompleteAsync(
            incoming.Session.Id,
            incoming.Session.Offer.Manifest,
            ct);
        incoming.Session.Complete();
        await _session.SendTrustedControlAsync(
            incoming.Peer.DeviceId,
            P2pTransferMessageKinds.Completed,
            new TransferCompleted(
                incoming.Session.Id,
                incoming.Session.Offer.Manifest.Sha256),
            ct);
        await WriteHistoryAsync(
            incoming,
            "Receive",
            "Completed",
            incoming.StartedAtUtc,
            incoming.AcceptedAtUtc,
            _timeProvider.GetUtcNow(),
            ct);
        RaiseChanged(
            incoming,
            "Receive",
            P2pTransferStatus.Completed,
            incoming.Estimator.Snapshot,
            finalPath);
    }

    private async Task SendFileAsync(OutgoingTransfer outgoing, long offset)
    {
        try
        {
            if (!File.Exists(outgoing.Payload.Path))
            {
                throw new FileNotFoundException("재시도할 원본 파일을 찾을 수 없습니다.", outgoing.Payload.Path);
            }

            await using var stream = new FileStream(
                outgoing.Payload.Path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                DirectTransferSession.ChunkSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            stream.Position = offset;
            var buffer = new byte[DirectTransferSession.ChunkSize];
            var sequence = offset / DirectTransferSession.ChunkSize;
            while (!outgoing.Cancelled)
            {
                await outgoing.WaitForSendWindowAsync(_shutdown.Token);
                var read = await stream.ReadAsync(buffer, _shutdown.Token);
                if (read == 0)
                {
                    break;
                }

                await _transport.SendChunkAsync(
                    outgoing.ConnectionId,
                    outgoing.Offer.TransferId,
                    sequence++,
                    outgoing.SentOffset,
                    buffer.AsMemory(0, read),
                    _shutdown.Token);
                outgoing.SentOffset += read;
                outgoing.Estimator.AddSample(outgoing.SentOffset, _timeProvider.GetUtcNow());
                RaiseChanged(outgoing, "Send", P2pTransferStatus.Transferring, outgoing.Estimator.Snapshot);
            }
        }
        catch (OperationCanceledException) when (_disposed)
        {
            // Normal application shutdown.
        }
        catch (Exception exception)
        {
            if (!outgoing.Terminal)
            {
                FailOutgoing(outgoing, exception.Message);
            }
        }
    }

    private void FailOutgoing(OutgoingTransfer outgoing, string message)
    {
        outgoing.MarkTerminal();
        RaiseChanged(outgoing, "Send", P2pTransferStatus.Failed, errorMessage: message);
    }

    private void Track(Task task)
    {
        var observedTask = ObserveBackgroundTaskAsync(task);
        lock (_tasksSync)
        {
            _activeTasks.Add(observedTask);
        }
        _ = observedTask.ContinueWith(
            completed =>
            {
                _ = completed.Exception;
                lock (_tasksSync)
                {
                    _activeTasks.Remove(completed);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private async Task ObserveBackgroundTaskAsync(Task task)
    {
        try
        {
            await task;
        }
        catch (OperationCanceledException) when (_disposed)
        {
            // Normal application shutdown.
        }
        catch (Exception exception)
        {
            BackgroundError?.Invoke(this, new P2pBackgroundErrorEventArgs(
                $"P2P 전송 제어 메시지를 처리하지 못했습니다: {exception.Message}",
                exception));
        }
    }

    private IncomingTransfer GetIncoming(Guid transferId) =>
        _incoming.TryGetValue(transferId, out var incoming)
            ? incoming
            : throw new KeyNotFoundException("받을 파일 요청을 찾을 수 없습니다.");

    private static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, JsonOptions)
            ?? throw new InvalidDataException("P2P 전송 메시지를 읽을 수 없습니다.");

    private static bool HasMatchingRelation(TrustedPeerProfile peer, TransferOffer offer) =>
        peer.SpaceRelations?.Any(relation =>
            relation.SpaceId == offer.SpaceId &&
            relation.OwnerDeviceId == offer.SpaceOwnerDeviceId &&
            string.Equals(relation.SpaceName, offer.SpaceName, StringComparison.Ordinal)) == true;

    private static bool MatchesAuthenticatedPeer(
        TransferBase transfer,
        TrustedControlMessageEventArgs args) =>
        transfer.Peer.DeviceId == args.Peer.DeviceId &&
        string.Equals(transfer.ConnectionId, args.ConnectionId, StringComparison.Ordinal);

    private void RaiseChanged(
        TransferBase transfer,
        string direction,
        P2pTransferStatus status,
        TransferProgress? progress = null,
        string? finalPath = null,
        string? errorMessage = null) =>
        TransferChanged?.Invoke(this, new P2pTransferChangedEventArgs(
            transfer.TransferId,
            transfer.Peer,
            direction,
            status,
            progress,
            finalPath,
            errorMessage));

    private Task WriteHistoryAsync(
        TransferBase transfer,
        string direction,
        string status,
        DateTimeOffset startedAt,
        DateTimeOffset? acceptedAt,
        DateTimeOffset? completedAt,
        CancellationToken ct) =>
        _history.AppendAsync(new LocalHistoryEntry(
            transfer.TransferId,
            transfer.Peer.DeviceId,
            transfer.Peer.DisplayName,
            transfer.Manifest.PayloadName,
            transfer.Manifest.TotalBytes,
            transfer.Manifest.Sha256,
            direction,
            status,
            startedAt,
            acceptedAt,
            completedAt)
        {
            SpaceId = transfer.SpaceId,
            SpaceName = transfer.SpaceName,
            FileCount = Math.Max(1, transfer.Manifest.Files.Count)
        }, ct);

    private abstract class TransferBase(
        string connectionId,
        TrustedPeerProfile peer,
        DateTimeOffset startedAt)
    {
        public string ConnectionId { get; } = connectionId;
        public TrustedPeerProfile Peer { get; } = peer;
        public DateTimeOffset StartedAtUtc { get; } = startedAt;
        public abstract Guid TransferId { get; }
        public abstract PcBridge.Core.Contracts.TransferManifestDto Manifest { get; }
        public abstract Guid SpaceId { get; }
        public abstract string SpaceName { get; }
    }

    private sealed class OutgoingTransfer(
        string connectionId,
        TrustedPeerProfile peer,
        PreparedPayload payload,
        IDisposable payloadUse,
        TransferOffer offer,
        TransferRateEstimator estimator)
        : TransferBase(connectionId, peer, offer.CreatedAtUtc)
    {
        private readonly object _ackSync = new();
        private TaskCompletionSource<bool> _ackPulse = NewPulse();
        private IDisposable? _payloadUse = payloadUse;

        public PreparedPayload Payload { get; } = payload;
        public TransferOffer Offer { get; } = offer;
        public TransferRateEstimator Estimator { get; } = estimator;
        public override Guid TransferId => Offer.TransferId;
        public override PcBridge.Core.Contracts.TransferManifestDto Manifest => Offer.Manifest;
        public override Guid SpaceId => Offer.SpaceId;
        public override string SpaceName => Offer.SpaceName;
        public DateTimeOffset? AcceptedAtUtc { get; set; }
        public long AcknowledgedOffset { get; set; }
        public long SentOffset { get; set; }
        public bool Accepted { get; set; }
        public bool SendingStarted { get; set; }
        public bool Terminal { get; set; }
        public bool Cancelled { get; set; }

        public void MarkTerminal()
        {
            Terminal = true;
            Interlocked.Exchange(ref _payloadUse, null)?.Dispose();
        }

        public async Task WaitForSendWindowAsync(CancellationToken ct)
        {
            while (!Cancelled && SentOffset - AcknowledgedOffset >= MaximumUnacknowledgedBytes)
            {
                Task wait;
                lock (_ackSync)
                {
                    if (SentOffset - AcknowledgedOffset <= ResumeUnacknowledgedBytes)
                    {
                        return;
                    }
                    wait = _ackPulse.Task;
                }
                await wait.WaitAsync(ct);
            }
        }

        public void ReleaseAckWaiter()
        {
            lock (_ackSync)
            {
                _ackPulse.TrySetResult(true);
                _ackPulse = NewPulse();
            }
        }

        private static TaskCompletionSource<bool> NewPulse() =>
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class IncomingTransfer(
        string connectionId,
        TrustedPeerProfile peer,
        DirectTransferSession session,
        TransferRateEstimator estimator,
        DateTimeOffset startedAt)
        : TransferBase(connectionId, peer, startedAt)
    {
        public DirectTransferSession Session { get; } = session;
        public TransferRateEstimator Estimator { get; } = estimator;
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public override Guid TransferId => Session.Id;
        public override PcBridge.Core.Contracts.TransferManifestDto Manifest => Session.Offer.Manifest;
        public override Guid SpaceId => Session.Offer.SpaceId;
        public override string SpaceName => Session.Offer.SpaceName;
        public DateTimeOffset? AcceptedAtUtc { get; set; }
        public long LastAcknowledgedOffset { get; set; }
    }
}
