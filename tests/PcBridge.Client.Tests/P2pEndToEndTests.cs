using PcBridge.Client.P2p;
using PcBridge.Client.Services;
using PcBridge.Core.Contracts;
using PcBridge.Core.P2p;
using PcBridge.Core.Portable;
using PcBridge.Core.Security;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace PcBridge.Client.Tests;

public sealed class P2pEndToEndTests
{
    [Fact]
    [Trait("Category", "Internet")]
    public async Task Two_portable_identities_pair_approve_authenticate_and_transfer_directly()
    {
        var testRoot = Path.Combine(Path.GetTempPath(), $"pcbridge-e2e-{Guid.NewGuid():N}");
        var leftPaths = PortablePaths.Create(Path.Combine(testRoot, "left"));
        var rightPaths = PortablePaths.Create(Path.Combine(testRoot, "right"));
        using var leftIdentity = P2pIdentity.Create();
        using var rightIdentity = P2pIdentity.Create();
        var leftProfile = Profile("집 PC", leftIdentity);
        var rightProfile = Profile("학원 PC", rightIdentity);

        try
        {
            await using var left = await StaSessionHost.StartAsync(leftProfile, leftPaths);
            await using var right = await StaSessionHost.StartAsync(rightProfile, rightPaths);
            var leftRequest = NewCompletionSource<PairingRequestedEventArgs>();
            var rightVerification = NewCompletionSource<string>();
            var leftTrusted = NewCompletionSource<PortableProfile>();
            var rightTrusted = NewCompletionSource<PortableProfile>();
            left.Session.PairingRequested += (_, args) => leftRequest.TrySetResult(args);
            right.Session.PairingUpdated += (_, args) =>
            {
                if (!string.IsNullOrWhiteSpace(args.VerificationNumber))
                    rightVerification.TrySetResult(args.VerificationNumber);
            };
            left.Session.ProfileChanged += (_, args) => leftTrusted.TrySetResult(args.Profile);
            right.Session.ProfileChanged += (_, args) => rightTrusted.TrySetResult(args.Profile);

            var pairing = await left.InvokeAsync(session => session.CreatePairingAsync());
            await right.InvokeAsync(session => session.JoinPairingAsync(pairing.Code));
            var request = await leftRequest.Task.WaitAsync(TimeSpan.FromSeconds(45));
            var joinerVerification = await rightVerification.Task.WaitAsync(TimeSpan.FromSeconds(45));
            Assert.Equal(request.VerificationNumber, joinerVerification);

            await left.InvokeAsync(session => session.ApprovePairingAsync(request.RequestId));
            var leftPairedProfile = await leftTrusted.Task.WaitAsync(TimeSpan.FromSeconds(45));
            var rightPairedProfile = await rightTrusted.Task.WaitAsync(TimeSpan.FromSeconds(45));
            Assert.Contains(rightProfile.DeviceId, leftPairedProfile.TrustedPeers!.Keys);
            Assert.Contains(leftProfile.DeviceId, rightPairedProfile.TrustedPeers!.Keys);

            var leftOnline = WaitForOnlineAsync(left.Session, rightProfile.DeviceId);
            var rightOnline = WaitForOnlineAsync(right.Session, leftProfile.DeviceId);
            await left.InvokeAsync(session => session.RefreshPeerAsync(rightProfile.DeviceId));
            await leftOnline.WaitAsync(TimeSpan.FromSeconds(45));
            await rightOnline.WaitAsync(TimeSpan.FromSeconds(45));

            var leftHistory = new LocalHistoryRepository(leftPaths.HistoryFile);
            var rightHistory = new LocalHistoryRepository(rightPaths.HistoryFile);
            await using var leftTransfers = new P2pTransferCoordinator(
                left.Session,
                left.Transport,
                new PartialTransferStore(leftPaths, _ => null),
                leftHistory);
            await using var rightTransfers = new P2pTransferCoordinator(
                right.Session,
                right.Transport,
                new PartialTransferStore(rightPaths, _ => null),
                rightHistory);

            const int length = 8 * 1024 * 1024;
            var expected = new byte[length];
            for (var index = 0; index < expected.Length; index++)
                expected[index] = (byte)((index * 37 + 11) % 251);
            var sourcePath = Path.Combine(leftPaths.BaseDirectory, "직접전송-8MiB.bin");
            await File.WriteAllBytesAsync(sourcePath, expected);
            var manifest = new TransferManifestDto(
                Path.GetFileName(sourcePath),
                expected.LongLength,
                Convert.ToHexString(SHA256.HashData(expected)),
                [new TransferFileDto(Path.GetFileName(sourcePath), expected.LongLength)]);
            var incomingRequest = NewCompletionSource<IncomingTransferRequestedEventArgs>();
            var leftCompleted = NewCompletionSource<P2pTransferChangedEventArgs>();
            var rightCompleted = NewCompletionSource<P2pTransferChangedEventArgs>();
            rightTransfers.IncomingTransferRequested += (_, args) => incomingRequest.TrySetResult(args);
            leftTransfers.TransferChanged += (_, args) =>
            {
                if (args.Status == P2pTransferStatus.Completed) leftCompleted.TrySetResult(args);
                if (args.Status == P2pTransferStatus.Failed)
                    leftCompleted.TrySetException(new InvalidOperationException(args.ErrorMessage));
            };
            rightTransfers.TransferChanged += (_, args) =>
            {
                if (args.Status == P2pTransferStatus.Completed) rightCompleted.TrySetResult(args);
                if (args.Status == P2pTransferStatus.Failed)
                    rightCompleted.TrySetException(new InvalidOperationException(args.ErrorMessage));
            };

            var remotePeer = leftPairedProfile.TrustedPeers![rightProfile.DeviceId];
            var handle = await leftTransfers.OfferAsync(
                remotePeer,
                new PreparedPayload(sourcePath, manifest, false));
            var incoming = await incomingRequest.Task.WaitAsync(TimeSpan.FromSeconds(45));
            Assert.Equal(handle.TransferId, incoming.Offer.TransferId);

            await rightTransfers.AcceptAsync(handle.TransferId);
            var receiveResult = await rightCompleted.Task.WaitAsync(TimeSpan.FromSeconds(90));
            await leftCompleted.Task.WaitAsync(TimeSpan.FromSeconds(90));

            Assert.NotNull(receiveResult.FinalPath);
            Assert.Equal(
                SHA256.HashData(expected),
                SHA256.HashData(await File.ReadAllBytesAsync(receiveResult.FinalPath)));
            Assert.Single(await leftHistory.LoadAsync());
            Assert.Single(await rightHistory.LoadAsync());
            Assert.Equal("Completed", (await leftHistory.LoadAsync())[0].Status);
            Assert.Equal("Completed", (await rightHistory.LoadAsync())[0].Status);
        }
        finally
        {
            await DeleteWebViewDataEventuallyAsync(testRoot);
        }
    }

    [Fact]
    [Trait("Category", "Internet")]
    public async Task Trusted_portables_started_at_different_times_authenticate_both_sides()
    {
        var testRoot = Path.Combine(Path.GetTempPath(), $"pcbridge-staggered-{Guid.NewGuid():N}");
        var leftPaths = PortablePaths.Create(Path.Combine(testRoot, "left"));
        var rightPaths = PortablePaths.Create(Path.Combine(testRoot, "right"));
        using var leftIdentity = P2pIdentity.Create();
        using var rightIdentity = P2pIdentity.Create();
        var leftBase = Profile("집 PC", leftIdentity);
        var rightBase = Profile("학원 PC", rightIdentity);
        var leftProfile = leftBase with
        {
            TrustedPeers = new Dictionary<Guid, TrustedPeerProfile>
            {
                [rightBase.DeviceId] = Trusted(rightBase, rightIdentity)
            }
        };
        var rightProfile = rightBase with
        {
            TrustedPeers = new Dictionary<Guid, TrustedPeerProfile>
            {
                [leftBase.DeviceId] = Trusted(leftBase, leftIdentity)
            }
        };
        StaSessionHost? left = null;
        StaSessionHost? right = null;
        var connectionTrace = new ConcurrentQueue<string>();

        try
        {
            var leftInitiates = string.CompareOrdinal(
                leftProfile.DeviceId.ToString("N"),
                rightProfile.DeviceId.ToString("N")) < 0;
            if (leftInitiates)
            {
                left = await StaSessionHost.StartAsync(leftProfile, leftPaths, autoConnectTrustedPeers: true);
                CaptureConnectionTrace(left, "left", connectionTrace);
                await Task.Delay(1_500);
                right = await StaSessionHost.StartAsync(rightProfile, rightPaths, autoConnectTrustedPeers: true);
                CaptureConnectionTrace(right, "right", connectionTrace);
            }
            else
            {
                right = await StaSessionHost.StartAsync(rightProfile, rightPaths, autoConnectTrustedPeers: true);
                CaptureConnectionTrace(right, "right", connectionTrace);
                await Task.Delay(1_500);
                left = await StaSessionHost.StartAsync(leftProfile, leftPaths, autoConnectTrustedPeers: true);
                CaptureConnectionTrace(left, "left", connectionTrace);
            }

            await WaitForMutualAuthenticationAsync(
                left,
                right,
                leftProfile.DeviceId,
                rightProfile.DeviceId,
                connectionTrace);
        }
        finally
        {
            if (right is not null) await right.DisposeAsync();
            if (left is not null) await left.DisposeAsync();
            await DeleteWebViewDataEventuallyAsync(testRoot);
        }
    }

    [Fact]
    [Trait("Category", "Internet")]
    public async Task Trusted_portable_reconnects_after_the_remote_app_locks_and_unlocks()
    {
        var testRoot = Path.Combine(Path.GetTempPath(), $"pcbridge-restart-{Guid.NewGuid():N}");
        var leftPaths = PortablePaths.Create(Path.Combine(testRoot, "left"));
        var rightPaths = PortablePaths.Create(Path.Combine(testRoot, "right"));
        using var leftIdentity = P2pIdentity.Create();
        using var rightIdentity = P2pIdentity.Create();
        var leftBase = Profile("집 PC", leftIdentity) with
        {
            DeviceId = Guid.Parse("00000000-0000-0000-0000-000000000001")
        };
        var rightBase = Profile("학원 PC", rightIdentity) with
        {
            DeviceId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff")
        };
        var leftProfile = leftBase with
        {
            TrustedPeers = new Dictionary<Guid, TrustedPeerProfile>
            {
                [rightBase.DeviceId] = Trusted(rightBase, rightIdentity)
            }
        };
        var rightProfile = rightBase with
        {
            TrustedPeers = new Dictionary<Guid, TrustedPeerProfile>
            {
                [leftBase.DeviceId] = Trusted(leftBase, leftIdentity)
            }
        };
        StaSessionHost? left = null;
        StaSessionHost? right = null;

        try
        {
            left = await StaSessionHost.StartAsync(leftProfile, leftPaths, autoConnectTrustedPeers: true);
            right = await StaSessionHost.StartAsync(rightProfile, rightPaths, autoConnectTrustedPeers: true);
            await WaitForMutualAuthenticationAsync(
                left,
                right,
                leftProfile.DeviceId,
                rightProfile.DeviceId);

            await right.DisposeAsync();
            right = null;
            right = await StaSessionHost.StartAsync(rightProfile, rightPaths, autoConnectTrustedPeers: true);

            await WaitForMutualAuthenticationAsync(
                left,
                right,
                leftProfile.DeviceId,
                rightProfile.DeviceId);
        }
        finally
        {
            if (right is not null) await right.DisposeAsync();
            if (left is not null) await left.DisposeAsync();
            await DeleteWebViewDataEventuallyAsync(testRoot);
        }
    }

    [Fact]
    [Trait("Category", "Internet")]
    public async Task Trusted_profiles_reloaded_from_two_vaults_reconnect_and_transfer_in_both_directions()
    {
        var testRoot = Path.Combine(Path.GetTempPath(), $"pcbridge-cold-vault-{Guid.NewGuid():N}");
        var leftPaths = PortablePaths.Create(Path.Combine(testRoot, "left"));
        var rightPaths = PortablePaths.Create(Path.Combine(testRoot, "right"));
        using var leftIdentity = P2pIdentity.Create();
        using var rightIdentity = P2pIdentity.Create();
        var leftBase = Profile("집 PC", leftIdentity);
        var rightBase = Profile("학원 PC", rightIdentity);
        const string leftPin = "12345678";
        const string rightPin = "87654321";
        PortableProfile leftPairedProfile;
        PortableProfile rightPairedProfile;

        try
        {
            await using (var left = await StaSessionHost.StartAsync(leftBase, leftPaths))
            await using (var right = await StaSessionHost.StartAsync(rightBase, rightPaths))
            {
                var requestReady = NewCompletionSource<PairingRequestedEventArgs>();
                var leftTrusted = NewCompletionSource<PortableProfile>();
                var rightTrusted = NewCompletionSource<PortableProfile>();
                left.Session.PairingRequested += (_, args) => requestReady.TrySetResult(args);
                left.Session.ProfileChanged += (_, args) => leftTrusted.TrySetResult(args.Profile);
                right.Session.ProfileChanged += (_, args) => rightTrusted.TrySetResult(args.Profile);

                var pairing = await left.InvokeAsync(session => session.CreatePairingAsync());
                await right.InvokeAsync(session => session.JoinPairingAsync(pairing.Code));
                var request = await requestReady.Task.WaitAsync(TimeSpan.FromSeconds(45));
                await left.InvokeAsync(session => session.ApprovePairingAsync(request.RequestId));
                leftPairedProfile = await leftTrusted.Task.WaitAsync(TimeSpan.FromSeconds(45));
                rightPairedProfile = await rightTrusted.Task.WaitAsync(TimeSpan.FromSeconds(45));

                await PortableVault.CreateAsync(leftPaths.VaultFile, leftPin, leftPairedProfile);
                await PortableVault.CreateAsync(rightPaths.VaultFile, rightPin, rightPairedProfile);
            }

            var leftReloaded = await PortableVault.UnlockAsync(leftPaths.VaultFile, leftPin);
            var rightReloaded = await PortableVault.UnlockAsync(rightPaths.VaultFile, rightPin);
            Assert.Contains(rightReloaded.DeviceId, leftReloaded.TrustedPeers!.Keys);
            Assert.Contains(leftReloaded.DeviceId, rightReloaded.TrustedPeers!.Keys);

            await using var restartedLeft = await StaSessionHost.StartAsync(
                leftReloaded,
                leftPaths,
                autoConnectTrustedPeers: true);
            await Task.Delay(750);
            await using var restartedRight = await StaSessionHost.StartAsync(
                rightReloaded,
                rightPaths,
                autoConnectTrustedPeers: true);
            await WaitForMutualAuthenticationAsync(
                restartedLeft,
                restartedRight,
                leftReloaded.DeviceId,
                rightReloaded.DeviceId);

            await using var leftTransfers = new P2pTransferCoordinator(
                restartedLeft.Session,
                restartedLeft.Transport,
                new PartialTransferStore(leftPaths, _ => null),
                new LocalHistoryRepository(leftPaths.HistoryFile));
            await using var rightTransfers = new P2pTransferCoordinator(
                restartedRight.Session,
                restartedRight.Transport,
                new PartialTransferStore(rightPaths, _ => null),
                new LocalHistoryRepository(rightPaths.HistoryFile));

            await TransferAndVerifyAsync(
                leftTransfers,
                rightTransfers,
                leftReloaded,
                rightReloaded,
                leftPaths,
                "집에서-학원으로.bin",
                512 * 1024);
            await TransferAndVerifyAsync(
                rightTransfers,
                leftTransfers,
                rightReloaded,
                leftReloaded,
                rightPaths,
                "학원에서-집으로.bin",
                768 * 1024);
            await TransferAndVerifyAsync(
                leftTransfers,
                rightTransfers,
                leftReloaded,
                rightReloaded,
                leftPaths,
                "빈파일.txt",
                0);
        }
        finally
        {
            await DeleteWebViewDataEventuallyAsync(testRoot);
        }
    }

    private static async Task TransferAndVerifyAsync(
        P2pTransferCoordinator sender,
        P2pTransferCoordinator receiver,
        PortableProfile senderProfile,
        PortableProfile receiverProfile,
        PortablePaths senderPaths,
        string fileName,
        int length)
    {
        var expected = new byte[length];
        for (var index = 0; index < expected.Length; index++)
            expected[index] = (byte)((index * 43 + length) % 251);
        var sourcePath = Path.Combine(senderPaths.BaseDirectory, fileName);
        await File.WriteAllBytesAsync(sourcePath, expected);
        var manifest = new TransferManifestDto(
            fileName,
            expected.LongLength,
            Convert.ToHexString(SHA256.HashData(expected)),
            [new TransferFileDto(fileName, expected.LongLength)]);
        var incomingRequest = NewCompletionSource<IncomingTransferRequestedEventArgs>();
        var senderCompleted = NewCompletionSource<P2pTransferChangedEventArgs>();
        var receiverCompleted = NewCompletionSource<P2pTransferChangedEventArgs>();
        receiver.IncomingTransferRequested += OnIncoming;
        sender.TransferChanged += OnSenderChanged;
        receiver.TransferChanged += OnReceiverChanged;
        try
        {
            var remotePeer = senderProfile.TrustedPeers![receiverProfile.DeviceId];
            var handle = await sender.OfferAsync(
                remotePeer,
                new PreparedPayload(sourcePath, manifest, false));
            var incoming = await incomingRequest.Task.WaitAsync(TimeSpan.FromSeconds(45));
            Assert.Equal(handle.TransferId, incoming.Offer.TransferId);

            await receiver.AcceptAsync(handle.TransferId);
            var receiveResult = await receiverCompleted.Task.WaitAsync(TimeSpan.FromSeconds(90));
            await senderCompleted.Task.WaitAsync(TimeSpan.FromSeconds(90));

            Assert.NotNull(receiveResult.FinalPath);
            Assert.Equal(
                SHA256.HashData(expected),
                SHA256.HashData(await File.ReadAllBytesAsync(receiveResult.FinalPath)));
        }
        finally
        {
            receiver.IncomingTransferRequested -= OnIncoming;
            sender.TransferChanged -= OnSenderChanged;
            receiver.TransferChanged -= OnReceiverChanged;
        }

        void OnIncoming(object? _, IncomingTransferRequestedEventArgs args) =>
            incomingRequest.TrySetResult(args);

        void OnSenderChanged(object? _, P2pTransferChangedEventArgs args)
        {
            if (args.Status == P2pTransferStatus.Completed) senderCompleted.TrySetResult(args);
            if (args.Status == P2pTransferStatus.Failed)
                senderCompleted.TrySetException(new InvalidOperationException(args.ErrorMessage));
        }

        void OnReceiverChanged(object? _, P2pTransferChangedEventArgs args)
        {
            if (args.Status == P2pTransferStatus.Completed) receiverCompleted.TrySetResult(args);
            if (args.Status == P2pTransferStatus.Failed)
                receiverCompleted.TrySetException(new InvalidOperationException(args.ErrorMessage));
        }
    }

    private static TrustedPeerProfile Trusted(PortableProfile profile, P2pIdentity identity) =>
        new(
            profile.DeviceId,
            profile.DisplayName,
            "REMOTE-PC",
            identity.Profile.PublicKeySpki,
            identity.Profile.StablePeerId);

    private static async Task WaitForMutualAuthenticationAsync(
        StaSessionHost left,
        StaSessionHost right,
        Guid leftDeviceId,
        Guid rightDeviceId,
        ConcurrentQueue<string>? connectionTrace = null)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(45);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var leftAuthenticated = await left.InvokeAsync(session => Task.FromResult(
                session.TryGetAuthenticatedConnection(rightDeviceId, out _)));
            var rightAuthenticated = await right.InvokeAsync(session => Task.FromResult(
                session.TryGetAuthenticatedConnection(leftDeviceId, out _)));
            if (leftAuthenticated && rightAuthenticated)
            {
                return;
            }
            await Task.Delay(250);
        }

        var trace = connectionTrace is null
            ? string.Empty
            : $" 연결 추적: {string.Join(" | ", connectionTrace)}";
        Assert.Fail($"서로 늦게 실행된 두 포터블 장치가 45초 안에 양방향 인증되지 않았습니다.{trace}");
    }

    private static void CaptureConnectionTrace(
        StaSessionHost host,
        string label,
        ConcurrentQueue<string> trace)
    {
        host.Transport.ConnectionChanged += (_, args) => trace.Enqueue(
            $"{label}:transport:{args.State}:{args.RemotePeerId}:{args.ErrorMessage}");
        host.Session.PeerPresenceChanged += (_, args) => trace.Enqueue(
            $"{label}:presence:{args.State}:{args.ErrorMessage}");
    }

    private static async Task DeleteWebViewDataEventuallyAsync(string testRoot)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                if (Directory.Exists(testRoot)) Directory.Delete(testRoot, recursive: true);
                return;
            }
            catch (IOException) when (attempt < 19)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Task.Delay(250);
            }
        }
    }

    private static Task WaitForOnlineAsync(P2pSessionCoordinator session, Guid peerDeviceId)
    {
        var completion = NewCompletionSource<bool>();
        session.PeerPresenceChanged += (_, args) =>
        {
            if (args.Peer.DeviceId == peerDeviceId && args.State == PeerPresenceState.Online)
                completion.TrySetResult(true);
            if (args.Peer.DeviceId == peerDeviceId && args.State == PeerPresenceState.DirectConnectionFailed)
                completion.TrySetException(new InvalidOperationException(args.ErrorMessage));
        };
        return completion.Task;
    }

    private static PortableProfile Profile(string name, P2pIdentity identity)
    {
        var profile = new PortableProfile(
            Guid.NewGuid(),
            Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            name,
            string.Empty,
            false,
            false,
            P2pIdentity: identity.Profile,
            TrustedPeers: new Dictionary<Guid, TrustedPeerProfile>(),
            P2pSettings: new P2pSettings(PortableProfileMigrator.DefaultSignalServerUrl));
        return ConnectionSpaceProfiles.CreateOwnedSpace(profile, $"{name} 연결 공간");
    }

    private static TaskCompletionSource<T> NewCompletionSource<T>() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class StaSessionHost : IAsyncDisposable
    {
        private readonly Thread _thread;
        private readonly Form _form;
        private readonly TaskCompletionSource<bool> _stopped;

        private StaSessionHost(
            Thread thread,
            Form form,
            WebView2P2pTransport transport,
            P2pSessionCoordinator session,
            TaskCompletionSource<bool> stopped)
        {
            _thread = thread;
            _form = form;
            Transport = transport;
            Session = session;
            _stopped = stopped;
        }

        public WebView2P2pTransport Transport { get; }
        public P2pSessionCoordinator Session { get; }

        public static async Task<StaSessionHost> StartAsync(
            PortableProfile profile,
            PortablePaths paths,
            bool autoConnectTrustedPeers = false)
        {
            var started = NewCompletionSource<StaSessionHost>();
            var stopped = NewCompletionSource<bool>();
            var thread = new Thread(() => RunMessageLoop(
                profile,
                paths,
                autoConnectTrustedPeers,
                started,
                stopped))
            {
                IsBackground = true,
                Name = $"PCBridge E2E {profile.DisplayName}"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }

        public Task<T> InvokeAsync<T>(Func<P2pSessionCoordinator, Task<T>> action)
        {
            var completion = NewCompletionSource<T>();
            _form.BeginInvoke(new Action(async () =>
            {
                try { completion.TrySetResult(await action(Session)); }
                catch (Exception exception) { completion.TrySetException(exception); }
            }));
            return completion.Task;
        }

        public Task InvokeAsync(Func<P2pSessionCoordinator, Task> action)
        {
            var completion = NewCompletionSource<bool>();
            _form.BeginInvoke(new Action(async () =>
            {
                try
                {
                    await action(Session);
                    completion.TrySetResult(true);
                }
                catch (Exception exception)
                {
                    completion.TrySetException(exception);
                }
            }));
            return completion.Task;
        }

        public async ValueTask DisposeAsync()
        {
            if (_form.IsDisposed) return;
            _form.BeginInvoke(new Action(async () =>
            {
                try { await Session.DisposeAsync(); }
                finally { _form.Close(); }
            }));
            await _stopped.Task.WaitAsync(TimeSpan.FromSeconds(15));
            _thread.Join(TimeSpan.FromSeconds(2));
        }

        private static void RunMessageLoop(
            PortableProfile profile,
            PortablePaths paths,
            bool autoConnectTrustedPeers,
            TaskCompletionSource<StaSessionHost> started,
            TaskCompletionSource<bool> stopped)
        {
            using var form = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                Location = new System.Drawing.Point(-32000, -32000),
                ShowInTaskbar = false,
                Size = new System.Drawing.Size(1, 1),
                StartPosition = FormStartPosition.Manual
            };
            form.Load += async (_, _) =>
            {
                try
                {
                    var transport = new WebView2P2pTransport();
                    var transportOptions = P2pTransportOptions.Default with
                    {
                        UserDataDirectory = paths.WebViewDataDirectory
                    };
                    var session = new P2pSessionCoordinator(
                        transport,
                        P2pSessionCoordinatorOptions.Default with
                        {
                            TransportOptions = transportOptions,
                            AutoConnectTrustedPeers = autoConnectTrustedPeers
                        });
                    await session.StartAsync(profile, form.Handle);
                    started.TrySetResult(new StaSessionHost(
                        Thread.CurrentThread,
                        form,
                        transport,
                        session,
                        stopped));
                }
                catch (Exception exception)
                {
                    started.TrySetException(exception);
                    form.Close();
                }
            };
            try { System.Windows.Forms.Application.Run(form); }
            finally { stopped.TrySetResult(true); }
        }
    }
}
