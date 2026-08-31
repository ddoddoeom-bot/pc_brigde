using PcBridge.Client.P2p;
using Microsoft.Web.WebView2.Core;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace PcBridge.Client.Tests;

public sealed class P2pEngineSecurityTests
{
    private const string ApprovedEngineSha256 =
        "EA1B9038616901D6B7193B55A48276EC070FD2ADC304115A7830433CDD06C33C";
    private const string ApprovedPeerJsSha256 =
        "7604D8C31BEC4F134B0D15C2D80B1D095EA18AF005354F439F14291FCD7B4168";

    [Fact]
    public async Task Embedded_engine_assets_are_materialized_with_approved_hashes()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"pcbridge-engine-{Guid.NewGuid():N}");
        try
        {
            var assets = await P2pEngineAssetProvider.PrepareAsync(directory);

            Assert.Equal(ApprovedEngineSha256, await Sha256Async(assets.EngineHtmlPath));
            Assert.Equal(ApprovedPeerJsSha256, await Sha256Async(assets.PeerJsPath));
            Assert.StartsWith(Path.GetFullPath(directory), assets.EngineHtmlPath, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            TryDeleteTestDirectory(directory);
        }
    }

    [Fact]
    public async Task Materialization_repairs_a_tampered_engine_before_it_can_be_loaded()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"pcbridge-engine-tamper-{Guid.NewGuid():N}");
        try
        {
            var first = await P2pEngineAssetProvider.PrepareAsync(directory);
            await File.WriteAllTextAsync(first.EngineHtmlPath, "<script>stolen()</script>");

            var repaired = await P2pEngineAssetProvider.PrepareAsync(directory);

            Assert.Equal(ApprovedEngineSha256, await Sha256Async(repaired.EngineHtmlPath));
            Assert.DoesNotContain("stolen", await File.ReadAllTextAsync(repaired.EngineHtmlPath), StringComparison.Ordinal);
        }
        finally
        {
            TryDeleteTestDirectory(directory);
        }
    }

    [Theory]
    [InlineData("https://evil.example/engine.html")]
    [InlineData("file:///C:/Temp/engine.html")]
    [InlineData("")]
    public void Web_messages_are_accepted_only_from_the_exact_prepared_engine(string source)
    {
        var expected = new Uri("file:///C:/PCBridge/engine/engine.html");

        Assert.False(P2pEngineOriginPolicy.IsAllowed(expected, source));
        Assert.True(P2pEngineOriginPolicy.IsAllowed(expected, expected.AbsoluteUri));
    }

    [Fact]
    public void Engine_content_security_policy_allows_only_the_current_inline_engine_script()
    {
        var root = FindWorkspaceRoot();
        var engine = File.ReadAllText(Path.Combine(
            root,
            "src",
            "PcBridge.Client",
            "P2pAssets",
            "engine.html"));
        var scriptStart = engine.IndexOf("<script>", StringComparison.Ordinal) + "<script>".Length;
        var scriptEnd = engine.IndexOf("</script>", scriptStart, StringComparison.Ordinal);
        Assert.True(scriptStart >= "<script>".Length && scriptEnd > scriptStart);
        var inlineScript = engine[scriptStart..scriptEnd]
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        var expectedHash = Convert.ToBase64String(SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(inlineScript)));

        Assert.Contains($"'sha256-{expectedHash}'", engine, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Transport_rejects_turn_configuration_before_creating_a_controller()
    {
        await using var transport = new WebView2P2pTransport();
        var options = P2pTransportOptions.Default with
        {
            IceServerUrls = ["turn:turn.example.com"]
        };

        var error = await Assert.ThrowsAsync<ArgumentException>(() =>
            transport.StartAsync(nint.Zero, options));

        Assert.Contains("STUN", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Transport_rejects_unapproved_signal_host_before_creating_a_controller()
    {
        await using var transport = new WebView2P2pTransport();
        var options = P2pTransportOptions.Default with
        {
            SignalHost = "relay.example.com"
        };

        var error = await Assert.ThrowsAsync<ArgumentException>(() =>
            transport.StartAsync(nint.Zero, options));

        Assert.Contains("0.peerjs.com", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Real_engine_starts_hidden_and_cancels_external_navigation()
    {
        var userDataDirectory = Path.Combine(
            Path.GetTempPath(),
            $"pcbridge-webview-test-{Guid.NewGuid():N}");
        var options = P2pTransportOptions.Default with
        {
            UserDataDirectory = userDataDirectory
        };

        try
        {
            await using var host = await StaTransportHost.StartAsync(options);

            var result = await host.AttemptNavigationAsync("https://example.com/");

            Assert.True(result.Cancelled);
            Assert.StartsWith(new Uri(userDataDirectory).AbsoluteUri, result.CurrentSource, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            TryDeleteTestDirectory(userDataDirectory);
        }
    }

    [Fact]
    [Trait("Category", "Internet")]
    public async Task Peerjs_cloud_negotiates_a_direct_non_relay_path_and_preserves_bytes()
    {
        var leftDataDirectory = Path.Combine(
            Path.GetTempPath(),
            $"pcbridge-webview-left-{Guid.NewGuid():N}");
        var rightDataDirectory = Path.Combine(
            Path.GetTempPath(),
            $"pcbridge-webview-right-{Guid.NewGuid():N}");
        var leftOptions = P2pTransportOptions.Default with
        {
            UserDataDirectory = leftDataDirectory
        };
        var rightOptions = P2pTransportOptions.Default with
        {
            UserDataDirectory = rightDataDirectory
        };

        try
        {
            await using var left = await StaTransportHost.StartAsync(leftOptions);
            await using var right = await StaTransportHost.StartAsync(rightOptions);
            var leftPeerId = $"pcbridge-test-{Guid.NewGuid():N}";
            var rightPeerId = $"pcbridge-test-{Guid.NewGuid():N}";
            await left.Transport.RegisterPeerAsync(leftPeerId);
            await right.Transport.RegisterPeerAsync(rightPeerId);

            var connectionId = Guid.NewGuid().ToString("N");
            var leftConnected = WaitForConnectedAsync(left.Transport, connectionId);
            var rightConnected = WaitForConnectedAsync(right.Transport, connectionId);
            await left.Transport.ConnectAsync(connectionId, rightPeerId);
            var leftPath = await leftConnected.WaitAsync(TimeSpan.FromSeconds(45));
            var rightPath = await rightConnected.WaitAsync(TimeSpan.FromSeconds(45));

            AssertDirect(leftPath);
            AssertDirect(rightPath);
            Assert.Equal(leftPath.LocalDtlsFingerprint, rightPath.RemoteDtlsFingerprint);
            Assert.Equal(leftPath.RemoteDtlsFingerprint, rightPath.LocalDtlsFingerprint);

            const int length = 1024 * 1024;
            var expected = new byte[length];
            for (var index = 0; index < expected.Length; index++)
            {
                expected[index] = (byte)((index * 31 + 17) % 251);
            }

            var received = new byte[length];
            var receivedBytes = 0;
            var transferId = Guid.NewGuid();
            var receivedAll = NewCompletionSource<bool>();
            right.Transport.ChunkReceived += (_, args) =>
            {
                if (args.TransferId != transferId)
                {
                    return;
                }

                args.Data.Span.CopyTo(received.AsSpan(checked((int)args.Offset)));
                receivedBytes += args.Data.Length;
                if (receivedBytes == received.Length)
                {
                    receivedAll.TrySetResult(true);
                }
            };

            long sequence = 0;
            for (var offset = 0; offset < expected.Length; offset += 64 * 1024)
            {
                var count = Math.Min(64 * 1024, expected.Length - offset);
                await left.Transport.SendChunkAsync(
                    connectionId,
                    transferId,
                    sequence++,
                    offset,
                    expected.AsMemory(offset, count));
            }

            await receivedAll.Task.WaitAsync(TimeSpan.FromSeconds(45));
            Assert.Equal(SHA256.HashData(expected), SHA256.HashData(received));
        }
        finally
        {
            TryDeleteTestDirectory(leftDataDirectory);
            TryDeleteTestDirectory(rightDataDirectory);
        }
    }

    [Fact]
    [Trait("Category", "Internet")]
    public async Task Unavailable_peer_failure_releases_the_connection_id_for_retry()
    {
        var leftDataDirectory = Path.Combine(
            Path.GetTempPath(),
            $"pcbridge-webview-retry-left-{Guid.NewGuid():N}");
        var rightDataDirectory = Path.Combine(
            Path.GetTempPath(),
            $"pcbridge-webview-retry-right-{Guid.NewGuid():N}");
        var leftOptions = P2pTransportOptions.Default with
        {
            UserDataDirectory = leftDataDirectory
        };
        var rightOptions = P2pTransportOptions.Default with
        {
            UserDataDirectory = rightDataDirectory
        };

        try
        {
            await using var left = await StaTransportHost.StartAsync(leftOptions);
            var leftPeerId = $"pcbridge-retry-left-{Guid.NewGuid():N}";
            var rightPeerId = $"pcbridge-retry-right-{Guid.NewGuid():N}";
            await left.Transport.RegisterPeerAsync(leftPeerId);
            var connectionId = Guid.NewGuid().ToString("N");
            var firstFailure = WaitForFailedAsync(left.Transport, connectionId);

            await left.Transport.ConnectAsync(connectionId, rightPeerId);
            var failure = await firstFailure.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.Equal(
                "상대 PC가 아직 온라인이 아닙니다. 자동으로 다시 탐색합니다.",
                failure.ErrorMessage);

            await using var right = await StaTransportHost.StartAsync(rightOptions);
            await right.Transport.RegisterPeerAsync(rightPeerId);
            var leftConnected = WaitForConnectedAsync(left.Transport, connectionId);
            var rightConnected = WaitForConnectedAsync(right.Transport, connectionId);

            await left.Transport.ConnectAsync(connectionId, rightPeerId);

            AssertDirect(await leftConnected.WaitAsync(TimeSpan.FromSeconds(45)));
            AssertDirect(await rightConnected.WaitAsync(TimeSpan.FromSeconds(45)));
        }
        finally
        {
            TryDeleteTestDirectory(leftDataDirectory);
            TryDeleteTestDirectory(rightDataDirectory);
        }
    }

    [Fact]
    [Trait("Category", "Internet")]
    public async Task Simultaneous_connects_with_the_same_connection_id_converge_on_one_direct_path()
    {
        var testId = Guid.NewGuid().ToString("N");
        var leftDataDirectory = Path.Combine(Path.GetTempPath(), $"pcbridge-collision-left-{testId}");
        var rightDataDirectory = Path.Combine(Path.GetTempPath(), $"pcbridge-collision-right-{testId}");
        var leftOptions = P2pTransportOptions.Default with { UserDataDirectory = leftDataDirectory };
        var rightOptions = P2pTransportOptions.Default with { UserDataDirectory = rightDataDirectory };

        try
        {
            await using var left = await StaTransportHost.StartAsync(leftOptions);
            await using var right = await StaTransportHost.StartAsync(rightOptions);
            var leftPeerId = $"pcbridge-collision-a-{testId}";
            var rightPeerId = $"pcbridge-collision-b-{testId}";
            await left.Transport.RegisterPeerAsync(leftPeerId);
            await right.Transport.RegisterPeerAsync(rightPeerId);
            var connectionId = $"collision-{testId}";
            var leftConnected = WaitForConnectedAsync(left.Transport, connectionId);
            var rightConnected = WaitForConnectedAsync(right.Transport, connectionId);

            await Task.WhenAll(
                left.Transport.ConnectAsync(connectionId, rightPeerId),
                right.Transport.ConnectAsync(connectionId, leftPeerId));

            AssertDirect(await leftConnected.WaitAsync(TimeSpan.FromSeconds(30)));
            AssertDirect(await rightConnected.WaitAsync(TimeSpan.FromSeconds(30)));
        }
        finally
        {
            TryDeleteTestDirectory(leftDataDirectory);
            TryDeleteTestDirectory(rightDataDirectory);
        }
    }

    private static Task<P2pConnectionChangedEventArgs> WaitForConnectedAsync(
        WebView2P2pTransport transport,
        string connectionId)
    {
        var completion = NewCompletionSource<P2pConnectionChangedEventArgs>();
        transport.ConnectionChanged += (_, args) =>
        {
            if (args.ConnectionId != connectionId)
            {
                return;
            }

            if (args.State == P2pConnectionState.Connected)
            {
                completion.TrySetResult(args);
            }
            else if (args.State == P2pConnectionState.Failed)
            {
                completion.TrySetException(new InvalidOperationException(args.ErrorMessage));
            }
        };
        return completion.Task;
    }

    private static Task<P2pConnectionChangedEventArgs> WaitForFailedAsync(
        WebView2P2pTransport transport,
        string connectionId)
    {
        var completion = NewCompletionSource<P2pConnectionChangedEventArgs>();
        transport.ConnectionChanged += (_, args) =>
        {
            if (args.ConnectionId == connectionId && args.State == P2pConnectionState.Failed)
            {
                completion.TrySetResult(args);
            }
        };
        return completion.Task;
    }

    private static void AssertDirect(P2pConnectionChangedEventArgs path)
    {
        Assert.NotNull(path.LocalCandidateType);
        Assert.NotNull(path.RemoteCandidateType);
        Assert.NotEqual("relay", path.LocalCandidateType);
        Assert.NotEqual("relay", path.RemoteCandidateType);
        Assert.NotNull(path.LocalDtlsFingerprint);
        Assert.NotNull(path.RemoteDtlsFingerprint);
        _ = PcBridge.Core.P2p.DtlsChannelBinding.Create(
            path.LocalDtlsFingerprint,
            path.RemoteDtlsFingerprint);
    }

    private static void TryDeleteTestDirectory(string path)
    {
        if (!Directory.Exists(path))
        {
            return;
        }

        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
            // WebView2 can retain a transient lock after controller shutdown.
        }
        catch (UnauthorizedAccessException)
        {
            // Cleanup is best-effort for this test-owned directory.
        }
    }

    private static TaskCompletionSource<T> NewCompletionSource<T>() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static string FindWorkspaceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PcBridge.slnx"))) return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("PC Bridge 작업 폴더를 찾을 수 없습니다.");
    }

    private static async Task<string> Sha256Async(string path)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream));
    }

    private sealed class StaTransportHost : IAsyncDisposable
    {
        private readonly Thread _thread;
        private readonly Form _form;
        private readonly WebView2P2pTransport _transport;
        private readonly CoreWebView2 _webView;
        private readonly TaskCompletionSource<bool> _stopped;

        public WebView2P2pTransport Transport => _transport;

        private StaTransportHost(
            Thread thread,
            Form form,
            WebView2P2pTransport transport,
            CoreWebView2 webView,
            TaskCompletionSource<bool> stopped)
        {
            _thread = thread;
            _form = form;
            _transport = transport;
            _webView = webView;
            _stopped = stopped;
        }

        public static async Task<StaTransportHost> StartAsync(P2pTransportOptions options)
        {
            var started = NewCompletionSource<StaTransportHost>();
            var stopped = NewCompletionSource<bool>();
            var thread = new Thread(() => RunMessageLoop(options, started, stopped))
            {
                IsBackground = true,
                Name = "PCBridge WebView2 test host"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }

        public async Task<(bool Cancelled, string CurrentSource)> AttemptNavigationAsync(string uri)
        {
            var completion = NewCompletionSource<(bool, string)>();
            _form.BeginInvoke(new Action(() =>
            {
                EventHandler<CoreWebView2NavigationStartingEventArgs>? handler = null;
                handler = (_, args) =>
                {
                    if (!string.Equals(args.Uri, uri, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    _webView.NavigationStarting -= handler;
                    var cancelled = args.Cancel;
                    _form.BeginInvoke(new Action(() =>
                        completion.TrySetResult((cancelled, _webView.Source))));
                };
                _webView.NavigationStarting += handler;
                _webView.Navigate(uri);
            }));
            return await completion.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }

        public async ValueTask DisposeAsync()
        {
            if (_form.IsDisposed)
            {
                return;
            }

            _form.BeginInvoke(new Action(async () =>
            {
                try
                {
                    await _transport.DisposeAsync();
                }
                finally
                {
                    _form.Close();
                }
            }));
            await _stopped.Task.WaitAsync(TimeSpan.FromSeconds(15));
            _thread.Join(TimeSpan.FromSeconds(2));
        }

        private static void RunMessageLoop(
            P2pTransportOptions options,
            TaskCompletionSource<StaTransportHost> started,
            TaskCompletionSource<bool> stopped)
        {
            WebView2P2pTransport? transport = null;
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
                    transport = new WebView2P2pTransport();
                    await transport.StartAsync(form.Handle, options);
                    var field = typeof(WebView2P2pTransport).GetField(
                        "_webView",
                        BindingFlags.Instance | BindingFlags.NonPublic)
                        ?? throw new InvalidOperationException("WebView2 필드를 찾을 수 없습니다.");
                    var webView = (CoreWebView2?)field.GetValue(transport)
                        ?? throw new InvalidOperationException("WebView2가 초기화되지 않았습니다.");
                    started.TrySetResult(new StaTransportHost(
                        Thread.CurrentThread,
                        form,
                        transport,
                        webView,
                        stopped));
                }
                catch (Exception exception)
                {
                    started.TrySetException(exception);
                    form.Close();
                }
            };

            try
            {
                System.Windows.Forms.Application.Run(form);
            }
            finally
            {
                if (!started.Task.IsCompleted)
                {
                    started.TrySetException(new InvalidOperationException("WebView2 테스트 창이 종료되었습니다."));
                }
                stopped.TrySetResult(true);
            }
        }

        private static TaskCompletionSource<T> NewCompletionSource<T>() =>
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
