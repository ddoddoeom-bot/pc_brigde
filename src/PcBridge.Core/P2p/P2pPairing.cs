using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace PcBridge.Core.P2p;

public static class P2pPairing
{
    public const int ProtocolVersion = 3;
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);

    public static string CreateCode(Func<int> randomNumber)
    {
        ArgumentNullException.ThrowIfNull(randomNumber);
        var value = randomNumber();
        if (value is < 0 or >= 100_000_000)
            throw new InvalidOperationException("연결 코드 생성값이 숫자 8자리 범위를 벗어났습니다.");
        return value.ToString("D8");
    }

    public static string CreatePairingPeerId(string code)
    {
        if (code is null || code.Length != 8 || code.Any(character => character is < '0' or > '9'))
            throw new ArgumentException("연결 코드는 숫자 8자리여야 합니다.", nameof(code));
        return "pcbridge-pair-v3-" + code;
    }

    public static string GetVerificationNumber(PairingHello initiator, PairingHello joiner)
    {
        var hash = SHA256.HashData(BuildTranscript(initiator, joiner));
        return (BinaryPrimitives.ReadUInt32BigEndian(hash) % 10_000).ToString("D4");
    }

    public static string? Validate(PairingHello initiator, PairingHello joiner, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(initiator);
        ArgumentNullException.ThrowIfNull(joiner);
        if (initiator.ProtocolVersion != ProtocolVersion || joiner.ProtocolVersion != ProtocolVersion)
            return "지원하지 않는 P2P 연결 버전입니다.";
        if (now > initiator.ExpiresAtUtc || now > joiner.ExpiresAtUtc)
            return "연결 코드가 만료되었습니다.";
        if (initiator.DeviceId == joiner.DeviceId
            || string.Equals(initiator.PublicKeySpki, joiner.PublicKeySpki, StringComparison.Ordinal))
            return "같은 장치를 연결할 수 없습니다.";
        try
        {
            var initiatorBinding = DtlsChannelBinding.Create(
                initiator.LocalDtlsFingerprint,
                initiator.RemoteDtlsFingerprint);
            var joinerBinding = DtlsChannelBinding.Create(
                joiner.LocalDtlsFingerprint,
                joiner.RemoteDtlsFingerprint);
            if (!string.Equals(initiatorBinding.LocalFingerprint, joinerBinding.RemoteFingerprint, StringComparison.Ordinal) ||
                !string.Equals(initiatorBinding.RemoteFingerprint, joinerBinding.LocalFingerprint, StringComparison.Ordinal))
            {
                return "WebRTC 연결 인증서 지문이 서로 일치하지 않습니다.";
            }
        }
        catch (ArgumentException)
        {
            return "WebRTC 연결 인증서 지문이 올바르지 않습니다.";
        }
        if (!initiator.IsSpaceOwner || initiator.SpaceId == Guid.Empty ||
            initiator.SpaceOwnerDeviceId != initiator.DeviceId ||
            string.IsNullOrWhiteSpace(initiator.SpaceName) || initiator.SpaceName.Trim().Length > 80 ||
            joiner.IsSpaceOwner || joiner.SpaceId != Guid.Empty ||
            joiner.SpaceOwnerDeviceId != Guid.Empty || !string.IsNullOrWhiteSpace(joiner.SpaceName))
        {
            return "호스트 연결 공간 정보가 올바르지 않습니다.";
        }
        return null;
    }

    public static PairingApproval CreateApproval(
        P2pIdentity identity,
        bool accepted,
        PairingHello initiator,
        PairingHello joiner)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var approverDeviceId = GetDeviceIdForPublicKey(identity.Profile.PublicKeySpki, initiator, joiner);
        var signature = identity.Sign(BuildApprovalTranscript(initiator, joiner, approverDeviceId, accepted));
        return new PairingApproval(approverDeviceId, accepted, Convert.ToBase64String(signature));
    }

    public static bool VerifyApproval(
        PairingApproval approval,
        string publicKeySpki,
        PairingHello initiator,
        PairingHello joiner)
    {
        ArgumentNullException.ThrowIfNull(approval);
        try
        {
            if (approval.ApproverDeviceId != GetDeviceIdForPublicKey(publicKeySpki, initiator, joiner)) return false;
            return P2pIdentity.Verify(
                publicKeySpki,
                BuildApprovalTranscript(initiator, joiner, approval.ApproverDeviceId, approval.Accepted),
                Convert.FromBase64String(approval.TranscriptSignature));
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            return false;
        }
    }

    public static byte[] BuildTranscript(PairingHello initiator, PairingHello joiner)
    {
        ArgumentNullException.ThrowIfNull(initiator);
        ArgumentNullException.ThrowIfNull(joiner);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        WriteHello(writer, initiator);
        WriteHello(writer, joiner);
        writer.Flush();
        return stream.ToArray();
    }

    private static byte[] BuildApprovalTranscript(
        PairingHello initiator,
        PairingHello joiner,
        Guid approverDeviceId,
        bool accepted)
    {
        using var stream = new MemoryStream();
        var transcript = BuildTranscript(initiator, joiner);
        stream.Write(transcript);
        stream.Write(approverDeviceId.ToByteArray());
        stream.WriteByte(accepted ? (byte)1 : (byte)0);
        return stream.ToArray();
    }

    private static void WriteHello(BinaryWriter writer, PairingHello hello)
    {
        writer.Write(hello.ProtocolVersion);
        writer.Write(hello.DeviceId.ToByteArray());
        WriteString(writer, hello.DisplayName);
        WriteString(writer, hello.HostName);
        WriteString(writer, hello.PublicKeySpki);
        WriteString(writer, hello.Nonce);
        writer.Write(hello.ExpiresAtUtc.UtcTicks);
        writer.Write(hello.SpaceId.ToByteArray());
        WriteString(writer, hello.SpaceName);
        writer.Write(hello.SpaceOwnerDeviceId.ToByteArray());
        writer.Write(hello.IsSpaceOwner);
        WriteString(writer, DtlsChannelBinding.NormalizeSha256(hello.LocalDtlsFingerprint));
        WriteString(writer, DtlsChannelBinding.NormalizeSha256(hello.RemoteDtlsFingerprint));
    }

    private static void WriteString(BinaryWriter writer, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    private static Guid GetDeviceIdForPublicKey(
        string publicKeySpki,
        PairingHello initiator,
        PairingHello joiner)
    {
        if (string.Equals(publicKeySpki, initiator.PublicKeySpki, StringComparison.Ordinal))
            return initiator.DeviceId;
        if (string.Equals(publicKeySpki, joiner.PublicKeySpki, StringComparison.Ordinal))
            return joiner.DeviceId;
        throw new ArgumentException("승인 키가 연결 요청의 장치 키와 일치하지 않습니다.", nameof(publicKeySpki));
    }
}
