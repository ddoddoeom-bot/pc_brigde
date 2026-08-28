using PcBridge.Client.P2p;
using PcBridge.Core.P2p;
using PcBridge.Core.Security;
using System.Text;

namespace PcBridge.Client.Tests;

public sealed class P2pSessionCoordinatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 21, 4, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Session_uses_an_owned_space_created_after_the_engine_started()
    {
        using var identity = P2pIdentity.Create();
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateCoordinator(transport);
        var initial = Profile("노트북", identity) with { OwnedSpace = null };
        await coordinator.StartAsync(initial, 1);
        var updated = ConnectionSpaceProfiles.CreateOwnedSpace(initial, "노트북 연결 공간");

        coordinator.ApplyOwnedSpace(updated.OwnedSpace!);
        var pairing = await coordinator.CreatePairingAsync();

        Assert.Equal("12345678", pairing.Code);
        Assert.Equal(updated.OwnedSpace, coordinator.Profile.OwnedSpace);
    }

    [Fact]
    public async Task Session_accepts_an_owned_space_while_the_engine_is_finishing_startup()
    {
        using var identity = P2pIdentity.Create();
        var transport = new FakeP2pTransport { StartGate = new TaskCompletionSource() };
        await using var coordinator = CreateCoordinator(transport);
        var initial = Profile("노트북", identity) with { OwnedSpace = null };
        var startTask = coordinator.StartAsync(initial, 1);
        var updated = ConnectionSpaceProfiles.CreateOwnedSpace(initial, "노트북 연결 공간");

        coordinator.ApplyOwnedSpace(updated.OwnedSpace!);
        transport.StartGate.SetResult();
        await startTask;
        var pairing = await coordinator.CreatePairingAsync();

        Assert.Equal("12345678", pairing.Code);
    }

    [Fact]
    public async Task Initiator_approval_is_required_before_saving_verified_remote_trust()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateCoordinator(transport);
        await coordinator.StartAsync(Profile("집 PC", localIdentity), 1);
        var pairing = await coordinator.CreatePairingAsync();
        transport.DeliverConnected(pairing.ConnectionId, remoteIdentity.Profile.StablePeerId);
        var localHello = transport.LastSentPayload<PairingHello>(P2pMessageKinds.PairingHello);
        var remoteHello = Hello(remoteIdentity, "학원 PC", Guid.NewGuid());

        transport.DeliverControl(pairing.ConnectionId, P2pMessageKinds.PairingHello, remoteHello);
        transport.DeliverControl(
            pairing.ConnectionId,
            P2pMessageKinds.PairingApproval,
            P2pPairing.CreateApproval(remoteIdentity, true, localHello, remoteHello));
        Assert.Empty(coordinator.Profile.TrustedPeers!);

        await coordinator.ApprovePairingAsync(pairing.RequestId);

        Assert.Contains(remoteHello.DeviceId, coordinator.Profile.TrustedPeers!.Keys);
        Assert.Equal("학원 PC", coordinator.Profile.TrustedPeers[remoteHello.DeviceId].DisplayName);
        Assert.Equal(
            3,
            transport.SentControls.Count(item =>
                item.Message.GetProperty("kind").GetString() == P2pMessageKinds.PairingApproval));
    }

    [Fact]
    public async Task Both_sides_derive_the_same_verification_number()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateCoordinator(transport);
        await coordinator.StartAsync(Profile("집 PC", localIdentity), 1);
        var pairing = await coordinator.CreatePairingAsync();
        PairingRequestedEventArgs? requested = null;
        coordinator.PairingRequested += (_, args) => requested = args;
        transport.DeliverConnected(pairing.ConnectionId, remoteIdentity.Profile.StablePeerId);
        var localHello = transport.LastSentPayload<PairingHello>(P2pMessageKinds.PairingHello);
        var remoteHello = Hello(remoteIdentity, "학원 PC", Guid.NewGuid());

        transport.DeliverControl(pairing.ConnectionId, P2pMessageKinds.PairingHello, remoteHello);

        Assert.NotNull(requested);
        Assert.Equal(P2pPairing.GetVerificationNumber(localHello, remoteHello), requested.VerificationNumber);
    }

    [Fact]
    public async Task Rejection_sends_signed_rejection_and_never_saves_trust()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateCoordinator(transport);
        await coordinator.StartAsync(Profile("집 PC", localIdentity), 1);
        var pairing = await coordinator.CreatePairingAsync();
        transport.DeliverConnected(pairing.ConnectionId, remoteIdentity.Profile.StablePeerId);
        var localHello = transport.LastSentPayload<PairingHello>(P2pMessageKinds.PairingHello);
        var remoteHello = Hello(remoteIdentity, "학원 PC", Guid.NewGuid());
        transport.DeliverControl(pairing.ConnectionId, P2pMessageKinds.PairingHello, remoteHello);

        await coordinator.RejectPairingAsync(pairing.RequestId);

        var rejection = transport.LastSentPayload<PairingApproval>(P2pMessageKinds.PairingApproval);
        Assert.False(rejection.Accepted);
        Assert.True(P2pPairing.VerifyApproval(rejection, localIdentity.Profile.PublicKeySpki, localHello, remoteHello));
        Assert.Empty(coordinator.Profile.TrustedPeers!);
    }

    [Fact]
    public async Task Expired_pairing_hello_is_rejected()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateCoordinator(transport);
        await coordinator.StartAsync(Profile("집 PC", localIdentity), 1);
        var pairing = await coordinator.CreatePairingAsync();
        PairingUpdatedEventArgs? failed = null;
        coordinator.PairingUpdated += (_, args) =>
        {
            if (args.State == PairingState.Failed) failed = args;
        };
        transport.DeliverConnected(pairing.ConnectionId, remoteIdentity.Profile.StablePeerId);
        var remoteHello = Hello(remoteIdentity, "학원 PC", Guid.NewGuid()) with
        {
            ExpiresAtUtc = Now.AddSeconds(-1)
        };

        transport.DeliverControl(pairing.ConnectionId, P2pMessageKinds.PairingHello, remoteHello);

        Assert.NotNull(failed);
        Assert.Contains("만료", failed.ErrorMessage);
        Assert.Empty(coordinator.Profile.TrustedPeers!);
    }

    [Fact]
    public async Task Self_pairing_is_rejected()
    {
        using var identity = P2pIdentity.Create();
        var profile = Profile("집 PC", identity);
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateCoordinator(transport);
        await coordinator.StartAsync(profile, 1);
        var pairing = await coordinator.CreatePairingAsync();
        PairingUpdatedEventArgs? failed = null;
        coordinator.PairingUpdated += (_, args) => failed = args.State == PairingState.Failed ? args : failed;
        transport.DeliverConnected(pairing.ConnectionId, identity.Profile.StablePeerId);
        transport.DeliverControl(
            pairing.ConnectionId,
            P2pMessageKinds.PairingHello,
            Hello(identity, "복제 PC", profile.DeviceId));

        Assert.NotNull(failed);
        Assert.Contains("같은 장치", failed.ErrorMessage);
    }

    [Fact]
    public async Task Invalid_remote_signature_does_not_create_trust()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateCoordinator(transport);
        await coordinator.StartAsync(Profile("집 PC", localIdentity), 1);
        var pairing = await coordinator.CreatePairingAsync();
        transport.DeliverConnected(pairing.ConnectionId, remoteIdentity.Profile.StablePeerId);
        var remoteHello = Hello(remoteIdentity, "학원 PC", Guid.NewGuid());
        transport.DeliverControl(pairing.ConnectionId, P2pMessageKinds.PairingHello, remoteHello);
        transport.DeliverControl(
            pairing.ConnectionId,
            P2pMessageKinds.PairingApproval,
            new PairingApproval(remoteHello.DeviceId, true, Convert.ToBase64String([1, 2, 3])));

        await coordinator.ApprovePairingAsync(pairing.RequestId);

        Assert.Empty(coordinator.Profile.TrustedPeers!);
    }

    [Fact]
    public async Task Existing_device_id_with_a_changed_public_key_is_rejected()
    {
        using var localIdentity = P2pIdentity.Create();
        using var oldRemoteIdentity = P2pIdentity.Create();
        using var changedRemoteIdentity = P2pIdentity.Create();
        var remoteId = Guid.NewGuid();
        var trusted = Trusted(remoteId, "학원 PC", oldRemoteIdentity);
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateCoordinator(transport);
        await coordinator.StartAsync(Profile("집 PC", localIdentity, trusted), 1);
        var pairing = await coordinator.CreatePairingAsync();
        PairingUpdatedEventArgs? failed = null;
        coordinator.PairingUpdated += (_, args) => failed = args.State == PairingState.Failed ? args : failed;
        transport.DeliverConnected(pairing.ConnectionId, changedRemoteIdentity.Profile.StablePeerId);

        transport.DeliverControl(
            pairing.ConnectionId,
            P2pMessageKinds.PairingHello,
            Hello(changedRemoteIdentity, "학원 PC", remoteId));

        Assert.NotNull(failed);
        Assert.Contains("키", failed.ErrorMessage);
        Assert.Equal(oldRemoteIdentity.Profile.PublicKeySpki, coordinator.Profile.TrustedPeers![remoteId].PublicKeySpki);
    }

    [Fact]
    public async Task Transfer_control_from_an_unauthenticated_connection_is_ignored()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateCoordinator(transport);
        await coordinator.StartAsync(Profile("집 PC", localIdentity), 1);
        var delivered = false;
        coordinator.TrustedControlMessageReceived += (_, _) => delivered = true;
        var connectionId = Guid.NewGuid().ToString("N");
        transport.DeliverConnected(connectionId, remoteIdentity.Profile.StablePeerId);

        transport.DeliverControl(connectionId, "transfer-offer", new { fileName = "blocked.txt" });

        Assert.False(delivered);
    }

    [Fact]
    public async Task Repeated_refresh_while_connection_is_pending_does_not_open_a_duplicate()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var remoteId = Guid.NewGuid();
        var trusted = Trusted(remoteId, "학원 PC", remoteIdentity);
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateCoordinator(transport);
        await coordinator.StartAsync(Profile("집 PC", localIdentity, trusted), 1);

        await coordinator.RefreshPeerAsync(remoteId);
        await coordinator.RefreshPeerAsync(remoteId);

        Assert.Single(transport.Connections);
    }

    [Fact]
    public async Task Refreshing_an_authenticated_peer_keeps_the_existing_online_connection()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var localId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var remoteId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        var trusted = Trusted(remoteId, "학원 PC", remoteIdentity);
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateCoordinator(transport);
        await coordinator.StartAsync(Profile("집 PC", localIdentity, trusted, localId), 1);
        var connectionId = TrustedConnectionId(localId, remoteId);

        await coordinator.RefreshPeerAsync(remoteId);
        transport.DeliverConnected(connectionId, remoteIdentity.Profile.StablePeerId);
        var unsigned = new AuthenticatedHello(
            P2pPairing.ProtocolVersion,
            remoteId,
            "refresh-online-nonce",
            Now,
            "");
        var signature = remoteIdentity.Sign(BuildAuthenticatedTranscript(connectionId, unsigned));
        transport.DeliverControl(
            connectionId,
            P2pMessageKinds.AuthenticatedHello,
            unsigned with { Signature = Convert.ToBase64String(signature) });
        await WaitUntilAsync(
            () => coordinator.TryGetAuthenticatedConnection(remoteId, out _),
            "신뢰 연결 인증이 완료되지 않았습니다.");

        await coordinator.RefreshPeerAsync(remoteId);

        Assert.Single(transport.Connections);
        Assert.True(coordinator.TryGetAuthenticatedConnection(remoteId, out _));
    }

    [Fact]
    public async Task Auto_connecting_initiator_reconnects_after_authenticated_session_disconnects()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var localId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var remoteId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        var trusted = Trusted(remoteId, "학원 PC", remoteIdentity);
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateAutoConnectingCoordinator(
            transport,
            [TimeSpan.Zero, TimeSpan.FromMinutes(1)],
            TimeSpan.FromMinutes(1));
        var profile = Profile("집 PC", localIdentity, trusted, localId);
        var connectionId = TrustedConnectionId(localId, remoteId);

        await coordinator.StartAsync(profile, 1);
        await WaitUntilAsync(() => transport.Connections.Count == 1, "최초 신뢰 연결 시도가 시작되지 않았습니다.");
        transport.DeliverConnected(connectionId, remoteIdentity.Profile.StablePeerId);
        var unsigned = new AuthenticatedHello(
            P2pPairing.ProtocolVersion,
            remoteId,
            "restart-test-nonce",
            Now,
            "");
        var signature = remoteIdentity.Sign(BuildAuthenticatedTranscript(connectionId, unsigned));
        transport.DeliverControl(
            connectionId,
            P2pMessageKinds.AuthenticatedHello,
            unsigned with { Signature = Convert.ToBase64String(signature) });
        await WaitUntilAsync(
            () => coordinator.TryGetAuthenticatedConnection(remoteId, out _),
            "최초 신뢰 연결이 인증되지 않았습니다.");

        transport.DeliverDisconnected(connectionId, remoteIdentity.Profile.StablePeerId);

        await WaitUntilAsync(
            () => transport.Connections.Count >= 2,
            "연결이 끊긴 신뢰 PC에 자동으로 다시 접속하지 않았습니다.");
    }

    [Fact]
    public async Task Auto_connecting_initiator_keeps_discovering_an_offline_peer_after_initial_backoff()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var localId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var remoteId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        var trusted = Trusted(remoteId, "학원 PC", remoteIdentity);
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateAutoConnectingCoordinator(transport);
        var connectionId = TrustedConnectionId(localId, remoteId);

        await coordinator.StartAsync(Profile("집 PC", localIdentity, trusted, localId), 1);
        for (var attempt = 1; attempt <= 6; attempt++)
        {
            await WaitUntilAsync(
                () => transport.Connections.Count >= attempt,
                $"오프라인 신뢰 PC 재탐색이 {attempt}번째 시도 전에 중단됐습니다.");
            transport.DeliverFailed(
                connectionId,
                remoteIdentity.Profile.StablePeerId,
                "상대 PC가 오프라인입니다.");
        }

        Assert.Equal(6, transport.Connections.Count);
    }

    [Fact]
    public async Task Auto_connecting_monitor_keeps_only_one_pending_connection_per_peer()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var localId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var remoteId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateAutoConnectingCoordinator(transport);

        await coordinator.StartAsync(
            Profile("집 PC", localIdentity, Trusted(remoteId, "학원 PC", remoteIdentity), localId),
            1);
        await Task.Delay(100);

        Assert.Single(transport.Connections);
    }

    [Fact]
    public async Task Pending_connection_does_not_consume_later_presence_backoff_steps()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var localId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var remoteId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateAutoConnectingCoordinator(
            transport,
            [TimeSpan.Zero, TimeSpan.FromMilliseconds(10), TimeSpan.FromSeconds(2)],
            TimeSpan.FromSeconds(2));
        var connectionId = TrustedConnectionId(localId, remoteId);

        await coordinator.StartAsync(
            Profile("집 PC", localIdentity, Trusted(remoteId, "학원 PC", remoteIdentity), localId),
            1);
        await WaitUntilAsync(
            () => transport.Connections.Count == 1,
            "최초 신뢰 연결 시도가 시작되지 않았습니다.");
        await Task.Delay(100);

        transport.DeliverFailed(
            connectionId,
            remoteIdentity.Profile.StablePeerId,
            "상대 PC가 오프라인입니다.");

        await WaitUntilAsync(
            () => transport.Connections.Count >= 2,
            "진행 중이던 연결이 실패한 뒤 다음 실제 재시도가 즉시 시작되지 않았습니다.",
            TimeSpan.FromMilliseconds(500));
    }

    [Fact]
    public async Task Auto_connecting_responder_eventually_probes_a_peer_after_restart()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var localId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        var remoteId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateAutoConnectingCoordinator(
            transport,
            [TimeSpan.Zero, TimeSpan.FromMilliseconds(10)],
            TimeSpan.FromMilliseconds(10));

        await coordinator.StartAsync(
            Profile("학원 PC", localIdentity, Trusted(remoteId, "집 PC", remoteIdentity), localId),
            1);

        await WaitUntilAsync(
            () => transport.Connections.Count >= 1,
            "응답 역할 장치가 재실행된 뒤 상대 PC를 다시 탐색하지 않았습니다.");
    }

    [Fact]
    public async Task Auto_connecting_responder_probes_a_running_peer_within_two_seconds_of_restart()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var localId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        var remoteId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var transport = new FakeP2pTransport();
        await using var coordinator = new P2pSessionCoordinator(
            transport,
            new P2pSessionCoordinatorOptions(
                P2pTransportOptions.Default,
                TimeProvider.System,
                () => 12_345_678,
                AutoConnectTrustedPeers: true));

        await coordinator.StartAsync(
            Profile("게스트 PC", localIdentity, Trusted(remoteId, "호스트 PC", remoteIdentity), localId),
            1);

        await WaitUntilAsync(
            () => transport.Connections.Count >= 1,
            "게스트 PC가 재실행 후 2초 안에 켜진 호스트 PC를 탐색하지 않았습니다.",
            TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Valid_signed_session_hello_allows_trusted_transfer_control()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var remoteId = Guid.NewGuid();
        var trusted = Trusted(remoteId, "학원 PC", remoteIdentity);
        var localProfile = Profile("집 PC", localIdentity, trusted);
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateCoordinator(transport);
        await coordinator.StartAsync(localProfile, 1);
        var connectionId = TrustedConnectionId(localProfile.DeviceId, remoteId);
        TrustedControlMessageEventArgs? delivered = null;
        coordinator.TrustedControlMessageReceived += (_, args) => delivered = args;
        transport.DeliverConnected(connectionId, remoteIdentity.Profile.StablePeerId);
        await Task.Delay(650);
        Assert.Equal(2, transport.SentControls.Count(item =>
            item.Message.GetProperty("kind").GetString() == P2pMessageKinds.AuthenticatedHello));
        var unsigned = new AuthenticatedHello(
            P2pPairing.ProtocolVersion,
            remoteId,
            "remote-nonce",
            Now,
            "");
        var signature = remoteIdentity.Sign(BuildAuthenticatedTranscript(connectionId, unsigned));
        var signed = unsigned with { Signature = Convert.ToBase64String(signature) };

        transport.DeliverControl(connectionId, P2pMessageKinds.AuthenticatedHello, signed);
        var helloCountAfterAuthentication = transport.SentControls.Count(item =>
            item.Message.GetProperty("kind").GetString() == P2pMessageKinds.AuthenticatedHello);
        transport.DeliverControl(connectionId, P2pMessageKinds.AuthenticatedHello, signed);
        transport.DeliverControl(connectionId, "transfer-offer", new { fileName = "allowed.txt" });

        Assert.Equal(3, helloCountAfterAuthentication);
        Assert.Equal(3, transport.SentControls.Count(item =>
            item.Message.GetProperty("kind").GetString() == P2pMessageKinds.AuthenticatedHello));
        Assert.NotNull(delivered);
        Assert.Equal(remoteId, delivered.Peer.DeviceId);
        Assert.Equal("transfer-offer", delivered.Kind);
    }

    [Fact]
    public async Task Guest_keeps_one_identity_while_joining_two_host_spaces()
    {
        using var guestIdentity = P2pIdentity.Create();
        using var laptopIdentity = P2pIdentity.Create();
        using var wifeIdentity = P2pIdentity.Create();
        var guestProfile = Profile("학원 PC", guestIdentity) with { OwnedSpace = null };
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateCoordinator(transport);
        await coordinator.StartAsync(guestProfile, 1);

        await CompleteGuestJoinAsync(
            coordinator,
            transport,
            "11112222",
            laptopIdentity,
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            "노트북",
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            "노트북 연결 공간");
        await CompleteGuestJoinAsync(
            coordinator,
            transport,
            "33334444",
            wifeIdentity,
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            "와이프 PC",
            Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
            "와이프 연결 공간");

        Assert.Equal(guestProfile.DeviceId, coordinator.Profile.DeviceId);
        Assert.Equal(2, coordinator.Profile.JoinedSpaces!.Count);
        Assert.Equal(2, coordinator.Profile.TrustedPeers!.Count);
        Assert.Contains(coordinator.Profile.JoinedSpaces.Values, space => space.Name == "노트북 연결 공간");
        Assert.Contains(coordinator.Profile.JoinedSpaces.Values, space => space.Name == "와이프 연결 공간");
    }

    [Fact]
    public async Task Pairing_control_send_failure_is_observed_and_reported_as_failed()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var transport = new FakeP2pTransport();
        await using var coordinator = CreateCoordinator(transport);
        await coordinator.StartAsync(Profile("집 PC", localIdentity), 1);
        var pairing = await coordinator.CreatePairingAsync();
        var failed = new TaskCompletionSource<PairingUpdatedEventArgs>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        coordinator.PairingUpdated += (_, args) =>
        {
            if (args.State == PairingState.Failed)
            {
                failed.TrySetResult(args);
            }
        };
        transport.SendControlException = new IOException("제어 메시지 송신 실패");

        transport.DeliverConnected(pairing.ConnectionId, remoteIdentity.Profile.StablePeerId);

        var completed = await Task.WhenAny(failed.Task, Task.Delay(TimeSpan.FromSeconds(1)));
        Assert.Same(failed.Task, completed);
        Assert.Contains("제어 메시지 송신 실패", (await failed.Task).ErrorMessage);
    }

    [Fact]
    public async Task Dispose_awaits_the_trusted_peer_monitor_after_cancelling_its_connection_attempt()
    {
        using var localIdentity = P2pIdentity.Create();
        using var remoteIdentity = P2pIdentity.Create();
        var localId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var remoteId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        var trusted = Trusted(remoteId, "학원 PC", remoteIdentity);
        var transport = new FakeP2pTransport
        {
            ConnectStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            ConnectGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            ConnectCancellationRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var coordinator = CreateAutoConnectingCoordinator(
            transport,
            retryDelays: [TimeSpan.Zero],
            sustainedRetryDelay: TimeSpan.FromMinutes(1));
        await coordinator.StartAsync(Profile("집 PC", localIdentity, trusted, localId), 1);
        await transport.ConnectStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        try
        {
            var disposeTask = coordinator.DisposeAsync().AsTask();
            await WaitUntilAsync(
                () => transport.ConnectCancellationObserved,
                "종료 토큰이 진행 중 연결 시도에 전달되지 않았습니다.");

            Assert.False(disposeTask.IsCompleted);
            transport.ConnectCancellationRelease.TrySetResult();
            await disposeTask.WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally
        {
            transport.ConnectGate.TrySetResult();
            transport.ConnectCancellationRelease.TrySetResult();
        }
    }

    private static P2pSessionCoordinator CreateCoordinator(FakeP2pTransport transport) =>
        new(transport, new P2pSessionCoordinatorOptions(
            P2pTransportOptions.Default,
            new FixedTimeProvider(Now),
            () => 12_345_678,
            AutoConnectTrustedPeers: false));

    private static P2pSessionCoordinator CreateAutoConnectingCoordinator(
        FakeP2pTransport transport,
        IReadOnlyList<TimeSpan>? retryDelays = null,
        TimeSpan? sustainedRetryDelay = null) =>
        new(transport, new P2pSessionCoordinatorOptions(
            P2pTransportOptions.Default,
            new FixedTimeProvider(Now),
            () => 12_345_678,
            AutoConnectTrustedPeers: true)
        {
            PresenceRetryDelays = retryDelays ?? [TimeSpan.Zero, TimeSpan.FromMilliseconds(10)],
            SustainedPresenceRetryDelay = sustainedRetryDelay ?? TimeSpan.FromMilliseconds(10)
        });

    private static PortableProfile Profile(
        string displayName,
        P2pIdentity identity,
        TrustedPeerProfile? trusted = null,
        Guid? deviceId = null)
    {
        var trustedPeers = trusted is null
            ? new Dictionary<Guid, TrustedPeerProfile>()
            : new Dictionary<Guid, TrustedPeerProfile> { [trusted.DeviceId] = trusted };
        var profile = new PortableProfile(
            deviceId ?? Guid.NewGuid(),
            "secret",
            displayName,
            "",
            false,
            true,
            P2pIdentity: identity.Profile,
            TrustedPeers: trustedPeers,
            P2pSettings: new P2pSettings("https://0.peerjs.com"));
        return ConnectionSpaceProfiles.CreateOwnedSpace(profile, $"{displayName} 연결 공간");
    }

    private static async Task WaitUntilAsync(
        Func<bool> condition,
        string failureMessage,
        TimeSpan? timeout = null)
    {
        var deadline = DateTimeOffset.UtcNow.Add(timeout ?? TimeSpan.FromSeconds(1));
        while (!condition() && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(10);
        }
        Assert.True(condition(), failureMessage);
    }

    private static PairingHello Hello(
        P2pIdentity identity,
        string displayName,
        Guid deviceId) =>
        new(
            P2pPairing.ProtocolVersion,
            deviceId,
            displayName,
            displayName.Replace(" ", "-").ToUpperInvariant(),
            identity.Profile.PublicKeySpki,
            Convert.ToBase64String(Guid.NewGuid().ToByteArray()),
            Now.Add(P2pPairing.CodeLifetime));

    private static TrustedPeerProfile Trusted(
        Guid deviceId,
        string name,
        P2pIdentity identity) =>
        new(deviceId, name, "REMOTE-PC", identity.Profile.PublicKeySpki, identity.Profile.StablePeerId);

    private static async Task CompleteGuestJoinAsync(
        P2pSessionCoordinator coordinator,
        FakeP2pTransport transport,
        string code,
        P2pIdentity hostIdentity,
        Guid hostDeviceId,
        string hostName,
        Guid spaceId,
        string spaceName)
    {
        var pairing = await coordinator.JoinPairingAsync(code);
        transport.DeliverConnected(pairing.ConnectionId, hostIdentity.Profile.StablePeerId);
        var guestHello = transport.LastSentPayload<PairingHello>(P2pMessageKinds.PairingHello);
        var hostHello = Hello(hostIdentity, hostName, hostDeviceId) with
        {
            SpaceId = spaceId,
            SpaceName = spaceName,
            SpaceOwnerDeviceId = hostDeviceId,
            IsSpaceOwner = true
        };
        transport.DeliverControl(pairing.ConnectionId, P2pMessageKinds.PairingHello, hostHello);
        await Task.Delay(500);
        transport.DeliverControl(
            pairing.ConnectionId,
            P2pMessageKinds.PairingApproval,
            P2pPairing.CreateApproval(hostIdentity, true, hostHello, guestHello));
        await Task.Delay(50);
    }

    private static string TrustedConnectionId(Guid local, Guid remote)
    {
        var left = local.ToString("N");
        var right = remote.ToString("N");
        return string.CompareOrdinal(left, right) < 0
            ? $"session-v1-{left}-{right}"
            : $"session-v1-{right}-{left}";
    }

    private static byte[] BuildAuthenticatedTranscript(
        string connectionId,
        AuthenticatedHello hello)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(hello.ProtocolVersion);
        writer.Write(hello.DeviceId.ToByteArray());
        WriteString(writer, connectionId);
        WriteString(writer, hello.Nonce);
        writer.Write(hello.CreatedAtUtc.UtcTicks);
        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteString(BinaryWriter writer, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
