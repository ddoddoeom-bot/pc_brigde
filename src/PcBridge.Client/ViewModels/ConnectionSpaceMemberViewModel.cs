using PcBridge.Core.Security;

namespace PcBridge.Client.ViewModels;

public sealed class ConnectionSpaceMemberViewModel(
    TrustedPeerProfile peer,
    ConnectionSpaceRelation relation)
{
    public TrustedPeerProfile Peer { get; } = peer;
    public ConnectionSpaceRelation Relation { get; } = relation;
    public Guid DeviceId => Peer.DeviceId;
    public string DisplayName => Peer.DisplayName;
    public string HostName => Peer.HostName;
    public string SpaceName => Relation.SpaceName;
}
