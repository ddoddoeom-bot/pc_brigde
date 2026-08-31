using Microsoft.Web.WebView2.Core;
using PcBridge.Core.P2p;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace PcBridge.Client.P2p;

public sealed class WebView2P2pTransport : IP2pTransport
{
    private const int ReceiveSlotCount = 4;
    private const int ChunkCapacity = 64 * 1024;
    private static readonly TimeSpan EngineTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(30);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly object _sync = new();
    private readonly Dictionary<string, TaskCompletionSource<bool>> _pendingCommands = [];
    private readonly Dictionary<int, CoreWebView2SharedBuffer> _receiveBuffers = [];
    private readonly TaskCompletionSource<bool> _engineReady = NewCompletionSource();
    private readonly TaskCompletionSource<bool> _configured = NewCompletionSource();
    private CoreWebView2Environment? _environment;
    private CoreWebView2Controller? _controller;
    private CoreWebView2? _webView;
    private Dispatcher? _dispatcher;
    private Uri? _engineUri;
    private bool _started;
    private bool _disposed;

    public event EventHandler<P2pConnectionChangedEventArgs>? ConnectionChanged;
    public event EventHandler<P2pControlMessageEventArgs>? ControlMessageReceived;
    public event EventHandler<P2pChunkEventArgs>? ChunkReceived;

    public async Task StartAsync(
        nint parentWindow,
        P2pTransportOptions options,
        CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(options);
        ValidateOptions(options);

        if (parentWindow == nint.Zero)
        {
            throw new ArgumentException("WebView2 부모 창 핸들이 필요합니다.", nameof(parentWindow));
        }

        if (_started)
        {
            throw new InvalidOperationException("P2P 전송 엔진은 이미 시작되었습니다.");
        }

        _started = true;
        _dispatcher = Dispatcher.CurrentDispatcher;

        try
        {
            var runtimeVersion = CoreWebView2Environment.GetAvailableBrowserVersionString();
            if (string.IsNullOrWhiteSpace(runtimeVersion))
            {
                throw new InvalidOperationException("Microsoft Edge WebView2 Runtime이 필요합니다.");
            }

            var assets = await P2pEngineAssetProvider.PrepareAsync(
                options.UserDataDirectory,
                ct);
            var enginePath = Path.GetFullPath(assets.EngineHtmlPath);
            _engineUri = new Uri(enginePath);
            _environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: options.UserDataDirectory);
            _controller = await _environment.CreateCoreWebView2ControllerAsync(parentWindow);
            _controller.Bounds = new Rectangle(0, 0, 1, 1);
            _controller.IsVisible = false;
            _webView = _controller.CoreWebView2;

            HardenWebView(_webView);
            AttachWebViewEvents(_webView);
            _webView.Navigate(_engineUri.AbsoluteUri);

            await _engineReady.Task.WaitAsync(EngineTimeout, ct);
            _webView.PostWebMessageAsJson(JsonSerializer.Serialize(new
            {
                type = "configure",
                options = new
                {
                    signalHost = options.SignalHost,
                    signalPort = options.SignalPort,
                    signalPath = options.SignalPath,
                    secure = options.Secure,
                    iceServerUrls = options.IceServerUrls
                }
            }, JsonOptions));
            await _configured.Task.WaitAsync(EngineTimeout, ct);
            CreateReceiveSlots();
        }
        catch
        {
            _started = false;
            await DisposeControllerAsync();
            throw;
        }
    }

    public Task RegisterPeerAsync(string peerId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(peerId);
        return InvokeOnOwnerAsync(() => SendCommandAsync(
            "register",
            new Dictionary<string, object?> { ["peerId"] = peerId },
            ct), ct);
    }

    public Task ConnectAsync(
        string connectionId,
        string remotePeerId,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(remotePeerId);
        return InvokeOnOwnerAsync(() => SendCommandAsync(
            "connect",
            new Dictionary<string, object?>
            {
                ["connectionId"] = connectionId,
                ["remotePeerId"] = remotePeerId
            },
            ct), ct);
    }

    public Task SendControlAsync(
        string connectionId,
        object message,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        ArgumentNullException.ThrowIfNull(message);
        var json = JsonSerializer.Serialize(message, message.GetType(), JsonOptions);
        return InvokeOnOwnerAsync(() => SendCommandAsync(
            "send-control",
            new Dictionary<string, object?>
            {
                ["connectionId"] = connectionId,
                ["json"] = json
            },
            ct), ct);
    }

    public Task SendChunkAsync(
        string connectionId,
        Guid transferId,
        long sequence,
        long offset,
        ReadOnlyMemory<byte> data,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        if (data.Length is <= 0 or > ChunkCapacity)
        {
            throw new ArgumentOutOfRangeException(
                nameof(data),
                $"파일 조각은 1~{ChunkCapacity:N0}바이트여야 합니다.");
        }

        return InvokeOnOwnerAsync(
            () => SendChunkOnOwnerAsync(connectionId, transferId, sequence, offset, data, ct),
            ct);
    }

    public Task CloseConnectionAsync(string connectionId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        return InvokeOnOwnerAsync(() => SendCommandAsync(
            "close",
            new Dictionary<string, object?> { ["connectionId"] = connectionId },
            ct), ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        if (_started && _webView is not null)
        {
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try
            {
                await InvokeOnOwnerAsync(
                    () => SendCommandAsync("shutdown", [], shutdown.Token),
                    shutdown.Token);
            }
            catch (Exception exception) when (
                exception is OperationCanceledException or TimeoutException or InvalidOperationException)
            {
                // Controller shutdown is still required when the embedded engine cannot reply.
            }
        }

        _disposed = true;
        var dispatcher = _dispatcher;
        if (dispatcher is not null && !dispatcher.HasShutdownStarted && !dispatcher.CheckAccess())
        {
            await dispatcher.InvokeAsync(DisposeController).Task;
        }
        else
        {
            DisposeController();
        }
    }

    private static TaskCompletionSource<bool> NewCompletionSource() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static void ValidateOptions(P2pTransportOptions options)
    {
        if (!string.Equals(options.SignalHost, "0.peerjs.com", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("신호 서버는 0.peerjs.com만 허용됩니다.", nameof(options));
        }
        if (options.SignalPort != 443 || !options.Secure || options.SignalPath != "/")
        {
            throw new ArgumentException("보안 PeerJS Cloud 기본 연결만 허용됩니다.", nameof(options));
        }
        if (options.IceServerUrls.Count == 0)
        {
            throw new ArgumentException("STUN 주소가 한 개 이상 필요합니다.", nameof(options));
        }

        foreach (var url in options.IceServerUrls)
        {
            DirectIcePolicy.ValidateIceServerUrl(url);
        }
    }

    private static void HardenWebView(CoreWebView2 webView)
    {
        var settings = webView.Settings;
        settings.AreBrowserAcceleratorKeysEnabled = false;
        settings.AreDefaultContextMenusEnabled = false;
        settings.AreDefaultScriptDialogsEnabled = false;
        settings.AreDevToolsEnabled = false;
        settings.AreHostObjectsAllowed = false;
        settings.IsBuiltInErrorPageEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsZoomControlEnabled = false;
    }

    private void AttachWebViewEvents(CoreWebView2 webView)
    {
        webView.NavigationStarting += OnNavigationStarting;
        webView.FrameNavigationStarting += OnFrameNavigationStarting;
        webView.NavigationCompleted += OnNavigationCompleted;
        webView.WebMessageReceived += OnWebMessageReceived;
        webView.NewWindowRequested += (_, args) => args.Handled = true;
        webView.PermissionRequested += (_, args) =>
        {
            args.State = CoreWebView2PermissionState.Deny;
            args.SavesInProfile = false;
            args.Handled = true;
        };
        webView.DownloadStarting += (_, args) => args.Cancel = true;
        webView.ProcessFailed += (_, args) =>
            FailEngine(new InvalidOperationException(
                $"P2P 웹 엔진 프로세스가 종료되었습니다: {args.ProcessFailedKind}"));
    }

    private static void OnFrameNavigationStarting(
        object? sender,
        CoreWebView2NavigationStartingEventArgs args) => args.Cancel = true;

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs args)
    {
        if (_engineUri is null || !Uri.TryCreate(args.Uri, UriKind.Absolute, out var requested))
        {
            args.Cancel = true;
            return;
        }

        var isEngine = requested.IsFile &&
            string.Equals(
                Path.GetFullPath(requested.LocalPath),
                Path.GetFullPath(_engineUri.LocalPath),
                StringComparison.OrdinalIgnoreCase);
        if (!isEngine)
        {
            args.Cancel = true;
        }
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        if (!args.IsSuccess)
        {
            FailEngine(new InvalidOperationException(
                $"P2P 엔진을 열지 못했습니다: {args.WebErrorStatus}"));
        }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        try
        {
            if (_engineUri is null || !P2pEngineOriginPolicy.IsAllowed(_engineUri, args.Source))
            {
                throw new InvalidDataException("허용되지 않은 출처의 P2P 엔진 메시지입니다.");
            }

            var messageJson = args.WebMessageAsJson;
            if (messageJson.Length > P2pProtocolLimits.MaximumControlMessageCharacters)
            {
                throw new InvalidDataException("P2P 엔진 메시지가 허용 크기를 초과했습니다.");
            }

            using var document = JsonDocument.Parse(messageJson);
            var root = document.RootElement;
            var type = RequiredString(root, "type");

            switch (type)
            {
                case "engine-ready":
                    _engineReady.TrySetResult(true);
                    break;
                case "configured":
                    _configured.TrySetResult(true);
                    break;
                case "configuration-rejected":
                    _configured.TrySetException(new InvalidOperationException(
                        OptionalString(root, "errorMessage") ?? "P2P 설정이 거부되었습니다."));
                    break;
                case "command-result":
                    CompleteCommand(root);
                    break;
                case "connection-state":
                    RaiseConnectionChanged(root);
                    break;
                case "control":
                    ControlMessageReceived?.Invoke(this, new P2pControlMessageEventArgs(
                        RequiredString(root, "connectionId"),
                        RequiredString(root, "json")));
                    break;
                case "chunk-ready":
                    RaiseChunkReceived(root);
                    break;
                case "engine-error":
                    ConnectionChanged?.Invoke(this, new P2pConnectionChangedEventArgs(
                        "",
                        "",
                        P2pConnectionState.Failed,
                        null,
                        null,
                        OptionalString(root, "errorMessage") ?? "P2P 엔진 오류가 발생했습니다."));
                    break;
            }
        }
        catch (Exception exception)
        {
            FailEngine(new InvalidDataException("P2P 엔진 메시지가 올바르지 않습니다.", exception));
        }
    }

    private async Task SendCommandAsync(
        string type,
        Dictionary<string, object?> fields,
        CancellationToken ct)
    {
        var webView = RequireStarted();
        var requestId = Guid.NewGuid().ToString("N");
        var completion = NewCompletionSource();
        lock (_sync)
        {
            _pendingCommands.Add(requestId, completion);
        }

        fields["type"] = type;
        fields["requestId"] = requestId;
        try
        {
            webView.PostWebMessageAsJson(JsonSerializer.Serialize(fields, JsonOptions));
            await completion.Task.WaitAsync(CommandTimeout, ct);
        }
        finally
        {
            lock (_sync)
            {
                _pendingCommands.Remove(requestId);
            }
        }
    }

    private async Task SendChunkOnOwnerAsync(
        string connectionId,
        Guid transferId,
        long sequence,
        long offset,
        ReadOnlyMemory<byte> data,
        CancellationToken ct)
    {
        var webView = RequireStarted();
        var environment = _environment ?? throw new InvalidOperationException("P2P 엔진이 시작되지 않았습니다.");
        var requestId = Guid.NewGuid().ToString("N");
        var completion = NewCompletionSource();
        lock (_sync)
        {
            _pendingCommands.Add(requestId, completion);
        }

        using var buffer = environment.CreateSharedBuffer((ulong)data.Length);
        SharedBufferMemory.CopyFrom(buffer, data);

        var metadata = JsonSerializer.Serialize(new
        {
            kind = "send-chunk",
            requestId,
            connectionId,
            transferId,
            sequence,
            offset,
            length = data.Length
        }, JsonOptions);

        try
        {
            webView.PostSharedBufferToScript(
                buffer,
                CoreWebView2SharedBufferAccess.ReadOnly,
                metadata);
            await completion.Task.WaitAsync(CommandTimeout, ct);
        }
        finally
        {
            lock (_sync)
            {
                _pendingCommands.Remove(requestId);
            }
        }
    }

    private void CreateReceiveSlots()
    {
        var environment = _environment ?? throw new InvalidOperationException("P2P 엔진이 시작되지 않았습니다.");
        for (var slotId = 0; slotId < ReceiveSlotCount; slotId++)
        {
            var buffer = environment.CreateSharedBuffer(ChunkCapacity);
            _receiveBuffers.Add(slotId, buffer);
            PostReceiveSlot(slotId, buffer);
        }
    }

    private void PostReceiveSlot(int slotId, CoreWebView2SharedBuffer buffer)
    {
        RequireStarted().PostSharedBufferToScript(
            buffer,
            CoreWebView2SharedBufferAccess.ReadWrite,
            JsonSerializer.Serialize(new { kind = "receive-slot", slotId }, JsonOptions));
    }

    private void CompleteCommand(JsonElement root)
    {
        var requestId = RequiredString(root, "requestId");
        TaskCompletionSource<bool>? completion;
        lock (_sync)
        {
            _pendingCommands.TryGetValue(requestId, out completion);
        }
        if (completion is null)
        {
            return;
        }

        if (root.TryGetProperty("ok", out var ok) && ok.GetBoolean())
        {
            completion.TrySetResult(true);
        }
        else
        {
            completion.TrySetException(new InvalidOperationException(
                OptionalString(root, "errorMessage") ?? "P2P 명령에 실패했습니다."));
        }
    }

    private void RaiseConnectionChanged(JsonElement root)
    {
        var state = RequiredString(root, "state") switch
        {
            "connecting" => P2pConnectionState.Connecting,
            "connected" => P2pConnectionState.Connected,
            "disconnected" => P2pConnectionState.Disconnected,
            "failed" => P2pConnectionState.Failed,
            _ => P2pConnectionState.Failed
        };
        ConnectionChanged?.Invoke(this, new P2pConnectionChangedEventArgs(
            RequiredString(root, "connectionId"),
            OptionalString(root, "remotePeerId") ?? "",
            state,
            OptionalString(root, "localCandidateType"),
            OptionalString(root, "remoteCandidateType"),
            OptionalString(root, "errorMessage"),
            OptionalString(root, "localDtlsFingerprint"),
            OptionalString(root, "remoteDtlsFingerprint")));
    }

    private void RaiseChunkReceived(JsonElement root)
    {
        var slotId = root.GetProperty("slotId").GetInt32();
        var length = root.GetProperty("length").GetInt32();
        if (length is <= 0 or > ChunkCapacity || !_receiveBuffers.TryGetValue(slotId, out var buffer))
        {
            throw new InvalidDataException("P2P 수신 버퍼 정보가 올바르지 않습니다.");
        }

        var bytes = SharedBufferMemory.CopyTo(buffer, length);

        ChunkReceived?.Invoke(this, new P2pChunkEventArgs(
            RequiredString(root, "connectionId"),
            Guid.Parse(RequiredString(root, "transferId")),
            root.GetProperty("sequence").GetInt64(),
            root.GetProperty("offset").GetInt64(),
            bytes));
        PostReceiveSlot(slotId, buffer);
    }

    private CoreWebView2 RequireStarted()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _webView ?? throw new InvalidOperationException("P2P 엔진이 시작되지 않았습니다.");
    }

    private async Task InvokeOnOwnerAsync(Func<Task> action, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var dispatcher = _dispatcher ?? throw new InvalidOperationException("P2P 엔진이 시작되지 않았습니다.");
        if (dispatcher.CheckAccess())
        {
            await action();
            return;
        }

        var operation = dispatcher.InvokeAsync(action);
        await (await operation.Task.WaitAsync(ct)).WaitAsync(ct);
    }

    private void FailEngine(Exception exception)
    {
        _engineReady.TrySetException(exception);
        _configured.TrySetException(exception);
        lock (_sync)
        {
            foreach (var completion in _pendingCommands.Values)
            {
                completion.TrySetException(exception);
            }
        }
    }

    private Task DisposeControllerAsync()
    {
        DisposeController();
        return Task.CompletedTask;
    }

    private void DisposeController()
    {
        var stopped = new ObjectDisposedException(nameof(WebView2P2pTransport));
        FailEngine(stopped);
        foreach (var buffer in _receiveBuffers.Values)
        {
            buffer.Dispose();
        }
        _receiveBuffers.Clear();
        _controller?.Close();
        _controller = null;
        _webView = null;
        _environment = null;
    }

    private static string RequiredString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : throw new InvalidDataException($"P2P 메시지에 {name} 값이 없습니다.");

    private static string? OptionalString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
