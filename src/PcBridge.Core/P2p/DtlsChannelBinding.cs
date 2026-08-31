namespace PcBridge.Core.P2p;

public sealed record DtlsChannelBinding(string LocalFingerprint, string RemoteFingerprint)
{
    public static DtlsChannelBinding Create(string localFingerprint, string remoteFingerprint) =>
        new(NormalizeSha256(localFingerprint), NormalizeSha256(remoteFingerprint));

    public static string NormalizeSha256(string fingerprint)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fingerprint);
        var value = fingerprint.Trim();
        if (value.StartsWith("sha-256 ", StringComparison.OrdinalIgnoreCase))
            value = value[8..];
        value = value.Replace(":", string.Empty, StringComparison.Ordinal);
        if (value.Length != 64 || value.Any(character => !Uri.IsHexDigit(character)))
            throw new ArgumentException("WebRTC SHA-256 인증서 지문이 올바르지 않습니다.", nameof(fingerprint));
        return value.ToLowerInvariant();
    }
}
