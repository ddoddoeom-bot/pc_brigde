using PcBridge.Core.Contracts;

namespace PcBridge.Core.P2p;

public sealed record TransferOffer(
    Guid TransferId,
    Guid SenderDeviceId,
    string SenderName,
    string SenderHostName,
    TransferManifestDto Manifest,
    DateTimeOffset CreatedAtUtc)
{
    public Guid SpaceId { get; init; }
    public string SpaceName { get; init; } = string.Empty;
    public Guid SpaceOwnerDeviceId { get; init; }
}

public sealed record TransferDecision(Guid TransferId, bool Accepted);
public sealed record TransferResume(Guid TransferId, long Offset);
public sealed record TransferChunkHeader(Guid TransferId, long Sequence, long Offset, int Length);
public sealed record TransferAck(Guid TransferId, long Offset);
public sealed record TransferCompleted(Guid TransferId, string Sha256);
public sealed record TransferCancelled(Guid TransferId, string Reason);
