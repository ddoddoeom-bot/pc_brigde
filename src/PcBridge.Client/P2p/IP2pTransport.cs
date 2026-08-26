namespace PcBridge.Client.P2p;

public interface IP2pTransport : IAsyncDisposable
{
    event EventHandler<P2pConnectionChangedEventArgs>? ConnectionChanged;
    event EventHandler<P2pControlMessageEventArgs>? ControlMessageReceived;
    event EventHandler<P2pChunkEventArgs>? ChunkReceived;

    Task StartAsync(nint parentWindow, P2pTransportOptions options, CancellationToken ct = default);
    Task RegisterPeerAsync(string peerId, CancellationToken ct = default);
    Task ConnectAsync(string connectionId, string remotePeerId, CancellationToken ct = default);
    Task SendControlAsync(string connectionId, object message, CancellationToken ct = default);
    Task SendChunkAsync(
        string connectionId,
        Guid transferId,
        long sequence,
        long offset,
        ReadOnlyMemory<byte> data,
        CancellationToken ct = default);
    Task CloseConnectionAsync(string connectionId, CancellationToken ct = default);
}
