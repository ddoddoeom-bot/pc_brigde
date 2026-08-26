using PcBridge.Client.P2p;
using PcBridge.Core.Security;

namespace PcBridge.Client.ViewModels;

public sealed class DeviceSelectionViewModel : ObservableObject
{
    private bool _isSelected;
    private PeerPresenceState _presence = PeerPresenceState.Offline;
    private string? _errorMessage;
    private ConnectionSpaceRelation? _selectedRelation;

    public DeviceSelectionViewModel(TrustedPeerProfile peer)
    {
        Peer = peer ?? throw new ArgumentNullException(nameof(peer));
        _selectedRelation = peer.SpaceRelations?.FirstOrDefault();
    }

    public TrustedPeerProfile Peer { get; }
    public Guid Id => Peer.DeviceId;
    public string DisplayName => Peer.DisplayName;
    public string HostName => Peer.HostName;
    public bool IsOnline => Presence == PeerPresenceState.Online;
    public bool CanSelect => IsOnline && SelectedRelation is not null;
    public IReadOnlyList<ConnectionSpaceRelation> Relations => Peer.SpaceRelations ?? [];
    public ConnectionSpaceRelation? SelectedRelation
    {
        get => _selectedRelation;
        set
        {
            if (value is not null && !Relations.Contains(value))
                throw new ArgumentException("상대 PC의 연결 공간 관계가 아닙니다.", nameof(value));
            if (!SetProperty(ref _selectedRelation, value)) return;
            if (value is null) IsSelected = false;
            OnPropertyChanged(nameof(RelationText));
            OnPropertyChanged(nameof(CanSelect));
        }
    }
    public string RelationText => SelectedRelation is null
        ? "연결 공간 없음"
        : SelectedRelation.OwnerDeviceId == Peer.DeviceId
            ? $"{SelectedRelation.SpaceName} · 호스트"
            : $"{SelectedRelation.SpaceName} · 참여 장치";
    public PeerPresenceState Presence
    {
        get => _presence;
        private set
        {
            if (!SetProperty(ref _presence, value)) return;
            if (!IsOnline) IsSelected = false;
            OnPropertyChanged(nameof(IsOnline));
            OnPropertyChanged(nameof(CanSelect));
            OnPropertyChanged(nameof(PresenceText));
        }
    }
    public string PresenceText => IsOnline ? "온라인" : "오프라인";
    public string? ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value && CanSelect);
    }

    public void ApplyPresence(PeerPresenceState state, string? errorMessage)
    {
        ErrorMessage = errorMessage;
        Presence = state;
    }
}
