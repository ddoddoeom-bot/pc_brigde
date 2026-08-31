using PcBridge.Core.P2p;

namespace PcBridge.Core.Tests;

public sealed class DtlsChannelBindingTests
{
    private const string ColonFingerprint =
        "AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99:" +
        "AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99";

    [Fact]
    public void Create_normalizes_sha256_fingerprints_to_lowercase_hex()
    {
        var binding = DtlsChannelBinding.Create(
            $"sha-256 {ColonFingerprint}",
            ColonFingerprint.ToLowerInvariant());

        Assert.Equal("aabbccddeeff00112233445566778899aabbccddeeff00112233445566778899", binding.LocalFingerprint);
        Assert.Equal(binding.LocalFingerprint, binding.RemoteFingerprint);
    }

    [Theory]
    [InlineData("")]
    [InlineData("sha-1 AA:BB")]
    [InlineData("sha-256 AA:BB")]
    [InlineData("zzbbccddeeff00112233445566778899aabbccddeeff00112233445566778899")]
    public void Create_rejects_missing_or_malformed_sha256_fingerprints(string fingerprint)
    {
        Assert.Throws<ArgumentException>(() =>
            DtlsChannelBinding.Create(fingerprint, ColonFingerprint));
    }
}
