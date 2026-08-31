using PcBridge.Core.P2p;
using System.Globalization;

namespace PcBridge.Core.Security;

public sealed record PortableProfileMigrationResult(
    PortableProfile Profile,
    bool Changed);

public static class PortableProfileMigrator
{
    public const string DefaultSignalServerUrl = "https://0.peerjs.com";
    public const string KoreanCultureName = "ko-KR";
    public const string EnglishCultureName = "en-US";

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

    public static PortableProfileMigrationResult EnsureCulture(
        PortableProfile profile,
        string? preferredCultureName = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var normalized = NormalizeCultureName(profile.CultureName, preferredCultureName);
        if (string.Equals(profile.CultureName, normalized, StringComparison.Ordinal))
            return new PortableProfileMigrationResult(profile, false);
        return new PortableProfileMigrationResult(profile with { CultureName = normalized }, true);
    }

    public static string NormalizeCultureName(
        string? requestedCultureName,
        string? preferredCultureName = null)
    {
        if (string.Equals(requestedCultureName, KoreanCultureName, StringComparison.OrdinalIgnoreCase))
            return KoreanCultureName;
        if (string.Equals(requestedCultureName, EnglishCultureName, StringComparison.OrdinalIgnoreCase))
            return EnglishCultureName;
        if (!string.IsNullOrWhiteSpace(requestedCultureName))
            return EnglishCultureName;

        var preferred = string.IsNullOrWhiteSpace(preferredCultureName)
            ? CultureInfo.CurrentUICulture.Name
            : preferredCultureName;
        return preferred.StartsWith("ko", StringComparison.OrdinalIgnoreCase)
            ? KoreanCultureName
            : EnglishCultureName;
    }

    public static PortableProfileMigrationResult EnsureCurrent(
        PortableProfile profile,
        string? preferredCultureName = null)
    {
        var p2p = EnsureP2pIdentity(profile);
        var spaces = EnsureConnectionSpaces(p2p.Profile);
        var culture = EnsureCulture(spaces.Profile, preferredCultureName);
        return new PortableProfileMigrationResult(
            culture.Profile,
            p2p.Changed || spaces.Changed || culture.Changed);
    }
}
