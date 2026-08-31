namespace PcBridge.Core.P2p;

public sealed record PairingHello(
    int ProtocolVersion,
    Guid DeviceId,
    string DisplayName,
    string HostName,
    string PublicKeySpki,
    string Nonce,
    DateTimeOffset ExpiresAtUtc)
{
    public Guid SpaceId { get; init; }
    public string SpaceName { get; init; } = string.Empty;
    public Guid SpaceOwnerDeviceId { get; init; }
    public bool IsSpaceOwner { get; init; }
    public string LocalDtlsFingerprint { get; init; } = string.Empty;
    public string RemoteDtlsFingerprint { get; init; } = string.Empty;
}

public sealed record PairingApproval(
    Guid ApproverDeviceId,
    bool Accepted,
    string TranscriptSignature);

public sealed record AuthenticatedChallenge(
    int ProtocolVersion,
    Guid DeviceId,
    string ConnectionId,
    string Nonce,
    DateTimeOffset CreatedAtUtc);

public sealed record AuthenticatedProof(
    int ProtocolVersion,
    Guid DeviceId,
    Guid RemoteDeviceId,
    string ConnectionId,
    string LocalNonce,
    string RemoteNonce,
    string LocalDtlsFingerprint,
    string RemoteDtlsFingerprint,
    DateTimeOffset CreatedAtUtc,
    string Signature);
