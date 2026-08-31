using PcBridge.Core.P2p;
using System.IO;

namespace PcBridge.Client.P2p;

public sealed record P2pTransportOptions(
    string SignalHost,
    int SignalPort,
    string SignalPath,
    bool Secure,
    IReadOnlyList<string> IceServerUrls,
    string UserDataDirectory)
{
    public static P2pTransportOptions Default { get; } = new(
        "0.peerjs.com",
        443,
        "/",
        true,
        DirectIcePolicy.StunUrls.ToArray(),
        Path.Combine(AppContext.BaseDirectory, ".pcbridge", "webview"));
}

public enum P2pConnectionState
{
    Starting,
    Registered,
    Connecting,
    Connected,
    Disconnected,
    Failed
}

public sealed class P2pConnectionChangedEventArgs(
    string connectionId,
    string remotePeerId,
    P2pConnectionState state,
    string? localCandidateType,
    string? remoteCandidateType,
    string? errorMessage,
    string? localDtlsFingerprint = null,
    string? remoteDtlsFingerprint = null) : EventArgs
{
    public string ConnectionId { get; } = connectionId;
    public string RemotePeerId { get; } = remotePeerId;
    public P2pConnectionState State { get; } = state;
    public string? LocalCandidateType { get; } = localCandidateType;
    public string? RemoteCandidateType { get; } = remoteCandidateType;
    public string? ErrorMessage { get; } = errorMessage;
    public string? LocalDtlsFingerprint { get; } = localDtlsFingerprint;
    public string? RemoteDtlsFingerprint { get; } = remoteDtlsFingerprint;
}

public sealed class P2pControlMessageEventArgs(string connectionId, string json) : EventArgs
{
    public string ConnectionId { get; } = connectionId;
    public string Json { get; } = json;
}

public sealed class P2pChunkEventArgs(
    string connectionId,
    Guid transferId,
    long sequence,
    long offset,
    ReadOnlyMemory<byte> data) : EventArgs
{
    public string ConnectionId { get; } = connectionId;
    public Guid TransferId { get; } = transferId;
    public long Sequence { get; } = sequence;
    public long Offset { get; } = offset;
    public ReadOnlyMemory<byte> Data { get; } = data;
}
