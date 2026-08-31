using System.Text;

namespace PcBridge.Core.P2p;

public static class P2pSessionAuthentication
{
    public static AuthenticatedProof SignProof(P2pIdentity identity, AuthenticatedProof unsignedProof)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(unsignedProof);
        if (!string.IsNullOrEmpty(unsignedProof.Signature))
            throw new ArgumentException("서명 전 인증 proof에는 서명이 없어야 합니다.", nameof(unsignedProof));
        var signature = identity.Sign(BuildProofTranscript(unsignedProof));
        return unsignedProof with { Signature = Convert.ToBase64String(signature) };
    }

    public static bool VerifyProof(string publicKeySpki, AuthenticatedProof proof)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publicKeySpki);
        ArgumentNullException.ThrowIfNull(proof);
        try
        {
            _ = DtlsChannelBinding.Create(proof.LocalDtlsFingerprint, proof.RemoteDtlsFingerprint);
            return P2pIdentity.Verify(
                publicKeySpki,
                BuildProofTranscript(proof),
                Convert.FromBase64String(proof.Signature));
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            return false;
        }
    }

    public static byte[] BuildProofTranscript(AuthenticatedProof proof)
    {
        ArgumentNullException.ThrowIfNull(proof);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(proof.ProtocolVersion);
        writer.Write(proof.DeviceId.ToByteArray());
        writer.Write(proof.RemoteDeviceId.ToByteArray());
        WriteString(writer, proof.ConnectionId);
        WriteString(writer, proof.LocalNonce);
        WriteString(writer, proof.RemoteNonce);
        WriteString(writer, DtlsChannelBinding.NormalizeSha256(proof.LocalDtlsFingerprint));
        WriteString(writer, DtlsChannelBinding.NormalizeSha256(proof.RemoteDtlsFingerprint));
        writer.Write(proof.CreatedAtUtc.UtcTicks);
        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteString(BinaryWriter writer, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }
}
