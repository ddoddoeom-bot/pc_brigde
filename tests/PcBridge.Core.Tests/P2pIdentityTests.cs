using PcBridge.Core.P2p;

namespace PcBridge.Core.Tests;

public sealed class P2pIdentityTests
{
    [Fact]
    public void Create_generates_stable_peer_id_and_verifiable_signature()
    {
        var identity = P2pIdentity.Create();
        var data = "pcbridge-handshake"u8.ToArray();

        var signature = identity.Sign(data);

        Assert.StartsWith("pcbridge-v1-", identity.Profile.StablePeerId, StringComparison.Ordinal);
        Assert.True(P2pIdentity.Verify(identity.Profile.PublicKeySpki, data, signature));
        Assert.False(P2pIdentity.Verify(identity.Profile.PublicKeySpki, "changed"u8, signature));
    }

    [Fact]
    public void Stable_peer_id_is_derived_from_public_key()
    {
        var identity = P2pIdentity.Create();

        var peerId = P2pIdentity.GetStablePeerId(identity.Profile.PublicKeySpki);

        Assert.Equal(identity.Profile.StablePeerId, peerId);
    }

    [Fact]
    public void FromProfile_rejects_a_private_key_that_does_not_match_the_public_key()
    {
        var publicIdentity = P2pIdentity.Create();
        var privateIdentity = P2pIdentity.Create();
        var mismatched = publicIdentity.Profile with
        {
            PrivateKeyPkcs8 = privateIdentity.Profile.PrivateKeyPkcs8
        };

        Assert.Throws<System.Security.Cryptography.CryptographicException>(() =>
            P2pIdentity.FromProfile(mismatched));
    }
}
