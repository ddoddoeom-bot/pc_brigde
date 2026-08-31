using PcBridge.Core.P2p;

namespace PcBridge.Core.Security;

public sealed record TrustedPeerProfile(
    Guid DeviceId,
    string DisplayName,
    string HostName,
    string PublicKeySpki,
    string StablePeerId,
    IReadOnlyList<ConnectionSpaceRelation>? SpaceRelations = null);

public sealed record P2pSettings(string SignalServerUrl);

public sealed record PortableProfile(
    Guid DeviceId,
    string DeviceSecret,
    string DisplayName,
    string ServerUrl,
    bool ReceiveOnly,
    bool SoundsEnabled,
    IReadOnlyDictionary<Guid, string>? PendingPayloads = null,
    P2pIdentityProfile? P2pIdentity = null,
    IReadOnlyDictionary<Guid, TrustedPeerProfile>? TrustedPeers = null,
    P2pSettings? P2pSettings = null,
    string? BoundHostKey = null,
    ConnectionSpaceProfile? OwnedSpace = null,
    IReadOnlyDictionary<Guid, ConnectionSpaceProfile>? JoinedSpaces = null,
    string ThemeKey = "toss-blue",
    string? CultureName = null);
