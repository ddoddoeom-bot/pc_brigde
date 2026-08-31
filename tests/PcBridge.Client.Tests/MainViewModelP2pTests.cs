using PcBridge.Client.P2p;
using PcBridge.Client.Services;
using PcBridge.Client.ViewModels;
using PcBridge.Client.Localization;
using PcBridge.Core.Contracts;
using PcBridge.Core.P2p;
using PcBridge.Core.Portable;
using PcBridge.Core.Security;
using System.Reflection;

namespace PcBridge.Client.Tests;

public sealed class MainViewModelP2pTests : IDisposable
{
    [Fact]
    public async Task Selected_language_is_persisted_and_restored_with_the_profile()
    {
        var hostKey = "0123456789abcdef01234567";
        var paths = PortablePaths.CreateForHost(_root, hostKey);
        var firstLocalization = new LocalizationService("ko-KR");
        using (var viewModel = new MainViewModel(paths, hostKey, firstLocalization))
        {
            await viewModel.CreateProfileAsync("언어 PC", "12345678", "12345678");

            await viewModel.SetCultureAsync("en-US");

            Assert.Equal("en-US", viewModel.CultureName);
        }

        var restoredLocalization = new LocalizationService("ko-KR");
        using var restored = new MainViewModel(paths, hostKey, restoredLocalization);
        await restored.UnlockAsync("12345678");

        Assert.Equal("en-US", restored.CultureName);
        Assert.Equal("en-US", restoredLocalization.CultureName);
    }

    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "pcbridge-viewmodel-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Receive_only_disables_sending_without_disabling_the_receive_model()
    {
        using var viewModel = CreateViewModel();
        viewModel.ReceiveOnly = true;
        var peer = Peer();
        var offer = new TransferOffer(
            Guid.NewGuid(),
            peer.DeviceId,
            peer.DisplayName,
            peer.HostName,
            new TransferManifestDto("자료.txt", 10, new string('A', 64), []),
            DateTimeOffset.UtcNow);
        var incoming = TransferItemViewModel.FromIncoming(offer, peer);

        Assert.False(viewModel.CanSendFiles);
        Assert.True(incoming.CanAccept);
        Assert.True(incoming.CanReject);
    }

    [Fact]
    public void Incoming_waiting_event_keeps_receive_decision_available()
    {
        using var viewModel = CreateViewModel();
        var peer = Peer();
        var transferId = Guid.NewGuid();
        var offer = new TransferOffer(
            transferId,
            peer.DeviceId,
            peer.DisplayName,
            peer.HostName,
            new TransferManifestDto("사진.jpg", 10, new string('A', 64), []),
            DateTimeOffset.UtcNow);
        var incoming = TransferItemViewModel.FromIncoming(offer, peer);

        incoming.Apply(new P2pTransferChangedEventArgs(
            transferId,
            peer,
            "Receive",
            P2pTransferStatus.WaitingForAcceptance));

        Assert.Equal("받기 승인 대기", incoming.StatusText);
        Assert.True(incoming.CanAccept);
        Assert.True(incoming.CanReject);
        Assert.True(viewModel.AcceptTransferCommand.CanExecute(incoming));
        Assert.True(viewModel.RejectTransferCommand.CanExecute(incoming));
    }

    [Fact]
    public void Pairing_code_input_keeps_only_eight_digits()
    {
        using var viewModel = CreateViewModel();

        viewModel.PairingCodeInput = "12-ab34 567890";

        Assert.Equal("12345678", viewModel.PairingCodeInput);
    }

    [Fact]
    public void Mutable_inputs_publish_explicit_button_availability_changes()
    {
        using var viewModel = CreateViewModel();
        var changed = new List<string>();
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is not null) changed.Add(args.PropertyName);
        };

        viewModel.PairingCodeInput = "12345678";
        viewModel.OwnedSpaceNameInput = string.Empty;
        viewModel.SelectedPairing = new PairingRequestViewModel(new PairingRequestedEventArgs(
            Guid.NewGuid(), "connection", Guid.NewGuid(), "상대 PC", "REMOTE-PC",
            Guid.NewGuid(), "연결 공간", "1234", DateTimeOffset.UtcNow.AddMinutes(10)));

        Assert.Contains("CanJoinPairing", changed);
        Assert.Contains("CanCreateOwnedSpace", changed);
        Assert.Contains("HasSelectedPairing", changed);
    }

    [Fact]
    public void Device_card_exposes_only_online_or_offline_presence()
    {
        var device = new DeviceSelectionViewModel(Peer());
        device.IsSelected = true;
        Assert.False(device.IsSelected);
        Assert.Equal("오프라인", device.PresenceText);

        device.ApplyPresence(PeerPresenceState.Online, null);
        device.IsSelected = true;

        Assert.True(device.IsSelected);
        Assert.Equal("온라인", device.PresenceText);

        device.ApplyPresence(PeerPresenceState.DirectConnectionFailed, "연결할 수 없습니다.");

        Assert.False(device.IsSelected);
        Assert.Equal("오프라인", device.PresenceText);
    }

    [Fact]
    public async Task Online_presence_clears_only_its_matching_current_connection_error()
    {
        using var viewModel = CreateViewModel();
        var academyPeer = Peer();
        var laptopPeer = Peer() with
        {
            DeviceId = Guid.NewGuid(),
            DisplayName = "노트북",
            HostName = "LAPTOP-PC"
        };
        viewModel.Devices.Add(new DeviceSelectionViewModel(academyPeer));
        viewModel.Devices.Add(new DeviceSelectionViewModel(laptopPeer));

        DeliverPresence(viewModel, academyPeer, PeerPresenceState.DirectConnectionFailed, "첫 연결 실패");
        DeliverPresence(viewModel, laptopPeer, PeerPresenceState.DirectConnectionFailed, "두 번째 연결 실패");
        DeliverPresence(viewModel, academyPeer, PeerPresenceState.Online);

        Assert.Equal("노트북: 두 번째 연결 실패", viewModel.ErrorMessage);

        DeliverPresence(viewModel, laptopPeer, PeerPresenceState.Online);

        Assert.Empty(viewModel.ErrorMessage);

        DeliverPresence(viewModel, laptopPeer, PeerPresenceState.DirectConnectionFailed, "다시 연결 실패");
        await viewModel.CreateProfileAsync("학원 PC", "123", "123");
        DeliverPresence(viewModel, laptopPeer, PeerPresenceState.Online);

        Assert.Equal("PIN은 숫자 8자리로 입력하세요.", viewModel.ErrorMessage);
    }

    [Fact]
    public void One_selectable_device_waits_for_explicit_user_selection()
    {
        using var viewModel = CreateViewModel();
        var only = new DeviceSelectionViewModel(Peer());
        only.ApplyPresence(PeerPresenceState.Online, null);

        viewModel.Devices.Add(only);

        Assert.False(only.IsSelected);
        Assert.Equal(0, viewModel.SelectedDestinationCount);
    }

    [Fact]
    public void Multiple_selectable_devices_are_not_chosen_without_user_intent()
    {
        using var viewModel = CreateViewModel();
        var academy = new DeviceSelectionViewModel(Peer());
        var wife = new DeviceSelectionViewModel(Peer() with
        {
            DeviceId = Guid.NewGuid(),
            DisplayName = "와이프 PC",
            HostName = "WIFE-PC"
        });
        academy.ApplyPresence(PeerPresenceState.Online, null);
        wife.ApplyPresence(PeerPresenceState.Online, null);

        viewModel.Devices.Add(academy);
        viewModel.Devices.Add(wife);

        Assert.DoesNotContain(viewModel.Devices, device => device.IsSelected);
    }

    [Fact]
    public async Task Select_all_and_clear_selection_only_affect_selectable_devices()
    {
        using var viewModel = CreateViewModel();
        var academy = new DeviceSelectionViewModel(Peer());
        var wife = new DeviceSelectionViewModel(Peer() with
        {
            DeviceId = Guid.NewGuid(),
            DisplayName = "와이프 PC",
            HostName = "WIFE-PC"
        });
        var offline = new DeviceSelectionViewModel(Peer() with
        {
            DeviceId = Guid.NewGuid(),
            DisplayName = "꺼진 PC",
            HostName = "OFFLINE-PC"
        });
        academy.ApplyPresence(PeerPresenceState.Online, null);
        wife.ApplyPresence(PeerPresenceState.Online, null);
        viewModel.Devices.Add(academy);
        viewModel.Devices.Add(wife);
        viewModel.Devices.Add(offline);

        Assert.True(viewModel.CanSelectAnyDestination);
        Assert.False(viewModel.CanClearDestinationSelection);
        await viewModel.SelectAllDestinationsCommand.ExecuteAsync(null);

        Assert.True(academy.IsSelected);
        Assert.True(wife.IsSelected);
        Assert.False(offline.IsSelected);
        Assert.False(viewModel.CanSelectAnyDestination);
        Assert.True(viewModel.CanClearDestinationSelection);

        await viewModel.ClearDestinationSelectionCommand.ExecuteAsync(null);

        Assert.DoesNotContain(viewModel.Devices, device => device.IsSelected);
        Assert.True(viewModel.CanSelectAnyDestination);
        Assert.False(viewModel.CanClearDestinationSelection);
    }

    [Fact]
    public void Device_card_exposes_the_remote_host_space_without_turning_guest_into_a_permission()
    {
        var peer = Peer();
        var space = new ConnectionSpaceRelation(
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            "노트북 연결 공간",
            peer.DeviceId);
        var device = new DeviceSelectionViewModel(peer with { SpaceRelations = [space] });

        Assert.Equal(space, device.SelectedRelation);
        Assert.Equal("노트북 연결 공간 · 호스트", device.RelationText);
    }

    [Fact]
    public void Selected_destination_summary_follows_the_actual_selected_devices()
    {
        using var viewModel = CreateViewModel();
        var academy = new DeviceSelectionViewModel(Peer());
        var wife = new DeviceSelectionViewModel(Peer() with
        {
            DeviceId = Guid.NewGuid(),
            DisplayName = "와이프 PC",
            HostName = "WIFE-PC"
        });
        academy.ApplyPresence(PeerPresenceState.Online, null);
        wife.ApplyPresence(PeerPresenceState.Online, null);
        viewModel.Devices.Add(academy);
        viewModel.Devices.Add(wife);

        Assert.Equal("받을 PC를 선택하세요.", viewModel.SelectedDestinationSummary);

        academy.IsSelected = true;
        Assert.Equal("학원 PC · 학원 연결 공간", viewModel.SelectedDestinationSummary);

        wife.IsSelected = true;
        Assert.Equal("학원 PC 외 1대", viewModel.SelectedDestinationSummary);
    }

    [Fact]
    public void Multi_recipient_send_prepares_the_payload_before_the_offer_loop()
    {
        var source = File.ReadAllText(FindMainViewModelSourceFile());
        var preparation = source.IndexOf("var payload = await _payloadPreparer.PrepareAsync", StringComparison.Ordinal);
        var recipientLoop = source.IndexOf("for (var index = 0; index < recipients.Length; index++)", StringComparison.Ordinal);

        Assert.True(preparation >= 0, "Payload preparation call was not found.");
        Assert.True(recipientLoop >= 0, "Recipient offer loop was not found.");
        Assert.True(preparation < recipientLoop, "Payload must be prepared once before the recipient loop.");
        Assert.Equal(1, source.Split("_payloadPreparer.PrepareAsync", StringSplitOptions.None).Length - 1);
    }

    [Theory]
    [InlineData("1234567")]
    [InlineData("123456789")]
    [InlineData("abcd1234")]
    public async Task Each_pc_registration_rejects_a_pin_that_is_not_eight_digits(string pin)
    {
        using var viewModel = CreateViewModel();

        await viewModel.CreateProfileAsync("학원 PC", pin, pin);

        Assert.Equal("PIN은 숫자 8자리로 입력하세요.", viewModel.ErrorMessage);
        Assert.False(File.Exists(viewModel.RuntimePaths.VaultFile));
    }

    [Fact]
    public async Task New_pc_profile_is_bound_to_its_host_and_pairing_requires_an_owned_space()
    {
        using var viewModel = CreateViewModel();

        await viewModel.CreateProfileAsync("노트북", "12345678", "12345678");

        Assert.False(viewModel.CanCreatePairing);
        var created = await UnlockCurrentAsync(viewModel, "12345678");
        Assert.False(created.Migrated);
        Assert.Equal(viewModel.CurrentHostKey, created.Profile.BoundHostKey);
        Assert.Contains(
            "\"Version\":2",
            await File.ReadAllTextAsync(viewModel.RuntimePaths.VaultFile),
            StringComparison.Ordinal);

        await viewModel.CreateOwnedSpaceAsync("노트북 연결 공간");

        Assert.True(viewModel.CanCreatePairing);
        Assert.Equal("노트북 연결 공간", viewModel.OwnedSpaceName);
    }

    [Fact]
    public async Task Selected_theme_is_saved_immediately_and_restored_after_unlock()
    {
        var viewModel = CreateViewModel();
        await viewModel.CreateProfileAsync("노트북", "12345678", "12345678");
        var purple = Assert.Single(viewModel.ThemeOptions, option => option.Key == "purple");

        await viewModel.SelectThemeCommand.ExecuteAsync(purple);

        var saved = await UnlockCurrentAsync(viewModel, "12345678");
        Assert.Equal("purple", saved.Profile.ThemeKey);
        Assert.True(purple.IsSelected);
        viewModel.Dispose();

        using var reloaded = new MainViewModel(viewModel.RuntimePaths, viewModel.CurrentHostKey);
        await reloaded.UnlockAsync("12345678");

        Assert.Equal("퍼플", reloaded.SelectedThemeName);
        Assert.True(Assert.Single(reloaded.ThemeOptions, option => option.Key == "purple").IsSelected);
    }

    [Fact]
    public async Task Claimable_legacy_profile_unlocks_into_the_current_host_path()
    {
        var viewModel = CreateViewModel();
        await PortableVault.CreateAsync(
            viewModel.RuntimePaths.LegacyVaultFile,
            "12345678",
            new PortableProfile(
                Guid.NewGuid(), "secret", "기존 노트북", string.Empty, false, true));
        viewModel.Dispose();
        using var reloaded = new MainViewModel(viewModel.RuntimePaths, viewModel.CurrentHostKey);

        Assert.True(reloaded.IsLocked);
        Assert.True(reloaded.NeedsLegacyMigration);
        await reloaded.UnlockAsync("12345678");

        Assert.True(reloaded.IsUnlocked);
        Assert.True(File.Exists(reloaded.RuntimePaths.VaultFile));
        var migrated = await UnlockCurrentAsync(reloaded, "12345678");
        Assert.Equal(reloaded.CurrentHostKey, migrated.Profile.BoundHostKey);
        Assert.False(migrated.Migrated);
    }

    [Fact]
    public async Task Leaving_one_joined_space_from_settings_keeps_the_other_space()
    {
        using var viewModel = CreateViewModel();
        var laptop = Peer() with { DisplayName = "노트북", SpaceRelations = [] };
        var wife = Peer() with { DisplayName = "와이프 PC", SpaceRelations = [] };
        var laptopSpace = new ConnectionSpaceProfile(Guid.NewGuid(), "노트북 공간", laptop.DeviceId);
        var wifeSpace = new ConnectionSpaceProfile(Guid.NewGuid(), "와이프 공간", wife.DeviceId);
        var profile = new PortableProfile(
            Guid.NewGuid(), "secret", "학원 PC", string.Empty, false, true,
            TrustedPeers: new Dictionary<Guid, TrustedPeerProfile>(),
            BoundHostKey: viewModel.CurrentHostKey);
        profile = ConnectionSpaceProfiles.AddApprovedPeer(profile, laptop, laptopSpace);
        profile = ConnectionSpaceProfiles.AddApprovedPeer(profile, wife, wifeSpace);
        await PortableVault.CreateAsync(viewModel.RuntimePaths.VaultFile, "12345678", profile);
        viewModel.Dispose();

        using var reloaded = new MainViewModel(viewModel.RuntimePaths, viewModel.CurrentHostKey);
        await reloaded.UnlockAsync("12345678");
        await reloaded.LeaveJoinedSpaceAsync(
            reloaded.JoinedSpaces.Single(space => space.Id == laptopSpace.SpaceId));

        Assert.DoesNotContain(reloaded.JoinedSpaces, space => space.Id == laptopSpace.SpaceId);
        Assert.Contains(reloaded.JoinedSpaces, space => space.Id == wifeSpace.SpaceId);
        var saved = await UnlockCurrentAsync(reloaded, "12345678");
        Assert.DoesNotContain(laptop.DeviceId, saved.Profile.TrustedPeers!.Keys);
        Assert.Contains(wife.DeviceId, saved.Profile.TrustedPeers.Keys);
    }

    [Fact]
    public async Task History_delete_io_failure_is_reported_without_escaping_the_ui_action()
    {
        using var viewModel = CreateViewModel();
        Directory.CreateDirectory(viewModel.RuntimePaths.HistoryFile + ".new");

        await viewModel.DeleteAllHistoryAsync();

        Assert.NotEmpty(viewModel.ErrorMessage);
    }

    [Fact]
    public async Task Reset_runs_asynchronously_and_preserves_downloaded_files()
    {
        using var viewModel = CreateViewModel();
        await viewModel.CreateProfileAsync("노트북", "12345678", "12345678");
        Assert.True(File.Exists(viewModel.RuntimePaths.VaultFile + ".hostkey"));
        var downloaded = Path.Combine(viewModel.RuntimePaths.DownloadDirectory, "보존.txt");
        await File.WriteAllTextAsync(downloaded, "keep");

        await viewModel.ResetPortableDeviceAsync();

        Assert.False(File.Exists(viewModel.RuntimePaths.VaultFile));
        Assert.False(File.Exists(viewModel.RuntimePaths.VaultFile + ".hostkey"));
        Assert.True(File.Exists(downloaded));
        Assert.False(viewModel.HasVault);
        Assert.Empty(viewModel.ErrorMessage);
    }

    private static TrustedPeerProfile Peer()
    {
        var deviceId = Guid.NewGuid();
        return new TrustedPeerProfile(
            deviceId,
            "학원 PC",
            "ACADEMY-PC",
            "key",
            "peer",
            [new ConnectionSpaceRelation(
                Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                "학원 연결 공간",
                deviceId)]);
    }

    private MainViewModel CreateViewModel()
    {
        var hostKey = HostKey.FromStableMachineId("test-machine-" + Guid.NewGuid().ToString("N"));
        return new MainViewModel(PortablePaths.CreateForHost(_root, hostKey), hostKey);
    }

    private static void DeliverPresence(
        MainViewModel viewModel,
        TrustedPeerProfile peer,
        PeerPresenceState state,
        string? errorMessage = null)
    {
        var handler = typeof(MainViewModel).GetMethod(
            "OnPeerPresenceChanged",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(nameof(MainViewModel), "OnPeerPresenceChanged");
        handler.Invoke(viewModel, [null, new PeerPresenceChangedEventArgs(
            peer,
            "diagnostic-connection",
            state,
            errorMessage)]);
    }

    private static Task<VaultUnlockResult> UnlockCurrentAsync(
        MainViewModel viewModel,
        string pin) =>
        PortableVault.UnlockProtectedAsync(
            viewModel.RuntimePaths.VaultFile,
            pin,
            new WindowsVaultPepperProvider());

    private static string FindMainViewModelSourceFile()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "PcBridge.Client", "ViewModels", "MainViewModel.cs");
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new FileNotFoundException("MainViewModel.cs 원본을 찾을 수 없습니다.");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
