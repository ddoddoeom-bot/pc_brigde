using PcBridge.Core.Security;

namespace PcBridge.Client.ViewModels;

public sealed class ConnectionSpaceViewModel(
    ConnectionSpaceProfile profile,
    bool isOwned) : ObservableObject
{
    public ConnectionSpaceProfile Profile { get; } = profile;
    public Guid Id => Profile.SpaceId;
    public string Name => Profile.Name;
    public Guid OwnerDeviceId => Profile.OwnerDeviceId;
    public bool IsOwned { get; } = isOwned;
    public string RoleText => IsOwned ? "내가 관리하는 공간" : "참여 중 · 게스트";
}
