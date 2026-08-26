using PcBridge.Core.P2p;
using PcBridge.Core.Security;
using PcBridge.Core.Transfer;

namespace PcBridge.Client.P2p;

public static class P2pTransferMessageKinds
{
    public const string Offer = "transfer-offer";
    public const string Decision = "transfer-decision";
    public const string Resume = "transfer-resume";
    public const string Ack = "transfer-ack";
    public const string Completed = "transfer-completed";
    public const string Cancelled = "transfer-cancelled";
}

public sealed record P2pTransferHandle(Guid TransferId, string ConnectionId);

public enum P2pTransferStatus
{
    Offered,
    WaitingForAcceptance,
    Accepted,
    Transferring,
    Verifying,
    Completed,
    Rejected,
    Cancelled,
    Failed
}

public sealed class IncomingTransferRequestedEventArgs(
    string connectionId,
    TrustedPeerProfile peer,
    TransferOffer offer) : EventArgs
{
    public string ConnectionId { get; } = connectionId;
    public TrustedPeerProfile Peer { get; } = peer;
    public TransferOffer Offer { get; } = offer;
}

public sealed class P2pTransferChangedEventArgs(
    Guid transferId,
    TrustedPeerProfile peer,
    string direction,
    P2pTransferStatus status,
    TransferProgress? progress = null,
    string? finalPath = null,
    string? errorMessage = null) : EventArgs
{
    public Guid TransferId { get; } = transferId;
    public TrustedPeerProfile Peer { get; } = peer;
    public string Direction { get; } = direction;
    public P2pTransferStatus Status { get; } = status;
    public TransferProgress? Progress { get; } = progress;
    public string? FinalPath { get; } = finalPath;
    public string? ErrorMessage { get; } = errorMessage;
}

public sealed class P2pBackgroundErrorEventArgs(string message, Exception exception) : EventArgs
{
    public string Message { get; } = message;
    public Exception Exception { get; } = exception;
}
