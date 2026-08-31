using PcBridge.Core.Security;
using System.Security.Cryptography;

namespace PcBridge.Client.P2p;

public static class P2pMessageKinds
{
    public const string PairingHello = "pairing-hello";
    public const string PairingApproval = "pairing-approval";
    public const string AuthenticatedChallenge = "authenticated-challenge";
    public const string AuthenticatedProof = "authenticated-proof";
}

public sealed record P2pSessionCoordinatorOptions(
    P2pTransportOptions TransportOptions,
    TimeProvider TimeProvider,
    Func<int> PairingCodeGenerator,
    bool AutoConnectTrustedPeers = true)
{
    public IReadOnlyList<TimeSpan> PresenceRetryDelays { get; init; } =
        [
            TimeSpan.Zero,
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(15),
            TimeSpan.FromSeconds(30)
        ];
    public TimeSpan SustainedPresenceRetryDelay { get; init; } = TimeSpan.FromSeconds(30);
    public IReadOnlyList<TimeSpan> AuthenticationRetryDelays { get; init; } =
        [
            TimeSpan.Zero,
            TimeSpan.FromMilliseconds(500),
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(3)
        ];
    public int MaximumPairingCodeAttempts { get; init; } = 5;
    public TimeSpan PairingCodeAttemptWindow { get; init; } = TimeSpan.FromMinutes(10);

    public static P2pSessionCoordinatorOptions Default { get; } = new(
        P2pTransportOptions.Default,
        TimeProvider.System,
        () => RandomNumberGenerator.GetInt32(100_000_000));
}

public sealed record PairingCodeInfo(
    Guid RequestId,
    string ConnectionId,
    string Code,
    DateTimeOffset ExpiresAtUtc);

public enum PairingState
{
    CodeReady,
    Connecting,
    WaitingForApproval,
    WaitingForRemoteApproval,
    Approved,
    Rejected,
    Failed
}

public sealed class PairingRequestedEventArgs(
    Guid requestId,
    string connectionId,
    Guid remoteDeviceId,
    string remoteDisplayName,
    string remoteHostName,
    Guid spaceId,
    string spaceName,
    string verificationNumber,
    DateTimeOffset expiresAtUtc) : EventArgs
{
    public Guid RequestId { get; } = requestId;
    public string ConnectionId { get; } = connectionId;
    public Guid RemoteDeviceId { get; } = remoteDeviceId;
    public string RemoteDisplayName { get; } = remoteDisplayName;
    public string RemoteHostName { get; } = remoteHostName;
    public Guid SpaceId { get; } = spaceId;
    public string SpaceName { get; } = spaceName;
    public string VerificationNumber { get; } = verificationNumber;
    public DateTimeOffset ExpiresAtUtc { get; } = expiresAtUtc;
}

public sealed class PairingUpdatedEventArgs(
    Guid requestId,
    string connectionId,
    PairingState state,
    string? verificationNumber = null,
    string? errorMessage = null) : EventArgs
{
    public Guid RequestId { get; } = requestId;
    public string ConnectionId { get; } = connectionId;
    public PairingState State { get; } = state;
    public string? VerificationNumber { get; } = verificationNumber;
    public string? ErrorMessage { get; } = errorMessage;
}

public enum PeerPresenceState
{
    Offline,
    Connecting,
    Online,
    DirectConnectionFailed
}

public sealed class PeerPresenceChangedEventArgs(
    TrustedPeerProfile peer,
    string connectionId,
    PeerPresenceState state,
    string? errorMessage = null) : EventArgs
{
    public TrustedPeerProfile Peer { get; } = peer;
    public string ConnectionId { get; } = connectionId;
    public PeerPresenceState State { get; } = state;
    public string? ErrorMessage { get; } = errorMessage;
}

public sealed class ProfileChangedEventArgs(PortableProfile profile) : EventArgs
{
    public PortableProfile Profile { get; } = profile;
}

public sealed class TrustedControlMessageEventArgs(
    string connectionId,
    TrustedPeerProfile peer,
    string kind,
    string payloadJson) : EventArgs
{
    public string ConnectionId { get; } = connectionId;
    public TrustedPeerProfile Peer { get; } = peer;
    public string Kind { get; } = kind;
    public string PayloadJson { get; } = payloadJson;
}

public sealed record TrustedPeerConnection(
    string ConnectionId,
    TrustedPeerProfile Peer);

public interface ITrustedPeerSession
{
    Guid LocalDeviceId { get; }
    string LocalDisplayName { get; }
    string LocalHostName { get; }
    event EventHandler<TrustedControlMessageEventArgs>? TrustedControlMessageReceived;
    bool TryGetAuthenticatedConnection(Guid peerDeviceId, out TrustedPeerConnection connection);
    Task SendTrustedControlAsync(
        Guid peerDeviceId,
        string kind,
        object payload,
        CancellationToken ct = default);
}
