using PcBridge.Client.P2p;

namespace PcBridge.Client.Tests;

public sealed class P2pTransportContractTests
{
    [Fact]
    public void Default_transport_options_are_peerjs_cloud_and_stun_only()
    {
        var options = P2pTransportOptions.Default;

        Assert.Equal("0.peerjs.com", options.SignalHost);
        Assert.Equal(443, options.SignalPort);
        Assert.Equal("/", options.SignalPath);
        Assert.True(options.Secure);
        Assert.NotEmpty(options.IceServerUrls);
        Assert.All(options.IceServerUrls, url =>
            Assert.StartsWith("stun:", url, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(options.IceServerUrls, url =>
            url.StartsWith("turn:", StringComparison.OrdinalIgnoreCase) ||
            url.StartsWith("turns:", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Transport_contract_carries_candidate_types_for_direct_path_proof()
    {
        var change = new P2pConnectionChangedEventArgs(
            "connection-1",
            "remote-peer",
            P2pConnectionState.Connected,
            "host",
            "srflx",
            null);

        Assert.Equal("host", change.LocalCandidateType);
        Assert.Equal("srflx", change.RemoteCandidateType);
        Assert.Equal(P2pConnectionState.Connected, change.State);
    }

    [Fact]
    public void Transport_contract_carries_both_dtls_fingerprints_for_channel_binding()
    {
        var change = new P2pConnectionChangedEventArgs(
            "connection-1",
            "remote-peer",
            P2pConnectionState.Connected,
            "host",
            "srflx",
            null,
            "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb");

        Assert.StartsWith("aaaa", change.LocalDtlsFingerprint, StringComparison.Ordinal);
        Assert.StartsWith("bbbb", change.RemoteDtlsFingerprint, StringComparison.Ordinal);
    }

    [Fact]
    public void Webview_engine_has_an_explicit_shutdown_handshake_before_controller_close()
    {
        var root = FindWorkspaceRoot();
        var engine = File.ReadAllText(Path.Combine(
            root, "src", "PcBridge.Client", "P2pAssets", "engine.html"));
        var transport = File.ReadAllText(Path.Combine(
            root, "src", "PcBridge.Client", "P2p", "WebView2P2pTransport.cs"));

        Assert.Contains("case \"shutdown\"", engine, StringComparison.Ordinal);
        Assert.Contains("peers.forEach(peer => peer.destroy())", engine, StringComparison.Ordinal);
        Assert.Contains("SendCommandAsync(\"shutdown\"", transport, StringComparison.Ordinal);
    }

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
}
