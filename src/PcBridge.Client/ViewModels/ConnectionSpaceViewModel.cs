using PcBridge.Client.Localization;
using PcBridge.Core.Security;

namespace PcBridge.Client.ViewModels;

public sealed class ConnectionSpaceViewModel(
    ConnectionSpaceProfile profile,
    bool isOwned,
    ILocalizationService? localization = null) : ObservableObject
{
    private readonly ILocalizationService _localization = localization ?? LocalizationService.Current;
    public ConnectionSpaceProfile Profile { get; } = profile;
    public Guid Id => Profile.SpaceId;
    public string Name => Profile.Name;
    public Guid OwnerDeviceId => Profile.OwnerDeviceId;
    public bool IsOwned { get; } = isOwned;
    public string RoleText => IsOwned ? _localization["OwnedSpaceRole"] : _localization["GuestSpaceRole"];

    public void RefreshLocalization() => OnPropertyChanged(nameof(RoleText));
}
