using PcBridge.Core.P2p;
using PcBridge.Core.Security;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace PcBridge.Client.P2p;

public sealed class P2pSessionCoordinator : ITrustedPeerSession, IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan AuthenticationMessageLifetime = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan PendingConnectionPollDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan[] AcceptedApprovalRepeatDelays =
        [TimeSpan.Zero, TimeSpan.FromMilliseconds(150), TimeSpan.FromMilliseconds(300)];
    private readonly IP2pTransport _transport;
    private readonly P2pSessionCoordinatorOptions _options;
    private readonly PairingAttemptLimiter _pairingAttemptLimiter;
    private readonly Dictionary<string, PairingSession> _pairingsByConnection = [];
    private readonly Dictionary<Guid, PairingSession> _pairingsByRequest = [];
    private readonly Dictionary<string, TrustedSession> _trustedSessions = [];
    private readonly Dictionary<Guid, Task> _trustedPeerMonitors = [];
    private readonly HashSet<string> _trustedConnectionsInFlight = [];
    private readonly object _trustedPeerMonitorSync = new();
    private readonly object _trustedConnectionSync = new();
    private readonly object _disposeSync = new();
    private readonly CancellationTokenSource _shutdown = new();
    private P2pIdentity? _identity;
    private Task? _disposeTask;
    private bool _started;
    private bool _disposed;

    public P2pSessionCoordinator(
        IP2pTransport transport,
        P2pSessionCoordinatorOptions? options = null)
    {
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _options = options ?? P2pSessionCoordinatorOptions.Default;
        _pairingAttemptLimiter = new PairingAttemptLimiter(
            _options.TimeProvider,
            _options.MaximumPairingCodeAttempts,
            _options.PairingCodeAttemptWindow);
    }

    public PortableProfile Profile { get; private set; } = null!;
    public Guid LocalDeviceId => Profile.DeviceId;
    public string LocalDisplayName => Profile.DisplayName;
    public string LocalHostName => Environment.MachineName;

    public event EventHandler<PairingRequestedEventArgs>? PairingRequested;
    public event EventHandler<PairingUpdatedEventArgs>? PairingUpdated;
    public event EventHandler<PeerPresenceChangedEventArgs>? PeerPresenceChanged;
    public event EventHandler<ProfileChangedEventArgs>? ProfileChanged;
    public event EventHandler<TrustedControlMessageEventArgs>? TrustedControlMessageReceived;

    public async Task StartAsync(
        PortableProfile profile,
        nint parentWindow,
        CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(profile);
        if (_started)
        {
            throw new InvalidOperationException("P2P 세션은 이미 시작되었습니다.");
        }
        if (profile.P2pIdentity is null)
        {
            throw new InvalidOperationException("P2P 장치 신원이 없습니다.");
        }

        Profile = profile with
        {
            TrustedPeers = profile.TrustedPeers is null
                ? new Dictionary<Guid, TrustedPeerProfile>()
                : new Dictionary<Guid, TrustedPeerProfile>(profile.TrustedPeers)
        };
        _identity = P2pIdentity.FromProfile(profile.P2pIdentity);
        _transport.ConnectionChanged += OnConnectionChanged;
        _transport.ControlMessageReceived += OnControlMessageReceived;

        try
        {
            await _transport.StartAsync(parentWindow, _options.TransportOptions, ct);
            await _transport.RegisterPeerAsync(_identity.Profile.StablePeerId, ct);
            _started = true;

            if (_options.AutoConnectTrustedPeers)
            {
                foreach (var peer in Profile.TrustedPeers!.Values)
                {
                    StartTrustedPeerMonitor(peer);
                }
            }
        }
        catch
        {
            _transport.ConnectionChanged -= OnConnectionChanged;
            _transport.ControlMessageReceived -= OnControlMessageReceived;
            _identity.Dispose();
            _identity = null;
            throw;
        }
    }

    public async Task<PairingCodeInfo> CreatePairingAsync(CancellationToken ct = default)
    {
        var space = Profile.OwnedSpace
            ?? throw new InvalidOperationException("내 연결 공간을 먼저 만드세요.");
        return await CreatePairingAsync(space, ct);
    }

    public void ApplyOwnedSpace(ConnectionSpaceProfile space)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_identity is null || Profile is null)
            throw new InvalidOperationException("P2P 세션 프로필이 아직 준비되지 않았습니다.");
        ArgumentNullException.ThrowIfNull(space);
        if (space.SpaceId == Guid.Empty ||
            space.OwnerDeviceId != Profile.DeviceId ||
            string.IsNullOrWhiteSpace(space.Name))
        {
            throw new InvalidOperationException("이 PC가 소유한 연결 공간 정보가 올바르지 않습니다.");
        }
        if (Profile.OwnedSpace is not null && Profile.OwnedSpace.SpaceId != space.SpaceId)
        {
            throw new InvalidOperationException("이 PC에는 이미 다른 연결 공간이 있습니다.");
        }

        Profile = Profile with { OwnedSpace = space };
    }

    public async Task<PairingCodeInfo> CreatePairingAsync(
        ConnectionSpaceProfile space,
        CancellationToken ct = default)
    {
        EnsureStarted();
        ArgumentNullException.ThrowIfNull(space);
        if (space.OwnerDeviceId != Profile.DeviceId || Profile.OwnedSpace?.SpaceId != space.SpaceId)
            throw new InvalidOperationException("이 PC가 소유한 연결 공간이 아닙니다.");
        var code = P2pPairing.CreateCode(_options.PairingCodeGenerator);
        var connectionId = PairingConnectionId(code);
        if (_pairingsByConnection.ContainsKey(connectionId))
        {
            throw new InvalidOperationException("이미 사용 중인 연결 코드입니다.");
        }

        var expiresAt = _options.TimeProvider.GetUtcNow().Add(P2pPairing.CodeLifetime);
        var session = CreatePairingSession(PairingRole.Initiator, code, connectionId, expiresAt, space);
        AddPairing(session);
        await _transport.RegisterPeerAsync(P2pPairing.CreatePairingPeerId(code), ct);
        PairingUpdated?.Invoke(this, new PairingUpdatedEventArgs(
            session.RequestId,
            connectionId,
            PairingState.CodeReady));
        return new PairingCodeInfo(session.RequestId, connectionId, code, expiresAt);
    }

    public async Task<PairingCodeInfo> JoinPairingAsync(string code, CancellationToken ct = default)
    {
        EnsureStarted();
        var pairingPeerId = P2pPairing.CreatePairingPeerId(code);
        _pairingAttemptLimiter.RecordAttempt();
        var connectionId = PairingConnectionId(code);
        if (_pairingsByConnection.ContainsKey(connectionId))
        {
            throw new InvalidOperationException("이미 진행 중인 연결 코드입니다.");
        }

        var expiresAt = _options.TimeProvider.GetUtcNow().Add(P2pPairing.CodeLifetime);
        var session = CreatePairingSession(PairingRole.Joiner, code, connectionId, expiresAt, null);
        session.LocalApproved = true;
        AddPairing(session);
        PairingUpdated?.Invoke(this, new PairingUpdatedEventArgs(
            session.RequestId,
            connectionId,
            PairingState.Connecting));
        await _transport.ConnectAsync(connectionId, pairingPeerId, ct);
        return new PairingCodeInfo(session.RequestId, connectionId, code, expiresAt);
    }

    public async Task ApprovePairingAsync(Guid requestId, CancellationToken ct = default)
    {
        var session = GetPairing(requestId);
        if (session.Terminal)
        {
            return;
        }
        if (session.RemoteHello is null || !session.DirectValidated)
        {
            throw new InvalidOperationException("승인할 연결 요청이 아직 준비되지 않았습니다.");
        }

        session.LocalApproved = true;
        await SendAcceptedApprovalRepeatedlyAsync(session, ct);
        FinalizeTrustIfReady(session);
    }

    public async Task RejectPairingAsync(Guid requestId, CancellationToken ct = default)
    {
        var session = GetPairing(requestId);
        if (session.Terminal)
        {
            return;
        }

        session.LocalApproved = false;
        if (session.RemoteHello is not null && session.DirectValidated)
        {
            await SendLocalApprovalAsync(session, accepted: false, ct);
        }
        session.Terminal = true;
        PairingUpdated?.Invoke(this, new PairingUpdatedEventArgs(
            session.RequestId,
            session.ConnectionId,
            PairingState.Rejected));
    }

    public async Task RefreshPeerAsync(Guid deviceId, CancellationToken ct = default)
    {
        EnsureStarted();
        if (!Profile.TrustedPeers!.TryGetValue(deviceId, out var peer))
        {
            throw new KeyNotFoundException("등록된 신뢰 PC를 찾을 수 없습니다.");
        }
        if (IsPeerAuthenticated(deviceId))
        {
            RaisePresence(
                peer,
                TrustedConnectionId(Profile.DeviceId, peer.DeviceId),
                PeerPresenceState.Online);
            return;
        }
        await ConnectTrustedPeerAsync(peer, ct);
    }

    public async Task SendTrustedControlAsync(
        Guid peerDeviceId,
        string kind,
        object payload,
        CancellationToken ct = default)
    {
        EnsureStarted();
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentNullException.ThrowIfNull(payload);
        var session = _trustedSessions.Values.FirstOrDefault(item =>
            item.Authenticated && item.Peer.DeviceId == peerDeviceId)
            ?? throw new InvalidOperationException("상대 PC와 인증된 직접 연결이 없습니다.");
        await SendWireAsync(session.ConnectionId, kind, payload, ct);
    }

    public bool TryGetAuthenticatedConnection(
        Guid peerDeviceId,
        out TrustedPeerConnection connection)
    {
        var session = _trustedSessions.Values.FirstOrDefault(item =>
            item.Authenticated && item.Peer.DeviceId == peerDeviceId);
        if (session is null)
        {
            connection = null!;
            return false;
        }

        connection = new TrustedPeerConnection(session.ConnectionId, session.Peer);
        return true;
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
        _shutdown.Cancel();
        Task[] monitorTasks;
        lock (_trustedPeerMonitorSync)
        {
            monitorTasks = _trustedPeerMonitors.Values.ToArray();
        }
        try
        {
            await Task.WhenAll(monitorTasks);
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
            // Normal session shutdown.
        }
        lock (_trustedPeerMonitorSync)
        {
            _trustedPeerMonitors.Clear();
        }
        _transport.ConnectionChanged -= OnConnectionChanged;
        _transport.ControlMessageReceived -= OnControlMessageReceived;
        _identity?.Dispose();
        _shutdown.Dispose();
        await _transport.DisposeAsync();
    }

    private PairingSession CreatePairingSession(
        PairingRole role,
        string code,
        string connectionId,
        DateTimeOffset expiresAt,
        ConnectionSpaceProfile? ownedSpace)
    {
        var hello = new PairingHello(
            P2pPairing.ProtocolVersion,
            Profile.DeviceId,
            Profile.DisplayName,
            Environment.MachineName,
            RequireIdentity().Profile.PublicKeySpki,
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            expiresAt)
        {
            SpaceId = ownedSpace?.SpaceId ?? Guid.Empty,
            SpaceName = ownedSpace?.Name ?? string.Empty,
            SpaceOwnerDeviceId = ownedSpace?.OwnerDeviceId ?? Guid.Empty,
            IsSpaceOwner = ownedSpace is not null
        };
        return new PairingSession(
            Guid.NewGuid(),
            connectionId,
            code,
            role,
            hello);
    }

    private void AddPairing(PairingSession session)
    {
        _pairingsByConnection.Add(session.ConnectionId, session);
        _pairingsByRequest.Add(session.RequestId, session);
    }

    private async void OnConnectionChanged(object? sender, P2pConnectionChangedEventArgs args)
    {
        try
        {
            await HandleConnectionChangedAsync(args);
        }
        catch (OperationCanceledException) when (_disposed || _shutdown.IsCancellationRequested)
        {
            // Normal application shutdown.
        }
        catch (Exception exception)
        {
            ReportSessionEventFailure(args.ConnectionId, args.RemotePeerId, exception);
        }
    }

    private async Task HandleConnectionChangedAsync(P2pConnectionChangedEventArgs args)
    {
        if (_disposed)
        {
            return;
        }

        if (_pairingsByConnection.TryGetValue(args.ConnectionId, out var pairing))
        {
            if (args.State == P2pConnectionState.Connected)
            {
                var directError = ValidateDirectPath(args);
                if (directError is not null)
                {
                    FailPairing(pairing, directError);
                    return;
                }

                pairing.DirectValidated = true;
                pairing.RemotePeerId = args.RemotePeerId;
                pairing.ChannelBinding = DtlsChannelBinding.Create(
                    args.LocalDtlsFingerprint!,
                    args.RemoteDtlsFingerprint!);
                pairing.LocalHello = pairing.LocalHello with
                {
                    LocalDtlsFingerprint = pairing.ChannelBinding.LocalFingerprint,
                    RemoteDtlsFingerprint = pairing.ChannelBinding.RemoteFingerprint
                };
                await SendWireAsync(
                    pairing.ConnectionId,
                    P2pMessageKinds.PairingHello,
                    pairing.LocalHello,
                    _shutdown.Token);
                PairingUpdated?.Invoke(this, new PairingUpdatedEventArgs(
                    pairing.RequestId,
                    pairing.ConnectionId,
                    pairing.Role == PairingRole.Initiator
                        ? PairingState.WaitingForApproval
                        : PairingState.WaitingForRemoteApproval));
            }
            else if (args.State == P2pConnectionState.Failed)
            {
                FailPairing(pairing, args.ErrorMessage ?? "직접 연결에 실패했습니다.");
            }
            return;
        }

        var trustedPeer = Profile.TrustedPeers!.Values.FirstOrDefault(peer =>
            string.Equals(peer.StablePeerId, args.RemotePeerId, StringComparison.Ordinal));
        if (trustedPeer is null)
        {
            if (args.State == P2pConnectionState.Connected)
            {
                await _transport.CloseConnectionAsync(args.ConnectionId, _shutdown.Token);
            }
            return;
        }

        if (args.State == P2pConnectionState.Connected)
        {
            var directError = ValidateDirectPath(args);
            if (directError is not null)
            {
                EndTrustedConnectionAttempt(args.ConnectionId);
                RaisePresence(trustedPeer, args.ConnectionId, PeerPresenceState.DirectConnectionFailed, directError);
                return;
            }

            var channelBinding = DtlsChannelBinding.Create(
                args.LocalDtlsFingerprint!,
                args.RemoteDtlsFingerprint!);
            var session = new TrustedSession(
                args.ConnectionId,
                trustedPeer,
                args.RemotePeerId,
                channelBinding,
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                _options.TimeProvider.GetUtcNow());
            _trustedSessions[args.ConnectionId] = session;
            await SendAuthenticatedChallengeRepeatedlyAsync(session, _shutdown.Token);
        }
        else if (args.State == P2pConnectionState.Failed)
        {
            EndTrustedConnectionAttempt(args.ConnectionId);
            RaisePresence(
                trustedPeer,
                args.ConnectionId,
                PeerPresenceState.DirectConnectionFailed,
                args.ErrorMessage ?? "직접 연결에 실패했습니다.");
        }
        else if (args.State == P2pConnectionState.Disconnected)
        {
            EndTrustedConnectionAttempt(args.ConnectionId);
            _trustedSessions.Remove(args.ConnectionId);
            RaisePresence(trustedPeer, args.ConnectionId, PeerPresenceState.Offline);
            if (_options.AutoConnectTrustedPeers &&
                ShouldInitiate(Profile.DeviceId, trustedPeer.DeviceId))
            {
                _ = ReconnectTrustedPeerAfterDisconnectAsync(trustedPeer, _shutdown.Token);
            }
        }
    }

    private async void OnControlMessageReceived(object? sender, P2pControlMessageEventArgs args)
    {
        try
        {
            await HandleControlMessageAsync(args);
        }
        catch (OperationCanceledException) when (_disposed || _shutdown.IsCancellationRequested)
        {
            // Normal application shutdown.
        }
        catch (Exception exception)
        {
            ReportSessionEventFailure(args.ConnectionId, null, exception);
        }
    }

    private async Task HandleControlMessageAsync(P2pControlMessageEventArgs args)
    {
        try
        {
            using var document = JsonDocument.Parse(args.Json);
            var root = document.RootElement;
            var kind = RequiredString(root, "kind");
            var payload = root.GetProperty("payload");

            if (_pairingsByConnection.TryGetValue(args.ConnectionId, out var pairing))
            {
                if (!pairing.DirectValidated || pairing.Terminal)
                {
                    return;
                }
                if (kind == P2pMessageKinds.PairingHello)
                {
                    await ReceivePairingHelloAsync(
                        pairing,
                        payload.Deserialize<PairingHello>(JsonOptions)
                            ?? throw new InvalidDataException("연결 요청 정보가 없습니다."),
                        _shutdown.Token);
                }
                else if (kind == P2pMessageKinds.PairingApproval)
                {
                    ReceivePairingApproval(
                        pairing,
                        payload.Deserialize<PairingApproval>(JsonOptions)
                            ?? throw new InvalidDataException("연결 승인 정보가 없습니다."));
                }
                return;
            }

            if (!_trustedSessions.TryGetValue(args.ConnectionId, out var trusted))
            {
                return;
            }
            if (kind == P2pMessageKinds.AuthenticatedChallenge)
            {
                await ReceiveAuthenticatedChallengeAsync(
                    trusted,
                    payload.Deserialize<AuthenticatedChallenge>(JsonOptions)
                        ?? throw new InvalidDataException("인증 challenge가 없습니다."));
                return;
            }
            if (kind == P2pMessageKinds.AuthenticatedProof)
            {
                await ReceiveAuthenticatedProofAsync(
                    trusted,
                    payload.Deserialize<AuthenticatedProof>(JsonOptions)
                        ?? throw new InvalidDataException("인증 proof가 없습니다."));
                return;
            }
            if (!trusted.Authenticated)
            {
                return;
            }

            TrustedControlMessageReceived?.Invoke(this, new TrustedControlMessageEventArgs(
                trusted.ConnectionId,
                trusted.Peer,
                kind,
                payload.GetRawText()));
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or FormatException)
        {
            if (_pairingsByConnection.TryGetValue(args.ConnectionId, out var pairing))
            {
                FailPairing(pairing, "연결 인증 메시지가 올바르지 않습니다.");
            }
        }
    }

    private void ReportSessionEventFailure(
        string connectionId,
        string? remotePeerId,
        Exception exception)
    {
        if (_disposed) return;

        var message = string.IsNullOrWhiteSpace(exception.Message)
            ? "직접 연결 처리 중 오류가 발생했습니다."
            : exception.Message;
        if (_pairingsByConnection.TryGetValue(connectionId, out var pairing))
        {
            FailPairing(pairing, message);
            return;
        }

        var trustedPeer = _trustedSessions.TryGetValue(connectionId, out var trusted)
            ? trusted.Peer
            : Profile.TrustedPeers!.Values.FirstOrDefault(peer =>
                string.Equals(peer.StablePeerId, remotePeerId, StringComparison.Ordinal));
        if (trustedPeer is null) return;

        EndTrustedConnectionAttempt(connectionId);
        _trustedSessions.Remove(connectionId);
        RaisePresence(
            trustedPeer,
            connectionId,
            PeerPresenceState.DirectConnectionFailed,
            message);
    }

    private async Task ReceivePairingHelloAsync(
        PairingSession session,
        PairingHello remoteHello,
        CancellationToken ct)
    {
        var initiator = session.Role == PairingRole.Initiator ? session.LocalHello : remoteHello;
        var joiner = session.Role == PairingRole.Initiator ? remoteHello : session.LocalHello;
        var error = P2pPairing.Validate(initiator, joiner, _options.TimeProvider.GetUtcNow());
        if (error is not null)
        {
            FailPairing(session, error);
            return;
        }

        if (Profile.TrustedPeers!.TryGetValue(remoteHello.DeviceId, out var existing) &&
            (!string.Equals(existing.PublicKeySpki, remoteHello.PublicKeySpki, StringComparison.Ordinal) ||
             !string.Equals(existing.StablePeerId, P2pIdentity.GetStablePeerId(remoteHello.PublicKeySpki), StringComparison.Ordinal)))
        {
            FailPairing(session, "기존 신뢰 PC의 장치 키가 변경되어 연결을 거부했습니다.");
            return;
        }

        session.RemoteHello = remoteHello;
        session.VerificationNumber = P2pPairing.GetVerificationNumber(initiator, joiner);
        if (session.Role == PairingRole.Initiator)
        {
            PairingRequested?.Invoke(this, new PairingRequestedEventArgs(
                session.RequestId,
                session.ConnectionId,
                remoteHello.DeviceId,
                remoteHello.DisplayName,
                remoteHello.HostName,
                session.LocalHello.SpaceId,
                session.LocalHello.SpaceName,
                session.VerificationNumber,
                remoteHello.ExpiresAtUtc));
            PairingUpdated?.Invoke(this, new PairingUpdatedEventArgs(
                session.RequestId,
                session.ConnectionId,
                PairingState.WaitingForApproval,
                session.VerificationNumber));
        }
        else
        {
            await SendAcceptedApprovalRepeatedlyAsync(session, ct);
            PairingUpdated?.Invoke(this, new PairingUpdatedEventArgs(
                session.RequestId,
                session.ConnectionId,
                PairingState.WaitingForRemoteApproval,
                session.VerificationNumber));
        }
    }

    private void ReceivePairingApproval(PairingSession session, PairingApproval approval)
    {
        if (session.RemoteHello is null)
        {
            FailPairing(session, "연결 승인보다 장치 정보가 먼저 필요합니다.");
            return;
        }

        var initiator = session.Role == PairingRole.Initiator ? session.LocalHello : session.RemoteHello;
        var joiner = session.Role == PairingRole.Initiator ? session.RemoteHello : session.LocalHello;
        if (!P2pPairing.VerifyApproval(
            approval,
            session.RemoteHello.PublicKeySpki,
            initiator,
            joiner))
        {
            FailPairing(session, "상대 PC의 연결 서명을 확인할 수 없습니다.");
            return;
        }
        if (!approval.Accepted)
        {
            session.Terminal = true;
            PairingUpdated?.Invoke(this, new PairingUpdatedEventArgs(
                session.RequestId,
                session.ConnectionId,
                PairingState.Rejected));
            return;
        }

        session.RemoteApproved = true;
        FinalizeTrustIfReady(session);
    }

    private async Task SendLocalApprovalAsync(
        PairingSession session,
        bool accepted,
        CancellationToken ct)
    {
        var remote = session.RemoteHello
            ?? throw new InvalidOperationException("상대 PC 정보가 없습니다.");
        var initiator = session.Role == PairingRole.Initiator ? session.LocalHello : remote;
        var joiner = session.Role == PairingRole.Initiator ? remote : session.LocalHello;
        var approval = P2pPairing.CreateApproval(RequireIdentity(), accepted, initiator, joiner);
        await SendWireAsync(session.ConnectionId, P2pMessageKinds.PairingApproval, approval, ct);
    }

    private async Task SendAcceptedApprovalRepeatedlyAsync(
        PairingSession session,
        CancellationToken ct)
    {
        foreach (var delay in AcceptedApprovalRepeatDelays)
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, ct);
            }
            await SendLocalApprovalAsync(session, accepted: true, ct);
        }
    }

    private void FinalizeTrustIfReady(PairingSession session)
    {
        if (session.Terminal || !session.DirectValidated ||
            session.LocalApproved != true || session.RemoteApproved != true ||
            session.RemoteHello is null)
        {
            return;
        }

        var remote = session.RemoteHello;
        var trusted = new TrustedPeerProfile(
            remote.DeviceId,
            remote.DisplayName,
            remote.HostName,
            remote.PublicKeySpki,
            P2pIdentity.GetStablePeerId(remote.PublicKeySpki));
        var hostHello = session.Role == PairingRole.Initiator
            ? session.LocalHello
            : remote;
        var space = new ConnectionSpaceProfile(
            hostHello.SpaceId,
            hostHello.SpaceName,
            hostHello.SpaceOwnerDeviceId);
        Profile = ConnectionSpaceProfiles.AddApprovedPeer(Profile, trusted, space);
        trusted = Profile.TrustedPeers![remote.DeviceId];
        session.Terminal = true;
        _pairingAttemptLimiter.Reset();
        ProfileChanged?.Invoke(this, new ProfileChangedEventArgs(Profile));
        PairingUpdated?.Invoke(this, new PairingUpdatedEventArgs(
            session.RequestId,
            session.ConnectionId,
            PairingState.Approved,
            session.VerificationNumber));
        if (_options.AutoConnectTrustedPeers)
        {
            StartTrustedPeerMonitor(trusted);
        }
    }

    private void StartTrustedPeerMonitor(TrustedPeerProfile peer)
    {
        lock (_trustedPeerMonitorSync)
        {
            if (_trustedPeerMonitors.ContainsKey(peer.DeviceId))
            {
                return;
            }

            _trustedPeerMonitors[peer.DeviceId] = MonitorTrustedPeerAsync(peer, _shutdown.Token);
        }
    }

    private async Task MonitorTrustedPeerAsync(TrustedPeerProfile peer, CancellationToken ct)
    {
        var retryIndex = ShouldInitiate(Profile.DeviceId, peer.DeviceId)
            ? 0
            : Math.Min(1, _options.PresenceRetryDelays.Count);
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (IsPeerAuthenticated(peer.DeviceId))
                {
                    retryIndex = 0;
                    await Task.Delay(
                        _options.SustainedPresenceRetryDelay,
                        _options.TimeProvider,
                        ct);
                    continue;
                }

                var delay = retryIndex < _options.PresenceRetryDelays.Count
                    ? _options.PresenceRetryDelays[retryIndex]
                    : _options.SustainedPresenceRetryDelay;
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, _options.TimeProvider, ct);
                }
                if (IsPeerAuthenticated(peer.DeviceId))
                {
                    retryIndex = 0;
                    continue;
                }

                try
                {
                    var started = await ConnectTrustedPeerAsync(peer, ct);
                    if (started && retryIndex < _options.PresenceRetryDelays.Count)
                    {
                        retryIndex++;
                    }
                    else if (!started && delay == TimeSpan.Zero)
                    {
                        await Task.Delay(PendingConnectionPollDelay, _options.TimeProvider, ct);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    RaisePresence(
                        peer,
                        TrustedConnectionId(Profile.DeviceId, peer.DeviceId),
                        PeerPresenceState.DirectConnectionFailed,
                        exception.Message);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Normal session shutdown cancels the single lightweight monitor for this peer.
        }
    }

    private async Task<bool> ConnectTrustedPeerAsync(TrustedPeerProfile peer, CancellationToken ct)
    {
        var connectionId = TrustedConnectionId(Profile.DeviceId, peer.DeviceId);
        if (!BeginTrustedConnectionAttempt(connectionId))
        {
            return false;
        }
        RaisePresence(peer, connectionId, PeerPresenceState.Connecting);
        try
        {
            await _transport.ConnectAsync(connectionId, peer.StablePeerId, ct);
        }
        catch
        {
            EndTrustedConnectionAttempt(connectionId);
            throw;
        }
        return true;
    }

    private async Task ReconnectTrustedPeerAfterDisconnectAsync(
        TrustedPeerProfile peer,
        CancellationToken ct)
    {
        try
        {
            await ConnectTrustedPeerAsync(peer, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Normal session shutdown.
        }
        catch (Exception exception)
        {
            RaisePresence(
                peer,
                TrustedConnectionId(Profile.DeviceId, peer.DeviceId),
                PeerPresenceState.DirectConnectionFailed,
                exception.Message);
        }
    }

    private bool BeginTrustedConnectionAttempt(string connectionId)
    {
        lock (_trustedConnectionSync)
        {
            return _trustedConnectionsInFlight.Add(connectionId);
        }
    }

    private void EndTrustedConnectionAttempt(string connectionId)
    {
        lock (_trustedConnectionSync)
        {
            _trustedConnectionsInFlight.Remove(connectionId);
        }
    }

    private Task SendAuthenticatedChallengeAsync(TrustedSession session, CancellationToken ct) =>
        SendWireAsync(
            session.ConnectionId,
            P2pMessageKinds.AuthenticatedChallenge,
            new AuthenticatedChallenge(
                P2pPairing.ProtocolVersion,
                Profile.DeviceId,
                session.ConnectionId,
                session.LocalNonce,
                session.CreatedAtUtc),
            ct);

    private async Task SendAuthenticatedChallengeRepeatedlyAsync(
        TrustedSession session,
        CancellationToken ct)
    {
        foreach (var delay in _options.AuthenticationRetryDelays)
        {
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay, ct);
            if (session.Authenticated || !_trustedSessions.ContainsKey(session.ConnectionId))
                return;
            await SendAuthenticatedChallengeAsync(session, ct);
        }
        if (!session.Authenticated &&
            _trustedSessions.TryGetValue(session.ConnectionId, out var current) &&
            ReferenceEquals(current, session))
        {
            await FailTrustedAuthenticationAsync(session);
        }
    }

    private async Task ReceiveAuthenticatedChallengeAsync(
        TrustedSession session,
        AuthenticatedChallenge challenge)
    {
        if (session.Authenticated)
            return;
        var age = _options.TimeProvider.GetUtcNow() - challenge.CreatedAtUtc;
        if (challenge.ProtocolVersion != P2pPairing.ProtocolVersion ||
            challenge.DeviceId != session.Peer.DeviceId ||
            !string.Equals(challenge.ConnectionId, session.ConnectionId, StringComparison.Ordinal) ||
            age.Duration() > AuthenticationMessageLifetime ||
            !IsValidAuthenticationNonce(challenge.Nonce) ||
            !string.Equals(session.Peer.StablePeerId, session.RemotePeerId, StringComparison.Ordinal) ||
            (session.RemoteNonce is not null &&
             !string.Equals(session.RemoteNonce, challenge.Nonce, StringComparison.Ordinal)))
        {
            await FailTrustedAuthenticationAsync(session);
            return;
        }

        session.RemoteNonce = challenge.Nonce;
        await SendAuthenticatedProofAsync(session, _shutdown.Token);
    }

    private async Task SendAuthenticatedProofAsync(TrustedSession session, CancellationToken ct)
    {
        if (session.RemoteNonce is null)
            return;
        var unsigned = new AuthenticatedProof(
            P2pPairing.ProtocolVersion,
            Profile.DeviceId,
            session.Peer.DeviceId,
            session.ConnectionId,
            session.LocalNonce,
            session.RemoteNonce,
            session.ChannelBinding.LocalFingerprint,
            session.ChannelBinding.RemoteFingerprint,
            _options.TimeProvider.GetUtcNow(),
            string.Empty);
        await SendWireAsync(
            session.ConnectionId,
            P2pMessageKinds.AuthenticatedProof,
            P2pSessionAuthentication.SignProof(RequireIdentity(), unsigned),
            ct);
    }

    private async Task ReceiveAuthenticatedProofAsync(
        TrustedSession session,
        AuthenticatedProof proof)
    {
        if (session.Authenticated)
            return;
        if (!IsValidAuthenticatedProof(session, proof))
        {
            await FailTrustedAuthenticationAsync(session);
            return;
        }

        await SendAuthenticatedProofAsync(session, _shutdown.Token);
        session.Authenticated = true;
        EndTrustedConnectionAttempt(session.ConnectionId);
        RaisePresence(session.Peer, session.ConnectionId, PeerPresenceState.Online);
    }

    private bool IsValidAuthenticatedProof(TrustedSession session, AuthenticatedProof proof)
    {
        try
        {
            var age = _options.TimeProvider.GetUtcNow() - proof.CreatedAtUtc;
            return session.RemoteNonce is not null &&
                proof.ProtocolVersion == P2pPairing.ProtocolVersion &&
                proof.DeviceId == session.Peer.DeviceId &&
                proof.RemoteDeviceId == Profile.DeviceId &&
                string.Equals(proof.ConnectionId, session.ConnectionId, StringComparison.Ordinal) &&
                string.Equals(proof.LocalNonce, session.RemoteNonce, StringComparison.Ordinal) &&
                string.Equals(proof.RemoteNonce, session.LocalNonce, StringComparison.Ordinal) &&
                string.Equals(
                    DtlsChannelBinding.NormalizeSha256(proof.LocalDtlsFingerprint),
                    session.ChannelBinding.RemoteFingerprint,
                    StringComparison.Ordinal) &&
                string.Equals(
                    DtlsChannelBinding.NormalizeSha256(proof.RemoteDtlsFingerprint),
                    session.ChannelBinding.LocalFingerprint,
                    StringComparison.Ordinal) &&
                age.Duration() <= AuthenticationMessageLifetime &&
                P2pSessionAuthentication.VerifyProof(session.Peer.PublicKeySpki, proof);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            return false;
        }
    }

    private async Task FailTrustedAuthenticationAsync(TrustedSession session)
    {
        EndTrustedConnectionAttempt(session.ConnectionId);
        _trustedSessions.Remove(session.ConnectionId);
        RaisePresence(
            session.Peer,
            session.ConnectionId,
            PeerPresenceState.DirectConnectionFailed,
            "상대 PC의 채널 결합 신원을 확인할 수 없습니다. 양쪽 PC를 최신 버전으로 업데이트하세요.");
        await _transport.CloseConnectionAsync(session.ConnectionId, _shutdown.Token);
    }

    private static bool IsValidAuthenticationNonce(string nonce)
    {
        try
        {
            return Convert.FromBase64String(nonce).Length == 32;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private Task SendWireAsync(
        string connectionId,
        string kind,
        object payload,
        CancellationToken ct) =>
        _transport.SendControlAsync(connectionId, new WireEnvelope(kind, payload), ct);

    private void FailPairing(PairingSession session, string errorMessage)
    {
        if (session.Terminal)
        {
            return;
        }
        session.Terminal = true;
        PairingUpdated?.Invoke(this, new PairingUpdatedEventArgs(
            session.RequestId,
            session.ConnectionId,
            PairingState.Failed,
            session.VerificationNumber,
            errorMessage));
    }

    private void RaisePresence(
        TrustedPeerProfile peer,
        string connectionId,
        PeerPresenceState state,
        string? errorMessage = null) =>
        PeerPresenceChanged?.Invoke(this, new PeerPresenceChangedEventArgs(
            peer,
            connectionId,
            state,
            errorMessage));

    private bool IsPeerAuthenticated(Guid deviceId) =>
        _trustedSessions.Values.Any(session =>
            session.Peer.DeviceId == deviceId && session.Authenticated);

    private PairingSession GetPairing(Guid requestId)
    {
        EnsureStarted();
        return _pairingsByRequest.TryGetValue(requestId, out var session)
            ? session
            : throw new KeyNotFoundException("연결 요청을 찾을 수 없습니다.");
    }

    private P2pIdentity RequireIdentity() =>
        _identity ?? throw new InvalidOperationException("P2P 장치 신원이 없습니다.");

    private void EnsureStarted()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_started)
        {
            throw new InvalidOperationException("P2P 세션이 시작되지 않았습니다.");
        }
    }

    private static string? ValidateDirectPath(P2pConnectionChangedEventArgs args)
    {
        var candidateError = DirectIcePolicy.ValidateCandidateType(args.LocalCandidateType ?? "") ??
            DirectIcePolicy.ValidateCandidateType(args.RemoteCandidateType ?? "");
        if (candidateError is not null)
            return candidateError;
        try
        {
            _ = DtlsChannelBinding.Create(args.LocalDtlsFingerprint!, args.RemoteDtlsFingerprint!);
            return null;
        }
        catch (ArgumentException)
        {
            return "WebRTC 연결 인증서 지문을 확인할 수 없습니다.";
        }
    }

    private static string PairingConnectionId(string code) => "pair-v3-" + code;

    private static string TrustedConnectionId(Guid local, Guid remote)
    {
        var left = local.ToString("N");
        var right = remote.ToString("N");
        return string.CompareOrdinal(left, right) < 0
            ? $"session-v3-{left}-{right}"
            : $"session-v3-{right}-{left}";
    }

    private static bool ShouldInitiate(Guid local, Guid remote) =>
        string.CompareOrdinal(local.ToString("N"), remote.ToString("N")) < 0;

    private static string RequiredString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : throw new InvalidDataException($"P2P 메시지에 {name} 값이 없습니다.");

    private sealed record WireEnvelope(string Kind, object Payload);

    private enum PairingRole
    {
        Initiator,
        Joiner
    }

    private sealed class PairingSession(
        Guid requestId,
        string connectionId,
        string code,
        PairingRole role,
        PairingHello localHello)
    {
        public Guid RequestId { get; } = requestId;
        public string ConnectionId { get; } = connectionId;
        public string Code { get; } = code;
        public PairingRole Role { get; } = role;
        public PairingHello LocalHello { get; set; } = localHello;
        public PairingHello? RemoteHello { get; set; }
        public DtlsChannelBinding? ChannelBinding { get; set; }
        public string? RemotePeerId { get; set; }
        public string? VerificationNumber { get; set; }
        public bool DirectValidated { get; set; }
        public bool? LocalApproved { get; set; }
        public bool? RemoteApproved { get; set; }
        public bool Terminal { get; set; }
    }

    private sealed class TrustedSession(
        string connectionId,
        TrustedPeerProfile peer,
        string remotePeerId,
        DtlsChannelBinding channelBinding,
        string localNonce,
        DateTimeOffset createdAtUtc)
    {
        public string ConnectionId { get; } = connectionId;
        public TrustedPeerProfile Peer { get; } = peer;
        public string RemotePeerId { get; } = remotePeerId;
        public DtlsChannelBinding ChannelBinding { get; } = channelBinding;
        public string LocalNonce { get; } = localNonce;
        public DateTimeOffset CreatedAtUtc { get; } = createdAtUtc;
        public string? RemoteNonce { get; set; }
        public bool Authenticated { get; set; }
    }
}
