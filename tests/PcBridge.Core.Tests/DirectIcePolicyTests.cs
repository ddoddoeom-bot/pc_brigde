using PcBridge.Core.P2p;

namespace PcBridge.Core.Tests;

public sealed class DirectIcePolicyTests
{
    [Theory]
    [InlineData("host")]
    [InlineData("srflx")]
    [InlineData("prflx")]
    public void Direct_candidate_types_are_allowed(string type)
    {
        Assert.Null(DirectIcePolicy.ValidateCandidateType(type));
    }

    [Fact]
    public void Relay_candidate_is_rejected()
    {
        Assert.Equal("중계 없는 직접 연결만 허용됩니다.",
            DirectIcePolicy.ValidateCandidateType("relay"));
    }

    [Theory]
    [InlineData("turn:turn.example.com")]
    [InlineData("turns:turn.example.com")]
    [InlineData("https://turn.example.com")]
    public void Non_stun_ice_server_urls_are_rejected(string url)
    {
        Assert.Throws<ArgumentException>(() => DirectIcePolicy.ValidateIceServerUrl(url));
    }

    [Fact]
    public void Default_ice_servers_contain_only_stun()
    {
        Assert.Equal(["stun:stun.l.google.com:19302"], DirectIcePolicy.StunUrls);
    }
}
