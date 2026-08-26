namespace PcBridge.Core.P2p;

public static class DirectIcePolicy
{
    private static readonly string[] DefaultStunUrls = ["stun:stun.l.google.com:19302"];

    public static IReadOnlyList<string> StunUrls => DefaultStunUrls;

    public static string? ValidateCandidateType(string candidateType) =>
        candidateType?.Trim().ToLowerInvariant() switch
        {
            "host" or "srflx" or "prflx" => null,
            "relay" => "중계 없는 직접 연결만 허용됩니다.",
            _ => "직접 연결 후보 형식을 확인할 수 없습니다."
        };

    public static string ValidateIceServerUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)
            || !url.Trim().StartsWith("stun:", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("STUN 주소만 사용할 수 있으며 TURN 중계는 허용되지 않습니다.", nameof(url));
        }

        return url.Trim();
    }
}
