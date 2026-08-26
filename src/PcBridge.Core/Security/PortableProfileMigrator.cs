using PcBridge.Core.P2p;

namespace PcBridge.Core.Security;

public sealed record PortableProfileMigrationResult(
    PortableProfile Profile,
    bool Changed);

public static class PortableProfileMigrator
{
    public const string DefaultSignalServerUrl = "https://0.peerjs.com";

    public static PortableProfileMigrationResult EnsureP2pIdentity(PortableProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var changed = false;
        var identityProfile = profile.P2pIdentity;
        if (identityProfile is null)
        {
            using var identity = P2pIdentity.Create();
            identityProfile = identity.Profile;
            changed = true;
        }

        var trustedPeers = profile.TrustedPeers;
        if (trustedPeers is null)
        {
            trustedPeers = new Dictionary<Guid, TrustedPeerProfile>();
            changed = true;
        }

        var settings = profile.P2pSettings;
        if (settings is null)
        {
            settings = new P2pSettings(DefaultSignalServerUrl);
            changed = true;
        }

        if (!changed) return new PortableProfileMigrationResult(profile, false);

        return new PortableProfileMigrationResult(profile with
        {
            P2pIdentity = identityProfile,
            TrustedPeers = trustedPeers,
            P2pSettings = settings
        }, true);
    }

    public static PortableProfileMigrationResult EnsureConnectionSpaces(PortableProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var changed = false;
        var joinedSpaces = profile.JoinedSpaces;
        if (joinedSpaces is null)
        {
            joinedSpaces = new Dictionary<Guid, ConnectionSpaceProfile>();
            changed = true;
        }

        var peers = profile.TrustedPeers is null
            ? new Dictionary<Guid, TrustedPeerProfile>()
            : new Dictionary<Guid, TrustedPeerProfile>(profile.TrustedPeers);
        if (profile.TrustedPeers is null) changed = true;
        foreach (var (deviceId, peer) in peers.ToArray())
        {
            if (peer.SpaceRelations is { Count: > 0 }) continue;
            peers[deviceId] = peer with
            {
                SpaceRelations = [ConnectionSpaceProfiles.CreateLegacyRelation(profile.DeviceId, deviceId)]
            };
            changed = true;
        }

        if (!changed) return new PortableProfileMigrationResult(profile, false);
        return new PortableProfileMigrationResult(profile with
        {
            TrustedPeers = peers,
            JoinedSpaces = joinedSpaces
        }, true);
    }

    public static PortableProfileMigrationResult EnsureCurrent(PortableProfile profile)
    {
        var p2p = EnsureP2pIdentity(profile);
        var spaces = EnsureConnectionSpaces(p2p.Profile);
        return new PortableProfileMigrationResult(spaces.Profile, p2p.Changed || spaces.Changed);
    }
}
