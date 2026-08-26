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
}

public sealed record PairingApproval(
    Guid ApproverDeviceId,
    bool Accepted,
    string TranscriptSignature);

public sealed record AuthenticatedHello(
    int ProtocolVersion,
    Guid DeviceId,
    string Nonce,
    DateTimeOffset CreatedAtUtc,
    string Signature);
