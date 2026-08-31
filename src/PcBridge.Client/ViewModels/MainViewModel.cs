using PcBridge.Client.P2p;
using PcBridge.Client.Services;
using PcBridge.Client.Appearance;
using PcBridge.Client.Distribution;
using PcBridge.Client.Localization;
using PcBridge.Core.P2p;
using PcBridge.Core.Portable;
using PcBridge.Core.Security;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;

namespace PcBridge.Client.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable, IAsyncDisposable
{
    private readonly PortablePaths _paths;
    private readonly string _hostKey;
    private readonly LocalHistoryRepository _historyRepository;
    private readonly PayloadPreparer _payloadPreparer;
    private readonly IVaultPepperProvider _vaultPepperProvider;
    private readonly ILocalizationService _localization;
    private readonly HashSet<DeviceSelectionViewModel> _trackedDevices = [];
    private readonly SemaphoreSlim _p2pLifecycleGate = new(1, 1);
    private readonly object _disposeSync = new();
    private PortableProfile? _profile;
    private P2pSessionCoordinator? _session;
    private P2pTransferCoordinator? _transfers;
    private P2pRuntimeController? _runtime;
    private ProfilePersistenceQueue? _profilePersistence;
    private NotificationService? _notifications;
    private string? _pin;
    private nint _windowHandle;
    private bool _hasVault;
    private bool _needsLegacyMigration;
    private bool _isUnlocked;
    private bool _isBusy;
    private bool _receiveOnly;
    private bool _soundsEnabled = true;
    private bool _isP2pReady;
    private string _statusMessage = "포터블 앱을 준비하고 있습니다.";
    private string _errorMessage = string.Empty;
    private Guid? _peerConnectionErrorDeviceId;
    private string? _peerConnectionErrorMessage;
    private string _pairingCodeInput = string.Empty;
    private string _ownedSpaceNameInput = $"{Environment.MachineName} 연결 공간";
    private string _activePairingSummary = "연결 코드를 만들거나 입력하세요.";
    private string _p2pStatus = "P2P: 잠김";
    private PairingRequestViewModel? _selectedPairing;
    private TransferItemViewModel? _selectedIncoming;
    private TransferItemViewModel? _selectedHistory;
    private int _failedPinAttempts;
    private DateTimeOffset? _pinLockedUntil;
    private Task? _disposeTask;
    private bool _disposed;

    public MainViewModel() : this(CreateRuntimeContext(), null, LocalizationService.Current)
    {
    }

    public MainViewModel(NotificationService notifications) : this(CreateRuntimeContext(), notifications, LocalizationService.Current)
    {
    }

    private MainViewModel(
        (PortablePaths Paths, string HostKey) context,
        NotificationService? notifications,
        ILocalizationService localization)
        : this(context.Paths, context.HostKey, notifications, localization)
    {
    }

    public MainViewModel(PortablePaths paths, string hostKey) : this(paths, hostKey, null, LocalizationService.Current)
    {
    }

    public MainViewModel(
        PortablePaths paths,
        string hostKey,
        ILocalizationService localization)
        : this(paths, hostKey, null, localization)
    {
    }

    private MainViewModel(
        PortablePaths paths,
        string hostKey,
        NotificationService? notifications,
        ILocalizationService localization)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _hostKey = HostKey.Validate(hostKey);
        _notifications = notifications;
        _localization = localization ?? throw new ArgumentNullException(nameof(localization));
        if (!string.Equals(_paths.HostKey, _hostKey, StringComparison.Ordinal))
            throw new ArgumentException("현재 PC의 호스트 경로가 일치하지 않습니다.", nameof(paths));
        _historyRepository = new LocalHistoryRepository(_paths.HistoryFile);
        _payloadPreparer = new PayloadPreparer(_paths);
        _vaultPepperProvider = new WindowsVaultPepperProvider();
        var legacyState = LegacyProfileClaimService.GetState(_paths, _hostKey);
        _needsLegacyMigration = !File.Exists(_paths.VaultFile) &&
            legacyState == LegacyProfileState.Claimable;
        _hasVault = File.Exists(_paths.VaultFile) || _needsLegacyMigration;
        _statusMessage = _needsLegacyMigration
            ? "기존 장치 설정을 숫자 8자리 PIN으로 이 PC에 가져오세요."
            : _hasVault
                ? "숫자 8자리 PIN으로 장치를 여세요."
                : "이 PC를 먼저 등록하세요.";

        RefreshCommand = new AsyncCommand(_ => RefreshAsync(), ReportCommandError, _ => IsUnlocked);
        CreateOwnedSpaceCommand = new AsyncCommand(
            _ => CreateOwnedSpaceAsync(OwnedSpaceNameInput),
            ReportCommandError,
            _ => CanCreateOwnedSpace);
        CreatePairingCommand = new AsyncCommand(
            _ => CreatePairingAsync(),
            ReportCommandError,
            _ => CanCreatePairingRequest);
        JoinPairingCommand = new AsyncCommand(
            _ => JoinPairingAsync(),
            ReportCommandError,
            _ => CanJoinPairing);
        ApprovePairingCommand = new AsyncCommand(
            _ => ApprovePairingAsync(), ReportCommandError, _ => HasSelectedPairing);
        RejectPairingCommand = new AsyncCommand(
            _ => RejectPairingAsync(), ReportCommandError, _ => HasSelectedPairing);
        AcceptTransferCommand = new AsyncCommand(
            item => AcceptTransferAsync(item as TransferItemViewModel),
            ReportCommandError,
            item => item is TransferItemViewModel transfer && transfer.CanAccept);
        RejectTransferCommand = new AsyncCommand(
            item => RejectTransferAsync(item as TransferItemViewModel),
            ReportCommandError,
            item => item is TransferItemViewModel transfer && transfer.CanReject);
        CancelTransferCommand = new AsyncCommand(
            item => CancelTransferAsync(item as TransferItemViewModel),
            ReportCommandError,
            item => item is TransferItemViewModel transfer && transfer.CanCancel);
        SaveSettingsCommand = new AsyncCommand(_ => SaveSettingsAsync(), ReportCommandError, _ => IsUnlocked);
        SelectThemeCommand = new AsyncCommand(
            option => SelectThemeAsync(option as ThemeOptionViewModel),
            ReportCommandError,
            option => IsUnlocked && option is ThemeOptionViewModel);
        SelectLanguageCommand = new AsyncCommand(
            culture => SetCultureAsync(culture as string),
            ReportCommandError,
            culture => IsUnlocked && culture is string);
        LockCommand = new AsyncCommand(_ => LockAsync(), ReportCommandError, _ => IsUnlocked);
        OpenDownloadFolderCommand = new AsyncCommand(_ =>
        {
            OpenDownloadFolder();
            return Task.CompletedTask;
        }, ReportCommandError);
        SelectAllDestinationsCommand = new AsyncCommand(
            _ => SelectAllDestinationsAsync(),
            ReportCommandError,
            _ => CanSelectAnyDestination);
        ClearDestinationSelectionCommand = new AsyncCommand(
            _ => ClearDestinationSelectionAsync(),
            ReportCommandError,
            _ => CanClearDestinationSelection);
        Devices.CollectionChanged += OnDevicesChanged;
        ApplyTheme(ThemePalette.Default.Key);
    }

    public ObservableCollection<DeviceSelectionViewModel> Devices { get; } = [];
    public ObservableCollection<ConnectionSpaceViewModel> JoinedSpaces { get; } = [];
    public ObservableCollection<ConnectionSpaceMemberViewModel> OwnedSpaceGuests { get; } = [];
    public ObservableCollection<PairingRequestViewModel> Pairings { get; } = [];
    public ObservableCollection<TransferItemViewModel> IncomingTransfers { get; } = [];
    public ObservableCollection<TransferItemViewModel> OutgoingTransfers { get; } = [];
    public ObservableCollection<TransferItemViewModel> ActiveTransfers { get; } = [];
    public ObservableCollection<TransferItemViewModel> History { get; } = [];
    public PayloadPreparationViewModel Preparation { get; } = new();
    public IReadOnlyList<ThemeOptionViewModel> ThemeOptions { get; } =
        ThemePalette.All.Select(palette => new ThemeOptionViewModel(palette)).ToArray();
    public string VersionDisplayText => AppVersionInfo.GetDisplayText(
        typeof(AppVersionInfo).Assembly,
        _localization);
    public string CultureName => _localization.CultureName;
    public bool IsKorean => string.Equals(
        CultureName,
        PortableProfileMigrator.KoreanCultureName,
        StringComparison.Ordinal);
    public bool IsEnglish => string.Equals(
        CultureName,
        PortableProfileMigrator.EnglishCultureName,
        StringComparison.Ordinal);

    public AsyncCommand RefreshCommand { get; }
    public AsyncCommand CreateOwnedSpaceCommand { get; }
    public AsyncCommand CreatePairingCommand { get; }
    public AsyncCommand JoinPairingCommand { get; }
    public AsyncCommand ApprovePairingCommand { get; }
    public AsyncCommand RejectPairingCommand { get; }
    public AsyncCommand AcceptTransferCommand { get; }
    public AsyncCommand RejectTransferCommand { get; }
    public AsyncCommand CancelTransferCommand { get; }
    public AsyncCommand SaveSettingsCommand { get; }
    public AsyncCommand SelectThemeCommand { get; }
    public AsyncCommand SelectLanguageCommand { get; }
    public AsyncCommand LockCommand { get; }
    public AsyncCommand OpenDownloadFolderCommand { get; }
    public AsyncCommand SelectAllDestinationsCommand { get; }
    public AsyncCommand ClearDestinationSelectionCommand { get; }

    public bool HasVault
    {
        get => _hasVault;
        private set
        {
            if (!SetProperty(ref _hasVault, value)) return;
            OnPropertyChanged(nameof(NeedsSetup));
            OnPropertyChanged(nameof(IsLocked));
        }
    }
    public bool NeedsLegacyMigration
    {
        get => _needsLegacyMigration;
        private set => SetProperty(ref _needsLegacyMigration, value);
    }
    public bool NeedsSetup => !HasVault;
    public bool IsUnlocked
    {
        get => _isUnlocked;
        private set
        {
            if (!SetProperty(ref _isUnlocked, value)) return;
            OnPropertyChanged(nameof(IsLocked));
            OnPropertyChanged(nameof(DeviceDisplayName));
            RaiseCommandStates();
        }
    }
    public bool IsLocked => HasVault && !IsUnlocked;
    public bool IsBusy { get => _isBusy; private set => SetProperty(ref _isBusy, value); }
    public bool ReceiveOnly
    {
        get => _receiveOnly;
        set
        {
            if (!SetProperty(ref _receiveOnly, value)) return;
            OnPropertyChanged(nameof(CanSendFiles));
        }
    }
    public bool SoundsEnabled
    {
        get => _soundsEnabled;
        set
        {
            if (!SetProperty(ref _soundsEnabled, value)) return;
            if (_notifications is not null) _notifications.SoundsEnabled = value;
        }
    }
    public bool CanSendFiles => IsUnlocked && !ReceiveOnly;
    public bool CanCreatePairing => _profile?.OwnedSpace is not null;
    public bool HasOwnedSpace => _profile?.OwnedSpace is not null;
    public bool CanCreateOwnedSpace => IsUnlocked && !HasOwnedSpace && !string.IsNullOrWhiteSpace(OwnedSpaceNameInput);
    public bool CanCreatePairingRequest => IsUnlocked && CanCreatePairing && _isP2pReady;
    public bool CanJoinPairing => IsUnlocked && _isP2pReady && PairingCodeInput.Length == 8;
    public bool HasSelectedPairing => SelectedPairing is not null;
    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }
    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            _peerConnectionErrorDeviceId = null;
            _peerConnectionErrorMessage = null;
            SetProperty(ref _errorMessage, value);
        }
    }
    public string P2pStatus { get => _p2pStatus; private set => SetProperty(ref _p2pStatus, value); }
    public string PairingCodeInput
    {
        get => _pairingCodeInput;
        set
        {
            var digits = new string((value ?? string.Empty).Where(char.IsDigit).Take(8).ToArray());
            if (!SetProperty(ref _pairingCodeInput, digits)) return;
            OnPropertyChanged(nameof(CanJoinPairing));
            JoinPairingCommand.RaiseCanExecuteChanged();
        }
    }
    public string ActivePairingSummary
    {
        get => _activePairingSummary;
        private set => SetProperty(ref _activePairingSummary, value);
    }
    public PairingRequestViewModel? SelectedPairing
    {
        get => _selectedPairing;
        set
        {
            if (!SetProperty(ref _selectedPairing, value)) return;
            OnPropertyChanged(nameof(HasSelectedPairing));
            ApprovePairingCommand.RaiseCanExecuteChanged();
            RejectPairingCommand.RaiseCanExecuteChanged();
        }
    }
    public TransferItemViewModel? SelectedIncoming
    {
        get => _selectedIncoming;
        set => SetProperty(ref _selectedIncoming, value);
    }
    public TransferItemViewModel? SelectedHistory
    {
        get => _selectedHistory;
        set => SetProperty(ref _selectedHistory, value);
    }
    public string DeviceDisplayName => _profile?.DisplayName ?? (DistributionMode.IsInstalled ? "PC Bridge" : "PC Bridge Portable");
    public string CurrentHostName => Environment.MachineName;
    public string CurrentHostKey => _hostKey;
    public PortablePaths RuntimePaths => _paths;
    public string OwnedSpaceName => _profile?.OwnedSpace?.Name ?? string.Empty;
    public string OwnedSpaceSummary => _profile?.OwnedSpace is null
        ? "아직 이 PC가 관리하는 연결 공간이 없습니다."
        : $"{_profile.OwnedSpace.Name} · 호스트";
    public string OwnedSpaceNameInput
    {
        get => _ownedSpaceNameInput;
        set
        {
            if (!SetProperty(ref _ownedSpaceNameInput, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(CanCreateOwnedSpace));
            CreateOwnedSpaceCommand.RaiseCanExecuteChanged();
        }
    }
    public string SignalServiceUrl => _profile?.P2pSettings?.SignalServerUrl ?? PortableProfileMigrator.DefaultSignalServerUrl;
    public string DownloadPath => _paths.DownloadDirectory;
    public string SelectedThemeName => ThemeOptions.FirstOrDefault(option => option.IsSelected)?.DisplayName
        ?? ThemePalette.Default.DisplayName;
    public int SelectedDestinationCount => Devices.Count(device => device.IsSelected && device.CanSelect);
    public bool CanSelectAnyDestination => Devices.Any(device => device.CanSelect && !device.IsSelected);
    public bool CanClearDestinationSelection => Devices.Any(device => device.IsSelected);
    public string SelectedDestinationSummary
    {
        get
        {
            var selected = Devices.Where(device => device.IsSelected && device.CanSelect).ToArray();
            return selected.Length switch
            {
                0 => "받을 PC를 선택하세요.",
                1 => $"{selected[0].DisplayName} · {selected[0].SelectedRelation!.SpaceName}",
                _ => $"{selected[0].DisplayName} 외 {selected.Length - 1}대"
            };
        }
    }

    public async Task AttachWindowAsync(nint windowHandle)
    {
        _windowHandle = windowHandle;
        if (IsUnlocked && _profile is not null && _session is null)
        {
            try
            {
                await StartP2pAsync(_profile);
            }
            catch (Exception exception)
            {
                ErrorMessage = FriendlyMessage(exception);
                P2pStatus = "P2P: 오류";
            }
        }
    }

    public async Task CreateProfileAsync(
        string displayName,
        string pin,
        string pinConfirmation)
    {
        ClearMessages();
        if (string.IsNullOrWhiteSpace(displayName))
        {
            ErrorMessage = "PC 이름을 입력하세요.";
            return;
        }
        if (!IsEightDigitPin(pin))
        {
            ErrorMessage = "PIN은 숫자 8자리로 입력하세요.";
            return;
        }
        if (pin != pinConfirmation)
        {
            ErrorMessage = "PIN 확인이 일치하지 않습니다.";
            return;
        }

        IsBusy = true;
        try
        {
            var baseProfile = new PortableProfile(
                Guid.NewGuid(),
                Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
                displayName.Trim(),
                string.Empty,
                false,
                true,
                new Dictionary<Guid, string>(),
                BoundHostKey: _hostKey,
                CultureName: _localization.CultureName);
            var profile = PortableProfileMigrator.EnsureCurrent(baseProfile).Profile;
            await PortableVault.CreateProtectedAsync(
                _paths.VaultFile,
                pin,
                profile,
                _vaultPepperProvider);
            HasVault = true;
            NeedsLegacyMigration = false;
            _pin = pin;
            _profilePersistence = CreateProfilePersistenceQueue(pin);
            _profile = profile;
            ApplyCulture(profile.CultureName);
            ApplyTheme(profile.ThemeKey);
            IsUnlocked = true;
            RaiseProfileProperties();
            await StartP2pAsync(profile);
        }
        catch (Exception exception)
        {
            ErrorMessage = FriendlyMessage(exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task UnlockAsync(string pin)
    {
        ClearMessages();
        if (!IsEightDigitPin(pin))
        {
            ErrorMessage = "PIN은 숫자 8자리로 입력하세요.";
            return;
        }
        if (_pinLockedUntil is not null && DateTimeOffset.UtcNow < _pinLockedUntil)
        {
            ErrorMessage = $"PIN 입력이 잠겼습니다. {Math.Ceiling((_pinLockedUntil.Value - DateTimeOffset.UtcNow).TotalSeconds)}초 후 다시 시도하세요.";
            return;
        }

        IsBusy = true;
        try
        {
            PortableProfile unlocked;
            if (File.Exists(_paths.VaultFile))
            {
                var result = await PortableVault.UnlockProtectedAsync(
                    _paths.VaultFile,
                    pin,
                    _vaultPepperProvider);
                unlocked = result.Profile;
            }
            else
            {
                await LegacyProfileClaimService.ClaimAsync(_paths, pin, _hostKey);
                var result = await PortableVault.UnlockProtectedAsync(
                    _paths.VaultFile,
                    pin,
                    _vaultPepperProvider);
                unlocked = result.Profile;
            }
            if (unlocked.BoundHostKey is not null &&
                !string.Equals(unlocked.BoundHostKey, _hostKey, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "다른 PC의 장치 설정입니다. 이 PC를 새 장치로 등록하세요.");
            }
            var hostBindingAdded = unlocked.BoundHostKey is null;
            if (hostBindingAdded) unlocked = unlocked with { BoundHostKey = _hostKey };
            var migration = PortableProfileMigrator.EnsureCurrent(unlocked, _localization.CultureName);
            if (migration.Changed || hostBindingAdded)
            {
                var backup = _paths.VaultFile + ".pre-p2p.bak";
                if (!File.Exists(backup)) File.Copy(_paths.VaultFile, backup);
                await PortableVault.CreateProtectedAsync(
                    _paths.VaultFile,
                    pin,
                    migration.Profile,
                    _vaultPepperProvider);
            }

            _failedPinAttempts = 0;
            _pinLockedUntil = null;
            _pin = pin;
            _profilePersistence = CreateProfilePersistenceQueue(pin);
            _profile = migration.Profile;
            ApplyCulture(migration.Profile.CultureName);
            ApplyTheme(migration.Profile.ThemeKey);
            ReceiveOnly = migration.Profile.ReceiveOnly;
            SoundsEnabled = migration.Profile.SoundsEnabled;
            IsUnlocked = true;
            HasVault = true;
            NeedsLegacyMigration = false;
            RaiseProfileProperties();
            await StartP2pAsync(migration.Profile);
        }
        catch (VaultUnlockException exception)
        {
            _failedPinAttempts++;
            if (_failedPinAttempts >= 5)
            {
                _pinLockedUntil = DateTimeOffset.UtcNow.AddSeconds(30 * Math.Min(4, _failedPinAttempts - 4));
            }
            ErrorMessage = exception.Message;
        }
        catch (Exception exception)
        {
            ErrorMessage = FriendlyMessage(exception);
            P2pStatus = "P2P: 오류";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task CreateOwnedSpaceAsync(string name)
    {
        ClearMessages();
        if (_profile is null)
        {
            ErrorMessage = "잠금을 먼저 해제하세요.";
            return;
        }

        try
        {
            var previousProfile = _profile;
            _profile = ConnectionSpaceProfiles.CreateOwnedSpace(previousProfile, name);
            await PersistProfileAsync();
            if (_isP2pReady) _session?.ApplyOwnedSpace(_profile.OwnedSpace!);
            RaiseProfileProperties();
            StatusMessage = $"{_profile.OwnedSpace!.Name}을 만들었습니다. 이제 게스트 초대 코드를 만들 수 있습니다.";
        }
        catch (Exception exception)
        {
            ErrorMessage = FriendlyMessage(exception);
        }
    }

    public Task LeaveJoinedSpaceAsync(ConnectionSpaceViewModel? space) =>
        space is null
            ? Task.CompletedTask
            : RemoveSpaceRelationAsync(space.OwnerDeviceId, space.Id, $"{space.Name}에서 나왔습니다.");

    public Task RemoveOwnedSpaceGuestAsync(ConnectionSpaceMemberViewModel? member) =>
        member is null
            ? Task.CompletedTask
            : RemoveSpaceRelationAsync(
                member.DeviceId,
                member.Relation.SpaceId,
                $"{member.DisplayName}의 내 연결 공간 참여를 해제했습니다.");

    public async Task SendFilesAsync(IReadOnlyList<string> paths)
    {
        ClearMessages();
        if (_transfers is null || _profile is null)
        {
            ErrorMessage = "P2P 연결 엔진이 준비되지 않았습니다.";
            return;
        }
        if (ReceiveOnly)
        {
            ErrorMessage = "이 장치는 수신 전용이라 파일을 보낼 수 없습니다.";
            return;
        }
        var recipients = Devices.Where(device => device.IsSelected && device.IsOnline).ToArray();
        if (recipients.Length == 0)
        {
            ErrorMessage = "온라인인 받을 PC를 한 대 이상 선택하세요.";
            return;
        }

        IsBusy = true;
        try
        {
            StatusMessage = "전송 파일 준비 중 · 1/1";
            Preparation.Begin(1, 1);
            var progress = new Progress<PayloadPreparationProgress>(Preparation.Update);
            var payload = await _payloadPreparer.PrepareAsync(paths, progress);
            using var payloadBatchUse = payload.AcquireUse();
            var offeredCount = 0;
            var failedRecipients = new List<string>();
            for (var index = 0; index < recipients.Length; index++)
            {
                try
                {
                    var relation = recipients[index].SelectedRelation
                        ?? throw new InvalidOperationException("선택한 PC와 연결 공간 관계가 없습니다.");
                    var handle = await _transfers.OfferAsync(recipients[index].Peer, relation, payload);
                    var item = new TransferItemViewModel(
                        handle.TransferId,
                        payload.Manifest,
                        recipients[index].Peer,
                        false,
                        DateTimeOffset.UtcNow,
                        "상대방 수락 대기",
                        relation.SpaceName,
                        P2pTransferStatus.WaitingForAcceptance);
                    OutgoingTransfers.Insert(0, item);
                    offeredCount++;
                }
                catch (Exception exception)
                {
                    failedRecipients.Add($"{recipients[index].DisplayName}: {FriendlyMessage(exception)}");
                }
            }
            if (offeredCount == 0)
            {
                ErrorMessage = $"전송 요청을 보내지 못했습니다. {string.Join(" / ", failedRecipients)}";
            }
            else
            {
                StatusMessage = failedRecipients.Count == 0
                    ? $"{offeredCount}대에 전송 요청을 보냈습니다. 상대방의 받기를 기다립니다."
                    : $"{offeredCount}대에 요청을 보냈고 {failedRecipients.Count}대는 실패했습니다.";
                if (failedRecipients.Count > 0)
                    ErrorMessage = string.Join(" / ", failedRecipients);
            }
        }
        catch (Exception exception)
        {
            ErrorMessage = FriendlyMessage(exception);
        }
        finally
        {
            Preparation.Finish();
            IsBusy = false;
        }
    }

    public async Task DeleteAllHistoryAsync()
    {
        ClearMessages();
        try
        {
            await _historyRepository.DeleteAllAsync();
            History.Clear();
            StatusMessage = "이 PC의 전송 기록을 모두 삭제했습니다. 실제 파일은 유지됩니다.";
        }
        catch (Exception exception)
        {
            ErrorMessage = FriendlyMessage(exception);
        }
    }

    public async Task RefreshAsync()
    {
        if (_session is null || _profile is null) return;
        ClearMessages();
        foreach (var device in Devices)
        {
            try { await _session.RefreshPeerAsync(device.Id); }
            catch (Exception exception) { device.ApplyPresence(PeerPresenceState.DirectConnectionFailed, exception.Message); }
        }
        await LoadHistoryAsync();
        StatusMessage = "신뢰 PC의 연결 상태를 새로 확인했습니다.";
    }

    public async Task ResetPortableDeviceAsync()
    {
        ClearMessages();
        IsBusy = true;
        try
        {
            await LockAsync();
            await LegacyProfileClaimService.RetireForHostAsync(_paths, _hostKey);
            foreach (var securityPath in new[]
            {
                _paths.VaultFile,
                _paths.VaultFile + ".hostkey",
                _paths.VaultFile + ".pre-v2.bak",
                _paths.VaultFile + ".pre-p2p.bak"
            })
            {
                if (File.Exists(securityPath)) File.Delete(securityPath);
            }
            if (File.Exists(_paths.HistoryFile)) File.Delete(_paths.HistoryFile);
            foreach (var partial in Directory.EnumerateFiles(_paths.TempDirectory, "*.partial"))
            {
                try { File.Delete(partial); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            }
            HasVault = false;
            NeedsLegacyMigration = false;
            StatusMessage = "이 PC의 장치 인증정보와 기록을 초기화했습니다. 다운로드 파일은 유지됩니다.";
        }
        catch (Exception exception)
        {
            HasVault = File.Exists(_paths.VaultFile);
            ErrorMessage = FriendlyMessage(exception);
            StatusMessage = "이 PC 초기화를 완료하지 못했습니다.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void Dispose()
    {
        DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    public ValueTask DisposeAsync()
    {
        lock (_disposeSync)
        {
            return new ValueTask(_disposeTask ??= DisposeCoreAsync());
        }
    }

    private async Task DisposeCoreAsync()
    {
        _disposed = true;
        Devices.CollectionChanged -= OnDevicesChanged;
        foreach (var device in _trackedDevices)
            device.PropertyChanged -= OnDevicePropertyChanged;
        _trackedDevices.Clear();
        try
        {
            await DisposeP2pAsync();
            await FlushProfilePersistenceAsync();
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"PC Bridge 종료 정리 오류: {exception}");
        }
        _notifications?.Dispose();
        _notifications = null;
        _profilePersistence = null;
        _pin = null;
        _p2pLifecycleGate.Dispose();
    }

    private async Task StartP2pAsync(PortableProfile profile)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_windowHandle == nint.Zero)
        {
            StatusMessage = "창 초기화를 기다리는 중입니다.";
            return;
        }

        await _p2pLifecycleGate.WaitAsync();
        try
        {
            await DisposeP2pCoreAsync();
            ObjectDisposedException.ThrowIf(_disposed, this);
            _isP2pReady = false;
            RaiseCommandStates();
            Devices.Clear();
            foreach (var peer in profile.TrustedPeers?.Values ?? [])
            {
                Devices.Add(new DeviceSelectionViewModel(peer));
            }
            _notifications ??= new NotificationService();
            _notifications.SoundsEnabled = profile.SoundsEnabled;

#pragma warning disable CA2000 // Ownership transfers to P2pSessionCoordinator; the catch below disposes pre-transfer failures.
            WebView2P2pTransport? unownedTransport = new();
#pragma warning restore CA2000
            try
            {
                var transportOptions = P2pTransportOptions.Default with
                {
                    UserDataDirectory = _paths.WebViewDataDirectory
                };
                var transport = unownedTransport;
                _session = new P2pSessionCoordinator(
                    transport,
                    P2pSessionCoordinatorOptions.Default with { TransportOptions = transportOptions });
                unownedTransport = null;
                _session.PairingRequested += OnPairingRequested;
                _session.PairingUpdated += OnPairingUpdated;
                _session.PeerPresenceChanged += OnPeerPresenceChanged;
                _session.ProfileChanged += OnProfileChanged;

                _transfers = new P2pTransferCoordinator(
                    _session,
                    transport,
                    new PartialTransferStore(_paths),
                    _historyRepository);
                _transfers.IncomingTransferRequested += OnIncomingTransferRequested;
                _transfers.TransferChanged += OnTransferChanged;
                _transfers.BackgroundError += OnTransferBackgroundError;
                _runtime = new P2pRuntimeController(_transfers, _session);

                P2pStatus = "P2P: 연결 중";
                StatusMessage = "신호 서비스에 장치 정보를 등록하고 있습니다.";
                await _session.StartAsync(profile, _windowHandle);
                if (_profile?.OwnedSpace is not null)
                    _session.ApplyOwnedSpace(_profile.OwnedSpace);
                await LoadHistoryAsync();
                _isP2pReady = true;
                RaiseCommandStates();
                P2pStatus = "P2P: 연결됨";
                StatusMessage = $"{profile.DisplayName} · 파일 전송 준비 완료";
                OnPropertyChanged(nameof(DeviceDisplayName));
                OnPropertyChanged(nameof(SignalServiceUrl));
            }
            catch
            {
                if (_session is not null || _transfers is not null || _runtime is not null)
                {
                    await DisposeP2pCoreAsync();
                }
                if (unownedTransport is not null)
                {
                    await unownedTransport.DisposeAsync();
                }
                throw;
            }
        }
        finally
        {
            _p2pLifecycleGate.Release();
        }
    }

    private async Task DisposeP2pAsync()
    {
        await _p2pLifecycleGate.WaitAsync();
        try
        {
            await DisposeP2pCoreAsync();
        }
        finally
        {
            _p2pLifecycleGate.Release();
        }
    }

    private async Task DisposeP2pCoreAsync()
    {
        _isP2pReady = false;
        CreatePairingCommand.RaiseCanExecuteChanged();
        JoinPairingCommand.RaiseCanExecuteChanged();
        var transfers = _transfers;
        var session = _session;
        var runtime = _runtime;
        _transfers = null;
        _session = null;
        _runtime = null;
        if (transfers is not null)
        {
            transfers.IncomingTransferRequested -= OnIncomingTransferRequested;
            transfers.TransferChanged -= OnTransferChanged;
            transfers.BackgroundError -= OnTransferBackgroundError;
        }
        if (session is not null)
        {
            session.PairingRequested -= OnPairingRequested;
            session.PairingUpdated -= OnPairingUpdated;
            session.PeerPresenceChanged -= OnPeerPresenceChanged;
            session.ProfileChanged -= OnProfileChanged;
        }
        if (runtime is not null)
        {
            await runtime.DisposeAsync();
        }
        else
        {
            if (transfers is not null) await transfers.DisposeAsync();
            if (session is not null) await session.DisposeAsync();
        }
    }

    private async Task CreatePairingAsync()
    {
        if (_session is null) return;
        ClearMessages();
        try
        {
            var pairing = await _session.CreatePairingAsync();
            ActivePairingSummary = $"연결 코드 {pairing.Code} · 10분 안에 다른 PC에서 입력하세요.";
            StatusMessage = $"연결 코드 {pairing.Code}를 만들었습니다. 상대 PC의 연결을 기다립니다.";
        }
        catch (Exception exception)
        {
            ErrorMessage = FriendlyMessage(exception);
        }
    }

    private async Task JoinPairingAsync()
    {
        if (_session is null) return;
        ClearMessages();
        try
        {
            var pairing = await _session.JoinPairingAsync(PairingCodeInput);
            ActivePairingSummary = $"연결 코드 {pairing.Code} · 상대 PC의 승인을 기다립니다.";
            PairingCodeInput = string.Empty;
        }
        catch (Exception exception)
        {
            ErrorMessage = FriendlyMessage(exception);
        }
    }

    private async Task ApprovePairingAsync()
    {
        if (_session is null || SelectedPairing is null) return;
        await _session.ApprovePairingAsync(SelectedPairing.RequestId);
        SelectedPairing.Status = "승인 완료";
        SelectedPairing = null;
    }

    private async Task RejectPairingAsync()
    {
        if (_session is null || SelectedPairing is null) return;
        await _session.RejectPairingAsync(SelectedPairing.RequestId);
        SelectedPairing.Status = "거절됨";
        SelectedPairing = null;
    }

    private async Task AcceptTransferAsync(TransferItemViewModel? item)
    {
        if (_transfers is null || item is null) return;
        try
        {
            await _transfers.AcceptAsync(item.Id);
            IncomingTransfers.Remove(item);
            if (!ActiveTransfers.Contains(item)) ActiveTransfers.Insert(0, item);
        }
        catch (Exception exception)
        {
            ErrorMessage = FriendlyMessage(exception);
        }
    }

    private async Task RejectTransferAsync(TransferItemViewModel? item)
    {
        if (_transfers is null || item is null) return;
        await _transfers.RejectAsync(item.Id);
        IncomingTransfers.Remove(item);
    }

    private async Task CancelTransferAsync(TransferItemViewModel? item)
    {
        if (_transfers is null || item is null) return;
        await _transfers.CancelAsync(item.Id);
    }

    private async Task SaveSettingsAsync()
    {
        if (_profile is null) return;
        _profile = _profile with { ReceiveOnly = ReceiveOnly, SoundsEnabled = SoundsEnabled };
        await PersistProfileAsync();
        StatusMessage = ReceiveOnly
            ? "설정을 저장했습니다. 이 PC에서는 보내기가 차단되고 받기만 가능합니다."
            : "전송 권한과 알림음 설정을 저장했습니다.";
    }

    private async Task SelectThemeAsync(ThemeOptionViewModel? option)
    {
        if (_profile is null || option is null) return;
        var previousKey = ThemePalette.Get(_profile.ThemeKey).Key;
        var previousProfile = _profile;
        try
        {
            ClearMessages();
            ApplyTheme(option.Key);
            _profile = _profile with { ThemeKey = option.Key };
            await PersistProfileAsync();
            StatusMessage = $"테마 컬러를 {option.DisplayName}(으)로 변경했습니다.";
        }
        catch (Exception exception)
        {
            _profile = previousProfile;
            ApplyTheme(previousKey);
            ErrorMessage = $"테마를 저장하지 못했습니다. {FriendlyMessage(exception)}";
        }
    }

    public async Task SetCultureAsync(string? cultureName)
    {
        if (_profile is null) return;
        var normalized = LocalizationService.NormalizeCultureName(cultureName);
        _localization.SetCulture(normalized);
        _profile = _profile with { CultureName = normalized };
        await PersistProfileAsync();
        OnPropertyChanged(nameof(CultureName));
        OnPropertyChanged(nameof(IsKorean));
        OnPropertyChanged(nameof(IsEnglish));
        OnPropertyChanged(nameof(VersionDisplayText));
        StatusMessage = normalized == PortableProfileMigrator.KoreanCultureName
            ? "언어를 한국어로 변경했습니다."
            : "Language changed to English.";
    }

    private void ApplyCulture(string? cultureName)
    {
        _localization.SetCulture(cultureName);
        OnPropertyChanged(nameof(CultureName));
        OnPropertyChanged(nameof(IsKorean));
        OnPropertyChanged(nameof(IsEnglish));
        OnPropertyChanged(nameof(VersionDisplayText));
    }

    private void ApplyTheme(string? key)
    {
        var palette = ThemePalette.Get(key);
        foreach (var option in ThemeOptions)
        {
            option.IsSelected = string.Equals(option.Key, palette.Key, StringComparison.Ordinal);
        }
        if (System.Windows.Application.Current is { } application)
        {
            ThemeManager.Apply(application.Resources, palette);
        }
        OnPropertyChanged(nameof(SelectedThemeName));
    }

    private async Task RemoveSpaceRelationAsync(Guid peerDeviceId, Guid spaceId, string successMessage)
    {
        ClearMessages();
        if (_profile is null)
        {
            ErrorMessage = "잠금을 먼저 해제하세요.";
            return;
        }

        try
        {
            _profile = ConnectionSpaceProfiles.RemoveRelation(_profile, peerDeviceId, spaceId);
            await PersistProfileAsync();
            ApplyTrustedPeers(_profile);
            RaiseProfileProperties();
            StatusMessage = successMessage;
            if (_session is not null && _windowHandle != nint.Zero)
                await StartP2pAsync(_profile);
        }
        catch (Exception exception)
        {
            ErrorMessage = FriendlyMessage(exception);
        }
    }

    private async Task LockAsync()
    {
        await DisposeP2pAsync();
        await FlushProfilePersistenceAsync();
        _profile = null;
        _profilePersistence = null;
        _pin = null;
        IsUnlocked = false;
        Devices.Clear();
        Pairings.Clear();
        IncomingTransfers.Clear();
        OutgoingTransfers.Clear();
        ActiveTransfers.Clear();
        P2pStatus = "P2P: 잠김";
        StatusMessage = "장치를 잠갔습니다.";
    }

    private void OnPairingRequested(object? sender, PairingRequestedEventArgs args) => OnUi(() =>
    {
        var item = new PairingRequestViewModel(args);
        Pairings.Insert(0, item);
        SelectedPairing = item;
        ActivePairingSummary = $"{args.RemoteDisplayName} · 확인번호 {args.VerificationNumber}";
        StatusMessage = $"{args.SpaceName} 참여 요청입니다. 상대 PC 이름과 확인번호를 확인하세요.";
    });

    private void OnPairingUpdated(object? sender, PairingUpdatedEventArgs args) => OnUi(() =>
    {
        var item = Pairings.FirstOrDefault(pairing => pairing.RequestId == args.RequestId);
        if (item is not null) item.Status = PairingStatusText(args.State);
        if (!string.IsNullOrWhiteSpace(args.VerificationNumber))
            ActivePairingSummary = $"확인번호 {args.VerificationNumber} · {PairingStatusText(args.State)}";
        if (!string.IsNullOrWhiteSpace(args.ErrorMessage)) ErrorMessage = args.ErrorMessage;
    });

    private void OnPeerPresenceChanged(object? sender, PeerPresenceChangedEventArgs args) => OnUi(() =>
    {
        var device = Devices.FirstOrDefault(item => item.Id == args.Peer.DeviceId);
        device?.ApplyPresence(args.State, args.ErrorMessage);
        if (args.State == PeerPresenceState.DirectConnectionFailed)
        {
            var message = $"{args.Peer.DisplayName}: {args.ErrorMessage}";
            ErrorMessage = message;
            _peerConnectionErrorDeviceId = args.Peer.DeviceId;
            _peerConnectionErrorMessage = message;
        }
        else if (args.State == PeerPresenceState.Online &&
                 _peerConnectionErrorDeviceId == args.Peer.DeviceId &&
                 string.Equals(ErrorMessage, _peerConnectionErrorMessage, StringComparison.Ordinal))
        {
            ErrorMessage = string.Empty;
        }
    });

    private void OnProfileChanged(object? sender, ProfileChangedEventArgs args) => OnUi(() =>
    {
        var existingPeerIds = _profile?.TrustedPeers?.Keys.ToHashSet() ?? [];
        var newlyTrustedPeer = args.Profile.TrustedPeers?.Values.FirstOrDefault(peer =>
            !existingPeerIds.Contains(peer.DeviceId));
        _profile = args.Profile;
        ApplyTrustedPeers(args.Profile);
        RaiseProfileProperties();
        if (newlyTrustedPeer is not null)
        {
            ActivePairingSummary = $"{newlyTrustedPeer.DisplayName} · 연결 완료";
            StatusMessage = $"{newlyTrustedPeer.DisplayName}을 신뢰 장치로 등록했습니다.";
        }
        _ = PersistProfileSafelyAsync();
    });

    private void OnIncomingTransferRequested(object? sender, IncomingTransferRequestedEventArgs args) => OnUi(() =>
    {
        if (IncomingTransfers.Any(item => item.Id == args.Offer.TransferId)) return;
        IncomingTransfers.Insert(0, TransferItemViewModel.FromIncoming(args.Offer, args.Peer));
        _notifications?.Show(
            "새 파일 전송 요청",
            $"{args.Peer.DisplayName}에서 {args.Offer.Manifest.PayloadName}을 보내려고 합니다.",
            BridgeNotificationKind.Request);
        StatusMessage = "자동 다운로드하지 않았습니다. 받기 또는 거절을 선택하세요.";
    });

    private void OnTransferChanged(object? sender, P2pTransferChangedEventArgs args) => OnUi(() =>
    {
        var item = FindTransfer(args.TransferId);
        item?.Apply(args);
        if (item is not null && args.Status == P2pTransferStatus.Accepted && !ActiveTransfers.Contains(item))
            ActiveTransfers.Insert(0, item);
        if (args.Status == P2pTransferStatus.Accepted && args.Direction == "Send")
            _notifications?.Show("상대방이 파일을 수락했습니다.", $"{args.Peer.DisplayName}에서 받기를 시작합니다.", BridgeNotificationKind.Accepted);
        if (args.Status == P2pTransferStatus.Completed)
            _notifications?.Show("파일 전송 완료", $"{args.Peer.DisplayName}과의 파일 전송이 완료됐습니다.", BridgeNotificationKind.Completed);
        if (args.Status == P2pTransferStatus.Failed)
            _notifications?.Show("파일 전송 실패", args.ErrorMessage ?? "파일 전송에 실패했습니다.", BridgeNotificationKind.Error);
        if (args.Status is P2pTransferStatus.Completed or P2pTransferStatus.Rejected or P2pTransferStatus.Cancelled or P2pTransferStatus.Failed)
        {
            if (item is not null) ActiveTransfers.Remove(item);
            _ = LoadHistorySafelyAsync();
        }
    });

    private void OnTransferBackgroundError(object? sender, P2pBackgroundErrorEventArgs args) =>
        OnUi(() => ErrorMessage = args.Message);

    private TransferItemViewModel? FindTransfer(Guid id) =>
        IncomingTransfers.Concat(OutgoingTransfers).Concat(ActiveTransfers).FirstOrDefault(item => item.Id == id);

    private void ApplyTrustedPeers(PortableProfile profile)
    {
        var old = Devices.ToDictionary(device => device.Id);
        Devices.Clear();
        foreach (var peer in profile.TrustedPeers?.Values ?? [])
        {
            var item = new DeviceSelectionViewModel(peer);
            if (old.TryGetValue(peer.DeviceId, out var existing))
                item.ApplyPresence(existing.Presence, existing.ErrorMessage);
            Devices.Add(item);
        }
    }

    private void OnDevicesChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        foreach (var removed in _trackedDevices.Where(device => !Devices.Contains(device)).ToArray())
        {
            removed.PropertyChanged -= OnDevicePropertyChanged;
            _trackedDevices.Remove(removed);
        }

        foreach (var device in Devices.Where(device => !_trackedDevices.Contains(device)))
        {
            device.PropertyChanged += OnDevicePropertyChanged;
            _trackedDevices.Add(device);
        }

        RaiseDestinationSelectionProperties();
    }

    private void OnDevicePropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(DeviceSelectionViewModel.IsSelected))
        {
            RaiseDestinationSelectionProperties();
            return;
        }

        if (args.PropertyName is nameof(DeviceSelectionViewModel.SelectedRelation) or
            nameof(DeviceSelectionViewModel.IsOnline) or
            nameof(DeviceSelectionViewModel.CanSelect))
        {
            RaiseDestinationSelectionProperties();
        }
    }

    private Task SelectAllDestinationsAsync()
    {
        foreach (var device in Devices.Where(device => device.CanSelect))
        {
            device.IsSelected = true;
        }
        return Task.CompletedTask;
    }

    private Task ClearDestinationSelectionAsync()
    {
        foreach (var device in Devices.Where(device => device.IsSelected))
        {
            device.IsSelected = false;
        }
        return Task.CompletedTask;
    }

    private void RaiseDestinationSelectionProperties()
    {
        OnPropertyChanged(nameof(SelectedDestinationCount));
        OnPropertyChanged(nameof(SelectedDestinationSummary));
        OnPropertyChanged(nameof(CanSelectAnyDestination));
        OnPropertyChanged(nameof(CanClearDestinationSelection));
        SelectAllDestinationsCommand.RaiseCanExecuteChanged();
        ClearDestinationSelectionCommand.RaiseCanExecuteChanged();
    }

    private async Task LoadHistoryAsync()
    {
        if (_profile is null) return;
        var entries = await _historyRepository.LoadAsync();
        History.Clear();
        foreach (var entry in entries.OrderByDescending(item => item.StartedAtUtc))
        {
            var peer = _profile.TrustedPeers?.GetValueOrDefault(entry.PeerDeviceId)
                ?? new TrustedPeerProfile(entry.PeerDeviceId, entry.PeerDisplayName, "기록된 PC", "", "");
            History.Add(TransferItemViewModel.FromHistory(entry, peer));
        }
    }

    private async Task LoadHistorySafelyAsync()
    {
        try { await LoadHistoryAsync(); }
        catch (Exception exception) { ErrorMessage = FriendlyMessage(exception); }
    }

    private async Task PersistProfileSafelyAsync()
    {
        try { await PersistProfileAsync(); }
        catch (Exception exception) { ErrorMessage = FriendlyMessage(exception); }
    }

    private Task PersistProfileAsync()
    {
        if (_profile is null || _profilePersistence is null)
            throw new InvalidOperationException("잠금 해제된 프로필이 없습니다.");
        return _profilePersistence.EnqueueAsync(_profile);
    }

    private ProfilePersistenceQueue CreateProfilePersistenceQueue(string pin) =>
        new((profile, ct) => PortableVault.CreateProtectedAsync(
            _paths.VaultFile,
            pin,
            profile,
            _vaultPepperProvider,
            ct));

    private Task FlushProfilePersistenceAsync() =>
        _profilePersistence?.FlushAsync() ?? Task.CompletedTask;

    private void OpenDownloadFolder()
    {
        Directory.CreateDirectory(_paths.DownloadDirectory);
        Process.Start(new ProcessStartInfo("explorer.exe", _paths.DownloadDirectory) { UseShellExecute = true });
    }

    private void RaiseCommandStates()
    {
        RefreshCommand.RaiseCanExecuteChanged();
        CreateOwnedSpaceCommand.RaiseCanExecuteChanged();
        CreatePairingCommand.RaiseCanExecuteChanged();
        JoinPairingCommand.RaiseCanExecuteChanged();
        SaveSettingsCommand.RaiseCanExecuteChanged();
        SelectThemeCommand.RaiseCanExecuteChanged();
        SelectLanguageCommand.RaiseCanExecuteChanged();
        LockCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(CanSendFiles));
        OnPropertyChanged(nameof(CanCreateOwnedSpace));
        OnPropertyChanged(nameof(CanCreatePairingRequest));
        OnPropertyChanged(nameof(CanJoinPairing));
        OnPropertyChanged(nameof(HasSelectedPairing));
    }

    private void RaiseProfileProperties()
    {
        OnPropertyChanged(nameof(DeviceDisplayName));
        OnPropertyChanged(nameof(OwnedSpaceName));
        OnPropertyChanged(nameof(OwnedSpaceSummary));
        OnPropertyChanged(nameof(HasOwnedSpace));
        OnPropertyChanged(nameof(CanCreatePairing));
        OnPropertyChanged(nameof(CanCreateOwnedSpace));
        OnPropertyChanged(nameof(CanCreatePairingRequest));
        ApplyConnectionSpaces();
        CreateOwnedSpaceCommand.RaiseCanExecuteChanged();
        CreatePairingCommand.RaiseCanExecuteChanged();
    }

    private void ApplyConnectionSpaces()
    {
        JoinedSpaces.Clear();
        foreach (var space in (_profile?.JoinedSpaces?.Values ?? []).OrderBy(item => item.Name))
            JoinedSpaces.Add(new ConnectionSpaceViewModel(space, isOwned: false));

        OwnedSpaceGuests.Clear();
        var ownedSpaceId = _profile?.OwnedSpace?.SpaceId;
        if (ownedSpaceId is null) return;
        foreach (var peer in (_profile?.TrustedPeers?.Values ?? []).OrderBy(item => item.DisplayName))
        {
            var relation = peer.SpaceRelations?.FirstOrDefault(item => item.SpaceId == ownedSpaceId.Value);
            if (relation is not null)
                OwnedSpaceGuests.Add(new ConnectionSpaceMemberViewModel(peer, relation));
        }
    }

    private void ClearMessages() => ErrorMessage = string.Empty;

    private void ReportCommandError(Exception exception) =>
        ErrorMessage = FriendlyMessage(exception);

    private static bool IsEightDigitPin(string pin) =>
        pin?.Length == 8 && pin.All(char.IsDigit);

    private static string PairingStatusText(PairingState state) => state switch
    {
        PairingState.CodeReady => "코드 입력 대기",
        PairingState.Connecting => "연결 중",
        PairingState.WaitingForApproval => "승인 대기",
        PairingState.WaitingForRemoteApproval => "상대 승인 대기",
        PairingState.Approved => "연결 완료",
        PairingState.Rejected => "거절됨",
        _ => "연결 실패"
    };

    private static string FriendlyMessage(Exception exception) => exception switch
    {
        FileNotFoundException => exception.Message,
        IOException => exception.Message,
        UnauthorizedAccessException => "파일 또는 폴더에 접근할 권한이 없습니다. 저장 경로와 파일 사용 상태를 확인하세요.",
        InvalidDataException => exception.Message,
        InvalidOperationException => exception.Message,
        ArgumentException => exception.Message,
        _ => "작업을 완료하지 못했습니다. P2P 연결 상태를 확인하고 다시 시도하세요."
    };

    private static void OnUi(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess()) action();
        else dispatcher.BeginInvoke(action);
    }

    private static (PortablePaths Paths, string HostKey) CreateRuntimeContext()
    {
        var hostKey = new WindowsHostKeyProvider().GetCurrentHostKey();
        return (RuntimePathProvider.Create(hostKey), hostKey);
    }
}
