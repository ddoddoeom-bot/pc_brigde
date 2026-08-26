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
}
