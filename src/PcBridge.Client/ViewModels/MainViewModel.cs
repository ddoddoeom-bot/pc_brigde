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
    private string _statusMessage = string.Empty;
    private string _errorMessage = string.Empty;
    private Guid? _peerConnectionErrorDeviceId;
    private string? _peerConnectionErrorMessage;
    private string _pairingCodeInput = string.Empty;
    private string _ownedSpaceNameInput = $"{Environment.MachineName} 연결 공간";
    private string _activePairingSummary = string.Empty;
    private string _p2pStatus = string.Empty;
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
        Preparation = new PayloadPreparationViewModel(_localization);
        ThemeOptions = ThemePalette.All.Select(palette => new ThemeOptionViewModel(palette, _localization)).ToArray();
        _p2pStatus = _localization["P2pLocked"];
        _activePairingSummary = _localization["ConnectPcHint"];
        if (!string.Equals(_paths.HostKey, _hostKey, StringComparison.Ordinal))
            throw new ArgumentException(_localization["HostPathMismatch"], nameof(paths));
        _historyRepository = new LocalHistoryRepository(_paths.HistoryFile);
        _payloadPreparer = new PayloadPreparer(_paths);
        _vaultPepperProvider = new WindowsVaultPepperProvider();
        var legacyState = LegacyProfileClaimService.GetState(_paths, _hostKey);
        _needsLegacyMigration = !File.Exists(_paths.VaultFile) &&
            legacyState == LegacyProfileState.Claimable;
        _hasVault = File.Exists(_paths.VaultFile) || _needsLegacyMigration;
        _statusMessage = _needsLegacyMigration
            ? _localization["ImportExistingDevice"]
            : _hasVault
                ? _localization["OpenDeviceWithPin"]
                : _localization["RegisterFirst"];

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
    public PayloadPreparationViewModel Preparation { get; }
    public IReadOnlyList<ThemeOptionViewModel> ThemeOptions { get; }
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
    public bool IsP2pReady => _isP2pReady;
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
        ? _localization["NoOwnedSpace"]
        : _localization.Format("OwnedSpaceSummaryFormat", _profile.OwnedSpace.Name);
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
    public string LogsPath => _paths.LogsDirectory;
    public string SelectedThemeName => ThemeOptions.FirstOrDefault(option => option.IsSelected)?.DisplayName
        ?? ThemePalette.Default.DisplayName;
    public int SelectedDestinationCount => Devices.Count(device => device.IsSelected && device.CanSelect);
    public string SelectedDestinationCountText => _localization.Format("RecipientCountFormat", SelectedDestinationCount);
    public bool CanSelectAnyDestination => Devices.Any(device => device.CanSelect && !device.IsSelected);
    public bool CanClearDestinationSelection => Devices.Any(device => device.IsSelected);
    public string SelectedDestinationSummary
    {
        get
        {
            var selected = Devices.Where(device => device.IsSelected && device.CanSelect).ToArray();
            return selected.Length switch
            {
                0 => _localization["SelectRecipientsSummary"],
                1 => $"{selected[0].DisplayName} · {selected[0].SelectedRelation!.SpaceName}",
                _ => _localization.Format("MultipleRecipientsSummaryFormat", selected[0].DisplayName, selected.Length - 1)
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
                P2pStatus = _localization["P2pError"];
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
            ErrorMessage = _localization["PcNameRequired"];
            return;
        }
        if (!IsEightDigitPin(pin))
        {
            ErrorMessage = _localization["PinMustBeEightDigits"];
            return;
        }
        if (pin != pinConfirmation)
        {
            ErrorMessage = _localization["PinConfirmationMismatch"];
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
            ErrorMessage = _localization["PinMustBeEightDigits"];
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
                    _localization["DifferentPcSettings"]);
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
            P2pStatus = _localization["P2pError"];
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
            ErrorMessage = _localization["UnlockRequired"];
            return;
        }

        try
        {
            var previousProfile = _profile;
            _profile = ConnectionSpaceProfiles.CreateOwnedSpace(previousProfile, name);
            await PersistProfileAsync();
            if (_isP2pReady) _session?.ApplyOwnedSpace(_profile.OwnedSpace!);
            RaiseProfileProperties();
            StatusMessage = _localization.Format("OwnedSpaceCreatedFormat", _profile.OwnedSpace!.Name);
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
            ErrorMessage = _localization["P2pEngineNotReady"];
            return;
        }
        if (ReceiveOnly)
        {
            ErrorMessage = _localization["ReceiveOnlySendBlocked"];
            return;
        }
        var recipients = Devices.Where(device => device.IsSelected && device.IsOnline).ToArray();
        if (recipients.Length == 0)
        {
            ErrorMessage = _localization["SelectOnlineRecipient"];
            return;
        }

        IsBusy = true;
        try
        {
            StatusMessage = _localization["PreparingTransfer"];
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
                        ?? throw new InvalidOperationException(_localization["RecipientRelationMissing"]);
                    var handle = await _transfers.OfferAsync(recipients[index].Peer, relation, payload);
                    var item = new TransferItemViewModel(
                        handle.TransferId,
                        payload.Manifest,
                        recipients[index].Peer,
                        false,
                        DateTimeOffset.UtcNow,
                        _localization["RemoteAcceptancePending"],
                        relation.SpaceName,
                        P2pTransferStatus.WaitingForAcceptance,
                        localization: _localization);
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
                ErrorMessage = _localization.Format("SendRequestsFailedFormat", string.Join(" / ", failedRecipients));
            }
            else
            {
                StatusMessage = failedRecipients.Count == 0
                    ? _localization.Format("SendRequestsSentFormat", offeredCount)
                    : _localization.Format("SendRequestsPartialFormat", offeredCount, failedRecipients.Count);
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
            StatusMessage = _localization["HistoryDeleted"];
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
        StatusMessage = _localization["PeersRefreshed"];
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
            StatusMessage = _localization["ResetCompleted"];
        }
        catch (Exception exception)
        {
            HasVault = File.Exists(_paths.VaultFile);
            ErrorMessage = FriendlyMessage(exception);
            StatusMessage = _localization["ResetFailed"];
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
            StatusMessage = _localization["WindowInitializing"];
            return;
        }

        await _p2pLifecycleGate.WaitAsync();
        try
        {
            await DisposeP2pCoreAsync();
            ObjectDisposedException.ThrowIf(_disposed, this);
            _isP2pReady = false;
            OnPropertyChanged(nameof(IsP2pReady));
            RaiseCommandStates();
            Devices.Clear();
            foreach (var peer in profile.TrustedPeers?.Values ?? [])
            {
                Devices.Add(new DeviceSelectionViewModel(peer, _localization));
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

                P2pStatus = _localization["P2pConnecting"];
                StatusMessage = _localization["RegisteringSignalService"];
                await _session.StartAsync(profile, _windowHandle);
                if (_profile?.OwnedSpace is not null)
                    _session.ApplyOwnedSpace(_profile.OwnedSpace);
                await LoadHistoryAsync();
                _isP2pReady = true;
                OnPropertyChanged(nameof(IsP2pReady));
                RaiseCommandStates();
                P2pStatus = _localization["P2pConnected"];
                StatusMessage = _localization.Format("ReadyForTransferFormat", profile.DisplayName);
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
        OnPropertyChanged(nameof(IsP2pReady));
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
            ActivePairingSummary = _localization.Format("ConnectionCodeReadyFormat", pairing.Code);
            StatusMessage = _localization.Format("ConnectionCodeCreatedFormat", pairing.Code);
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
            ActivePairingSummary = _localization.Format("ConnectionCodeApprovalFormat", pairing.Code);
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
        SelectedPairing.Status = _localization["ApprovalCompleted"];
        SelectedPairing = null;
    }

    private async Task RejectPairingAsync()
    {
        if (_session is null || SelectedPairing is null) return;
        await _session.RejectPairingAsync(SelectedPairing.RequestId);
        SelectedPairing.Status = _localization["Rejected"];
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
            ? _localization["ReceiveOnlySettingsSaved"]
            : _localization["SettingsSaved"];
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
            StatusMessage = _localization.Format("ThemeChangedFormat", option.DisplayName);
        }
        catch (Exception exception)
        {
            _profile = previousProfile;
            ApplyTheme(previousKey);
            ErrorMessage = _localization.Format("ThemeSaveFailedFormat", FriendlyMessage(exception));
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
        RefreshLocalizedChildren();
        StatusMessage = normalized == PortableProfileMigrator.KoreanCultureName
            ? _localization["LanguageChangedKorean"]
            : _localization["LanguageChangedEnglish"];
    }

    private void ApplyCulture(string? cultureName)
    {
        _localization.SetCulture(cultureName);
        OnPropertyChanged(nameof(CultureName));
        OnPropertyChanged(nameof(IsKorean));
        OnPropertyChanged(nameof(IsEnglish));
        OnPropertyChanged(nameof(VersionDisplayText));
        RefreshLocalizedChildren();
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
            ErrorMessage = _localization["UnlockRequired"];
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
        P2pStatus = _localization["P2pLocked"];
        StatusMessage = _localization["DeviceLocked"];
    }

    private void OnPairingRequested(object? sender, PairingRequestedEventArgs args) => OnUi(() =>
    {
        var item = new PairingRequestViewModel(args, _localization);
        Pairings.Insert(0, item);
        SelectedPairing = item;
        ActivePairingSummary = _localization.Format("IncomingPairingSummaryFormat", args.RemoteDisplayName, args.VerificationNumber);
        StatusMessage = _localization.Format("IncomingPairingStatusFormat", args.SpaceName);
    });

    private void OnPairingUpdated(object? sender, PairingUpdatedEventArgs args) => OnUi(() =>
    {
        var item = Pairings.FirstOrDefault(pairing => pairing.RequestId == args.RequestId);
        if (item is not null) item.Status = PairingStatusText(args.State);
        if (!string.IsNullOrWhiteSpace(args.VerificationNumber))
            ActivePairingSummary = _localization.Format("VerificationSummaryFormat", args.VerificationNumber, PairingStatusText(args.State));
        if (!string.IsNullOrWhiteSpace(args.ErrorMessage)) ErrorMessage = FriendlyText(args.ErrorMessage);
    });

    private void OnPeerPresenceChanged(object? sender, PeerPresenceChangedEventArgs args) => OnUi(() =>
    {
        var device = Devices.FirstOrDefault(item => item.Id == args.Peer.DeviceId);
        device?.ApplyPresence(args.State, args.ErrorMessage);
        if (args.State == PeerPresenceState.DirectConnectionFailed)
        {
            var message = $"{args.Peer.DisplayName}: {FriendlyText(args.ErrorMessage)}";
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
            ActivePairingSummary = _localization.Format("PeerConnectedSummaryFormat", newlyTrustedPeer.DisplayName);
            StatusMessage = _localization.Format("PeerTrustedFormat", newlyTrustedPeer.DisplayName);
        }
        _ = PersistProfileSafelyAsync();
    });

    private void OnIncomingTransferRequested(object? sender, IncomingTransferRequestedEventArgs args) => OnUi(() =>
    {
        if (IncomingTransfers.Any(item => item.Id == args.Offer.TransferId)) return;
        IncomingTransfers.Insert(0, TransferItemViewModel.FromIncoming(args.Offer, args.Peer, _localization));
        _notifications?.Show(
            _localization["NewTransferRequestTitle"],
            _localization.Format("NewTransferRequestBodyFormat", args.Peer.DisplayName, args.Offer.Manifest.PayloadName),
            BridgeNotificationKind.Request);
        StatusMessage = _localization["NoAutoDownloadStatus"];
    });

    private void OnTransferChanged(object? sender, P2pTransferChangedEventArgs args) => OnUi(() =>
    {
        var item = FindTransfer(args.TransferId);
        item?.Apply(args);
        if (item is not null && args.Status == P2pTransferStatus.Accepted && !ActiveTransfers.Contains(item))
            ActiveTransfers.Insert(0, item);
        if (args.Status == P2pTransferStatus.Accepted && args.Direction == "Send")
            _notifications?.Show(_localization["RemoteAcceptedTitle"], _localization.Format("RemoteAcceptedBodyFormat", args.Peer.DisplayName), BridgeNotificationKind.Accepted);
        if (args.Status == P2pTransferStatus.Completed)
            _notifications?.Show(_localization["TransferCompleted"], _localization.Format("TransferCompletedBodyFormat", args.Peer.DisplayName), BridgeNotificationKind.Completed);
        if (args.Status == P2pTransferStatus.Failed)
            _notifications?.Show(_localization["TransferFailed"], args.ErrorMessage ?? _localization["TransferFailedDefault"], BridgeNotificationKind.Error);
        if (args.Status is P2pTransferStatus.Completed or P2pTransferStatus.Rejected or P2pTransferStatus.Cancelled or P2pTransferStatus.Failed)
        {
            if (item is not null) ActiveTransfers.Remove(item);
            _ = LoadHistorySafelyAsync();
        }
    });

    private void OnTransferBackgroundError(object? sender, P2pBackgroundErrorEventArgs args) =>
        OnUi(() => ErrorMessage = FriendlyText(args.Message));

    private TransferItemViewModel? FindTransfer(Guid id) =>
        IncomingTransfers.Concat(OutgoingTransfers).Concat(ActiveTransfers).FirstOrDefault(item => item.Id == id);

    private void ApplyTrustedPeers(PortableProfile profile)
    {
        var old = Devices.ToDictionary(device => device.Id);
        Devices.Clear();
        foreach (var peer in profile.TrustedPeers?.Values ?? [])
        {
            var item = new DeviceSelectionViewModel(peer, _localization);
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
        OnPropertyChanged(nameof(SelectedDestinationCountText));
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
                ?? new TrustedPeerProfile(entry.PeerDeviceId, entry.PeerDisplayName, _localization["RecordedPc"], "", "");
            History.Add(TransferItemViewModel.FromHistory(entry, peer, _localization));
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
            throw new InvalidOperationException(_localization["UnlockedProfileMissing"]);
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

    private void RefreshLocalizedChildren()
    {
        foreach (var device in Devices) device.RefreshLocalization();
        foreach (var option in ThemeOptions) option.RefreshLocalization();
        foreach (var space in JoinedSpaces) space.RefreshLocalization();
        foreach (var transfer in IncomingTransfers
                     .Concat(OutgoingTransfers)
                     .Concat(ActiveTransfers)
                     .Concat(History)
                     .Distinct())
            transfer.RefreshLocalization();
        Preparation.RefreshLocalization();
        OnPropertyChanged(nameof(OwnedSpaceSummary));
        OnPropertyChanged(nameof(SelectedDestinationSummary));
        OnPropertyChanged(nameof(SelectedDestinationCountText));
    }

    private void OpenDownloadFolder()
    {
        Directory.CreateDirectory(_paths.DownloadDirectory);
        Process.Start(new ProcessStartInfo(_paths.DownloadDirectory) { UseShellExecute = true });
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
            JoinedSpaces.Add(new ConnectionSpaceViewModel(space, isOwned: false, _localization));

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

    private string PairingStatusText(PairingState state) => state switch
    {
        PairingState.CodeReady => _localization["PairingCodeReady"],
        PairingState.Connecting => _localization["PairingConnecting"],
        PairingState.WaitingForApproval => _localization["PairingApprovalPending"],
        PairingState.WaitingForRemoteApproval => _localization["PairingRemoteApprovalPending"],
        PairingState.Approved => _localization["PairingConnected"],
        PairingState.Rejected => _localization["Rejected"],
        _ => _localization["PairingFailed"]
    };

    private string FriendlyMessage(Exception exception) => exception switch
    {
        FileNotFoundException => FriendlyText(exception.Message),
        IOException => FriendlyText(exception.Message),
        UnauthorizedAccessException => _localization["UnauthorizedFileAccess"],
        InvalidDataException => FriendlyText(exception.Message),
        InvalidOperationException => FriendlyText(exception.Message),
        ArgumentException => FriendlyText(exception.Message),
        _ => _localization["GenericOperationFailed"]
    };

    private string FriendlyText(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return _localization["GenericOperationFailed"];
        if (IsEnglish && message.Any(character => character is >= '\uac00' and <= '\ud7a3'))
            return _localization["GenericOperationFailed"];
        return message;
    }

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
