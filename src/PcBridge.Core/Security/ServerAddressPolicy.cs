namespace PcBridge.Core.Security;

public static class ServerAddressPolicy
{
    public static string Normalize(string address)
    {
        if (!Uri.TryCreate(address?.Trim(), UriKind.Absolute, out var uri)
            || (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                && !(string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) && uri.IsLoopback)))
        {
            throw new ArgumentException("외부 중계 서버는 HTTPS 주소만 사용할 수 있습니다. HTTP는 localhost 개발 서버에서만 허용됩니다.", nameof(address));
        }

        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new ArgumentException("중계 서버 주소에는 쿼리나 조각을 넣을 수 없습니다.", nameof(address));

        return uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }
}
