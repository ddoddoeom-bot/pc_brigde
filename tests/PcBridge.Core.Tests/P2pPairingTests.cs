using PcBridge.Core.P2p;

namespace PcBridge.Core.Tests;

public sealed class P2pPairingTests
{
    private static readonly DateTimeOffset Expiry = DateTimeOffset.Parse("2026-08-21T12:00:00Z");
    private static readonly Guid SpaceId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [Fact]
    public void Pairing_code_is_eight_digits_and_peer_id_is_namespaced()
    {
        var code = P2pPairing.CreateCode(() => 42);

        Assert.Equal("00000042", code);
        Assert.Equal("pcbridge-pair-v3-00000042", P2pPairing.CreatePairingPeerId(code));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1234567")]
    [InlineData("123456789")]
    [InlineData("1234abcd")]
    public void Pairing_peer_id_rejects_a_non_eight_digit_code(string code)
    {
        Assert.Throws<ArgumentException>(() => P2pPairing.CreatePairingPeerId(code));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100_000_000)]
    public void Pairing_code_rejects_a_generator_value_outside_eight_digits(int value)
    {
        Assert.Throws<InvalidOperationException>(() => P2pPairing.CreateCode(() => value));
    }

    [Fact]
    public void Fixed_handshake_has_the_expected_four_digit_verification_number()
    {
        var verification = P2pPairing.GetVerificationNumber(InitiatorHello(), JoinerHello());

        Assert.Matches("^[0-9]{4}$", verification);
        Assert.Equal(verification, P2pPairing.GetVerificationNumber(InitiatorHello(), JoinerHello()));
    }

    [Fact]
    public void Validation_rejects_expired_and_self_pairing_hellos()
    {
        var initiator = InitiatorHello();

        Assert.Equal("연결 코드가 만료되었습니다.",
            P2pPairing.Validate(initiator, JoinerHello(), Expiry.AddSeconds(1)));
        Assert.Equal("같은 장치를 연결할 수 없습니다.",
            P2pPairing.Validate(initiator, initiator with { Nonce = "other" }, Expiry.AddMinutes(-1)));
    }

    [Fact]
    public void Approval_signature_fails_when_the_handshake_is_changed()
    {
        using var identity = P2pIdentity.Create();
        var initiator = InitiatorHello() with { PublicKeySpki = identity.Profile.PublicKeySpki };
        var joiner = JoinerHello();

        var approval = P2pPairing.CreateApproval(identity, true, initiator, joiner);

        Assert.True(P2pPairing.VerifyApproval(approval, identity.Profile.PublicKeySpki, initiator, joiner));
        Assert.False(P2pPairing.VerifyApproval(
            approval,
            identity.Profile.PublicKeySpki,
            initiator,
            joiner with { HostName = "ALTERED-PC" }));
        Assert.False(P2pPairing.VerifyApproval(
            approval,
            identity.Profile.PublicKeySpki,
            initiator with { SpaceName = "변조된 공간" },
            joiner));
        Assert.False(P2pPairing.VerifyApproval(
            approval,
            identity.Profile.PublicKeySpki,
            initiator,
            joiner with { RemoteDtlsFingerprint = FingerprintB }));
    }

    [Fact]
    public void Validation_rejects_pairing_hellos_relayed_between_different_dtls_channels()
    {
        var initiator = InitiatorHello();
        var joiner = JoinerHello();

        Assert.Null(P2pPairing.Validate(initiator, joiner, Expiry.AddMinutes(-1)));
        Assert.Equal(
            "WebRTC 연결 인증서 지문이 서로 일치하지 않습니다.",
            P2pPairing.Validate(
                initiator,
                joiner with { LocalDtlsFingerprint = FingerprintA },
                Expiry.AddMinutes(-1)));
    }

    [Fact]
    public void Validation_requires_the_code_creator_to_own_a_real_space()
    {
        var initiator = InitiatorHello();

        Assert.Equal(
            "호스트 연결 공간 정보가 올바르지 않습니다.",
            P2pPairing.Validate(initiator with { IsSpaceOwner = false }, JoinerHello(), Expiry.AddMinutes(-1)));
        Assert.Equal(
            "호스트 연결 공간 정보가 올바르지 않습니다.",
            P2pPairing.Validate(initiator with { SpaceOwnerDeviceId = Guid.NewGuid() }, JoinerHello(), Expiry.AddMinutes(-1)));
    }

    private static PairingHello InitiatorHello() => new(
        P2pPairing.ProtocolVersion,
        Guid.Parse("11111111-1111-1111-1111-111111111111"),
        "집 PC",
        "HOME-PC",
        "AQIDBA==",
        "nonce-a",
        Expiry)
    {
        SpaceId = SpaceId,
        SpaceName = "집 연결 공간",
        SpaceOwnerDeviceId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
        IsSpaceOwner = true,
        LocalDtlsFingerprint = FingerprintA,
        RemoteDtlsFingerprint = FingerprintB
    };

    private static PairingHello JoinerHello() => new(
        P2pPairing.ProtocolVersion,
        Guid.Parse("22222222-2222-2222-2222-222222222222"),
        "학원 PC",
        "ACADEMY-PC",
        "BQYHCA==",
        "nonce-b",
        Expiry)
    {
        LocalDtlsFingerprint = FingerprintB,
        RemoteDtlsFingerprint = FingerprintA
    };

    private const string FingerprintA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string FingerprintB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
}
