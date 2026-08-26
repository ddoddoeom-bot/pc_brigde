using PcBridge.Core.Security;

namespace PcBridge.Core.Tests;

public sealed class ServerAddressPolicyTests
{
    [Theory]
    [InlineData("http://localhost:5084", "http://localhost:5084")]
    [InlineData("http://127.0.0.1:5084/", "http://127.0.0.1:5084")]
    [InlineData("https://bridge.example.com/", "https://bridge.example.com")]
    public void Local_http_and_remote_https_are_allowed(string input, string expected)
    {
        var result = ServerAddressPolicy.Normalize(input);

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("http://bridge.example.com")]
    [InlineData("ftp://localhost/files")]
    [InlineData("not-a-url")]
    public void Insecure_remote_or_unsupported_addresses_are_rejected(string input)
    {
        Assert.Throws<ArgumentException>(() => ServerAddressPolicy.Normalize(input));
    }
}
