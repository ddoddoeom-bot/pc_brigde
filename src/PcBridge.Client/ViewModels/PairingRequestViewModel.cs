using PcBridge.Client.Localization;
using PcBridge.Client.P2p;

namespace PcBridge.Client.ViewModels;

public sealed class PairingRequestViewModel(
    PairingRequestedEventArgs request,
    ILocalizationService? localization = null) : ObservableObject
{
    private string _status = (localization ?? LocalizationService.Current)["PairingApprovalPending"];

    public Guid RequestId => request.RequestId;
    public string ConnectionId => request.ConnectionId;
    public string JoiningDeviceName => request.RemoteDisplayName;
    public string JoiningHostName => request.RemoteHostName;
    public string SpaceName => request.SpaceName;
    public string VerificationNumber => request.VerificationNumber;
    public string Status { get => _status; set => SetProperty(ref _status, value); }
}
