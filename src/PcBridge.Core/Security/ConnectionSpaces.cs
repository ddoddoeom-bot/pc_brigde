namespace PcBridge.Core.Security;

public sealed record ConnectionSpaceProfile(
    Guid SpaceId,
    string Name,
    Guid OwnerDeviceId);

public sealed record ConnectionSpaceRelation(
    Guid SpaceId,
    string SpaceName,
    Guid OwnerDeviceId);

public static class ConnectionSpaceProfiles
{
    public static ConnectionSpaceRelation CreateLegacyRelation(Guid localDeviceId, Guid peerDeviceId)
    {
        if (localDeviceId == Guid.Empty || peerDeviceId == Guid.Empty || localDeviceId == peerDeviceId)
            throw new ArgumentException("기존 직접 연결의 장치 ID가 올바르지 않습니다.");
        var left = localDeviceId.ToString("N");
        var right = peerDeviceId.ToString("N");
        var ordered = string.CompareOrdinal(left, right) < 0
            ? left + right
            : right + left;
        var hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes("pcbridge-legacy-space-v1:" + ordered));
        var spaceBytes = hash[..16];
        var owner = string.CompareOrdinal(left, right) < 0 ? localDeviceId : peerDeviceId;
        return new ConnectionSpaceRelation(new Guid(spaceBytes), "기존 직접 연결", owner);
    }

    public static PortableProfile CreateOwnedSpace(PortableProfile profile, string name)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.OwnedSpace is not null)
            throw new InvalidOperationException("이 PC에는 이미 내 연결 공간이 있습니다.");

        var normalizedName = NormalizeName(name);
        return profile with
        {
            OwnedSpace = new ConnectionSpaceProfile(Guid.NewGuid(), normalizedName, profile.DeviceId),
            JoinedSpaces = profile.JoinedSpaces is null
                ? new Dictionary<Guid, ConnectionSpaceProfile>()
                : new Dictionary<Guid, ConnectionSpaceProfile>(profile.JoinedSpaces)
        };
    }

    public static PortableProfile AddApprovedPeer(
        PortableProfile profile,
        TrustedPeerProfile trustedPeer,
        ConnectionSpaceProfile space)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(trustedPeer);
        ArgumentNullException.ThrowIfNull(space);
        if (trustedPeer.DeviceId == profile.DeviceId)
            throw new InvalidOperationException("같은 장치를 연결 공간에 추가할 수 없습니다.");
        ValidateSpace(space);

        var localOwnsSpace = space.OwnerDeviceId == profile.DeviceId;
        var peerOwnsSpace = space.OwnerDeviceId == trustedPeer.DeviceId;
        if (!localOwnsSpace && !peerOwnsSpace)
            throw new InvalidOperationException("연결 공간 소유자가 두 장치 중 하나가 아닙니다.");
        if (localOwnsSpace && (profile.OwnedSpace is null || profile.OwnedSpace.SpaceId != space.SpaceId))
            throw new InvalidOperationException("이 PC가 소유한 연결 공간과 일치하지 않습니다.");

        var peers = profile.TrustedPeers is null
            ? new Dictionary<Guid, TrustedPeerProfile>()
            : new Dictionary<Guid, TrustedPeerProfile>(profile.TrustedPeers);
        peers.TryGetValue(trustedPeer.DeviceId, out var existing);
        if (existing is not null &&
            (!string.Equals(existing.PublicKeySpki, trustedPeer.PublicKeySpki, StringComparison.Ordinal) ||
             !string.Equals(existing.StablePeerId, trustedPeer.StablePeerId, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("기존 신뢰 PC의 장치 키가 변경되었습니다.");
        }

        var relations = (existing?.SpaceRelations ?? trustedPeer.SpaceRelations ?? [])
            .Where(relation => relation.SpaceId != space.SpaceId)
            .Append(new ConnectionSpaceRelation(space.SpaceId, space.Name, space.OwnerDeviceId))
            .ToArray();
        var updatedPeer = trustedPeer with { SpaceRelations = relations };
        peers[trustedPeer.DeviceId] = updatedPeer;

        var joinedSpaces = profile.JoinedSpaces is null
            ? new Dictionary<Guid, ConnectionSpaceProfile>()
            : new Dictionary<Guid, ConnectionSpaceProfile>(profile.JoinedSpaces);
        if (peerOwnsSpace) joinedSpaces[space.SpaceId] = space;

        return profile with
        {
            TrustedPeers = peers,
            JoinedSpaces = joinedSpaces
        };
    }

    public static bool HasActiveRelation(TrustedPeerProfile peer, Guid spaceId)
    {
        ArgumentNullException.ThrowIfNull(peer);
        return peer.SpaceRelations?.Any(relation => relation.SpaceId == spaceId) == true;
    }

    public static ConnectionSpaceRelation GetRelation(
        TrustedPeerProfile peer,
        Guid? preferredSpaceId = null)
    {
        ArgumentNullException.ThrowIfNull(peer);
        var relations = peer.SpaceRelations ?? [];
        var relation = preferredSpaceId is null
            ? relations.FirstOrDefault()
            : relations.FirstOrDefault(item => item.SpaceId == preferredSpaceId.Value);
        return relation ?? throw new InvalidOperationException("상대 PC와 활성 연결 공간 관계가 없습니다.");
    }

    public static PortableProfile RemoveRelation(
        PortableProfile profile,
        Guid peerDeviceId,
        Guid spaceId)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (peerDeviceId == Guid.Empty || spaceId == Guid.Empty)
            throw new ArgumentException("해제할 연결 공간 식별값이 올바르지 않습니다.");

        var peers = profile.TrustedPeers is null
            ? new Dictionary<Guid, TrustedPeerProfile>()
            : new Dictionary<Guid, TrustedPeerProfile>(profile.TrustedPeers);
        if (!peers.TryGetValue(peerDeviceId, out var peer) ||
            !HasActiveRelation(peer, spaceId))
        {
            throw new InvalidOperationException("해제할 연결 공간 관계를 찾을 수 없습니다.");
        }

        var remainingRelations = (peer.SpaceRelations ?? [])
            .Where(relation => relation.SpaceId != spaceId)
            .ToArray();
        if (remainingRelations.Length == 0)
            peers.Remove(peerDeviceId);
        else
            peers[peerDeviceId] = peer with { SpaceRelations = remainingRelations };

        var joinedSpaces = profile.JoinedSpaces is null
            ? new Dictionary<Guid, ConnectionSpaceProfile>()
            : new Dictionary<Guid, ConnectionSpaceProfile>(profile.JoinedSpaces);
        joinedSpaces.Remove(spaceId);

        return profile with
        {
            TrustedPeers = peers,
            JoinedSpaces = joinedSpaces
        };
    }

    private static string NormalizeName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var normalized = name.Trim();
        if (normalized.Length > 80)
            throw new ArgumentException("연결 공간 이름은 80자 이하여야 합니다.", nameof(name));
        return normalized;
    }

    private static void ValidateSpace(ConnectionSpaceProfile space)
    {
        if (space.SpaceId == Guid.Empty || space.OwnerDeviceId == Guid.Empty)
            throw new InvalidOperationException("연결 공간 식별값이 올바르지 않습니다.");
        _ = NormalizeName(space.Name);
    }
}
