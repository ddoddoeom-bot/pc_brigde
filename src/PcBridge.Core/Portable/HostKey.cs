using System.Security.Cryptography;
using System.Text;

namespace PcBridge.Core.Portable;

public static class HostKey
{
    public static string FromStableMachineId(string stableMachineId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stableMachineId);
        var normalized = stableMachineId.Trim();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(hash)[..24].ToLowerInvariant();
    }

    public static string Validate(string hostKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hostKey);
        var normalized = hostKey.Trim().ToLowerInvariant();
        if (normalized.Length != 24 || normalized.Any(character =>
                character is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
        {
            throw new ArgumentException("호스트 키 형식이 올바르지 않습니다.", nameof(hostKey));
        }
        return normalized;
    }
}
