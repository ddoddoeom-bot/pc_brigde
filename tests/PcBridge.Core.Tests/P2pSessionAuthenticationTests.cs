using PcBridge.Core.P2p;

namespace PcBridge.Core.Tests;

public sealed class P2pSessionAuthenticationTests
{
    private const string LocalFingerprint = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string RemoteFingerprint = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    [Fact]
    public void Signed_proof_is_bound_to_both_challenges_connection_and_dtls_channel()
    {
        using var identity = P2pIdentity.Create();
        var sender = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var receiver = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var unsigned = new AuthenticatedProof(
            P2pPairing.ProtocolVersion,
            sender,
            receiver,
            "session-v3-a-b",
            "sender-challenge",
            "receiver-challenge",
            LocalFingerprint,
            RemoteFingerprint,
            DateTimeOffset.Parse("2026-08-31T01:00:00Z"),
            string.Empty);

        var proof = P2pSessionAuthentication.SignProof(identity, unsigned);

        Assert.True(P2pSessionAuthentication.VerifyProof(identity.Profile.PublicKeySpki, proof));
        Assert.False(P2pSessionAuthentication.VerifyProof(
            identity.Profile.PublicKeySpki,
            proof with { RemoteNonce = "different-challenge" }));
        Assert.False(P2pSessionAuthentication.VerifyProof(
            identity.Profile.PublicKeySpki,
            proof with { ConnectionId = "session-v3-attacker" }));
        Assert.False(P2pSessionAuthentication.VerifyProof(
            identity.Profile.PublicKeySpki,
            proof with { RemoteDtlsFingerprint = LocalFingerprint }));
    }
}
