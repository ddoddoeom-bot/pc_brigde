using PcBridge.Client.P2p;
using System.Collections.Concurrent;
using System.Text.Json;

namespace PcBridge.Client.Tests;

internal sealed class FakeP2pTransport : IP2pTransport
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public event EventHandler<P2pConnectionChangedEventArgs>? ConnectionChanged;
    public event EventHandler<P2pControlMessageEventArgs>? ControlMessageReceived;
    public event EventHandler<P2pChunkEventArgs>? ChunkReceived;

    public List<string> RegisteredPeerIds { get; } = [];
    public ConcurrentQueue<(string ConnectionId, string RemotePeerId)> Connections { get; } = [];
    public ConcurrentQueue<string> ClosedConnections { get; } = [];
    public List<(string ConnectionId, JsonElement Message)> SentControls { get; } = [];
    public List<(string ConnectionId, Guid TransferId, long Sequence, long Offset, byte[] Data)> SentChunks { get; } = [];
    public P2pTransportOptions? StartedOptions { get; private set; }
    public TaskCompletionSource? StartGate { get; set; }
    public TaskCompletionSource? ConnectGate { get; set; }
    public TaskCompletionSource? ConnectStarted { get; set; }
    public TaskCompletionSource? ConnectCancellationRelease { get; set; }
    public TaskCompletionSource? SendChunkGate { get; set; }
    public TaskCompletionSource? SendChunkStarted { get; set; }
    public Exception? SendControlException { get; set; }
    public Exception? SendChunkException { get; set; }
    public bool SendChunkCancellationObserved { get; private set; }
    public bool ConnectCancellationObserved { get; private set; }

    public Task StartAsync(nint parentWindow, P2pTransportOptions options, CancellationToken ct = default)
    {
        StartedOptions = options;
        return StartGate?.Task ?? Task.CompletedTask;
    }

    public Task RegisterPeerAsync(string peerId, CancellationToken ct = default)
    {
        RegisteredPeerIds.Add(peerId);
        return Task.CompletedTask;
    }

    public async Task ConnectAsync(string connectionId, string remotePeerId, CancellationToken ct = default)
    {
        Connections.Enqueue((connectionId, remotePeerId));
        ConnectStarted?.TrySetResult();
        if (ConnectGate is null) return;
        try
        {
            await ConnectGate.Task.WaitAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            ConnectCancellationObserved = true;
            if (ConnectCancellationRelease is not null)
            {
                await ConnectCancellationRelease.Task;
            }
            throw;
        }
    }

    public Task SendControlAsync(string connectionId, object message, CancellationToken ct = default)
    {
        if (SendControlException is not null)
        {
            return Task.FromException(SendControlException);
        }
        SentControls.Add((
            connectionId,
            JsonSerializer.SerializeToElement(message, message.GetType(), JsonOptions)));
        return Task.CompletedTask;
    }

    public async Task SendChunkAsync(
        string connectionId,
        Guid transferId,
        long sequence,
        long offset,
        ReadOnlyMemory<byte> data,
        CancellationToken ct = default)
    {
        if (SendChunkException is not null)
        {
            throw SendChunkException;
        }
        SendChunkStarted?.TrySetResult();
        if (SendChunkGate is not null)
        {
            try
            {
                await SendChunkGate.Task.WaitAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                SendChunkCancellationObserved = true;
                throw;
            }
        }
        SentChunks.Add((connectionId, transferId, sequence, offset, data.ToArray()));
    }

    public Task CloseConnectionAsync(string connectionId, CancellationToken ct = default)
    {
        ClosedConnections.Enqueue(connectionId);
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public void DeliverConnected(
        string connectionId,
        string remotePeerId,
        string localCandidateType = "host",
        string remoteCandidateType = "srflx",
        string localDtlsFingerprint = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
        string remoteDtlsFingerprint = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb") =>
        ConnectionChanged?.Invoke(this, new P2pConnectionChangedEventArgs(
            connectionId,
            remotePeerId,
            P2pConnectionState.Connected,
            localCandidateType,
            remoteCandidateType,
            null,
            localDtlsFingerprint,
            remoteDtlsFingerprint));

    public void DeliverFailed(string connectionId, string remotePeerId, string errorMessage) =>
        ConnectionChanged?.Invoke(this, new P2pConnectionChangedEventArgs(
            connectionId,
            remotePeerId,
            P2pConnectionState.Failed,
            null,
            null,
            errorMessage));

    public void DeliverDisconnected(string connectionId, string remotePeerId) =>
        ConnectionChanged?.Invoke(this, new P2pConnectionChangedEventArgs(
            connectionId,
            remotePeerId,
            P2pConnectionState.Disconnected,
            null,
            null,
            null));

    public void DeliverControl(string connectionId, string kind, object payload)
    {
        var json = JsonSerializer.Serialize(new { kind, payload }, JsonOptions);
        ControlMessageReceived?.Invoke(this, new P2pControlMessageEventArgs(connectionId, json));
    }

    public T LastSentPayload<T>(string kind)
    {
        var message = SentControls.Last(item =>
            item.Message.GetProperty("kind").GetString() == kind).Message;
        return message.GetProperty("payload").Deserialize<T>(JsonOptions)
            ?? throw new InvalidOperationException("보낸 P2P 메시지를 역직렬화하지 못했습니다.");
    }

    public void DeliverChunk(
        string connectionId,
        Guid transferId,
        long sequence,
        long offset,
        byte[] data) =>
        ChunkReceived?.Invoke(this, new P2pChunkEventArgs(
            connectionId,
            transferId,
            sequence,
            offset,
            data));
}
