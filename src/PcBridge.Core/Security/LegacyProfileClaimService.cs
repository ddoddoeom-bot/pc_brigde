using PcBridge.Core.Portable;
using System.Text.Json;

namespace PcBridge.Core.Security;

public enum LegacyProfileState
{
    None,
    CurrentHostProfile,
    Claimable,
    ClaimedByAnotherHost
}

public static class LegacyProfileClaimService
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static LegacyProfileState GetState(PortablePaths paths, string hostKey)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var normalizedHostKey = HostKey.Validate(hostKey);
        if (File.Exists(paths.VaultFile)) return LegacyProfileState.CurrentHostProfile;
        if (!File.Exists(paths.LegacyVaultFile)) return LegacyProfileState.None;
        if (!File.Exists(paths.LegacyClaimFile)) return LegacyProfileState.Claimable;

        var claim = ReadClaim(paths.LegacyClaimFile);
        return string.Equals(claim.HostKey, normalizedHostKey, StringComparison.Ordinal)
            ? LegacyProfileState.Claimable
            : LegacyProfileState.ClaimedByAnotherHost;
    }

    public static async Task<PortableProfile> ClaimAsync(
        PortablePaths paths,
        string pin,
        string hostKey,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var normalizedHostKey = HostKey.Validate(hostKey);
        if (!string.Equals(paths.HostKey, normalizedHostKey, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("현재 PC의 호스트 경로가 일치하지 않습니다.");
        }

        await Gate.WaitAsync(ct);
        var createdHostVault = false;
        try
        {
            if (File.Exists(paths.VaultFile))
            {
                var existing = await PortableVault.UnlockAsync(paths.VaultFile, pin, ct);
                if (!string.Equals(existing.BoundHostKey, normalizedHostKey, StringComparison.Ordinal))
                    throw new InvalidOperationException("현재 PC에 연결된 장치 설정이 아닙니다.");
                return existing;
            }

            var state = GetState(paths, normalizedHostKey);
            if (state == LegacyProfileState.ClaimedByAnotherHost)
            {
                throw new InvalidOperationException(
                    "기존 장치 설정은 다른 PC에서 이미 사용 중입니다. 이 PC를 새 장치로 등록하세요.");
            }
            if (state == LegacyProfileState.None)
            {
                throw new FileNotFoundException("가져올 기존 장치 설정을 찾을 수 없습니다.", paths.LegacyVaultFile);
            }

            var legacy = await PortableVault.UnlockAsync(paths.LegacyVaultFile, pin, ct);
            var claimed = legacy with { BoundHostKey = normalizedHostKey };
            var backup = paths.LegacyVaultFile + ".pre-hosts.bak";
            if (!File.Exists(backup)) File.Copy(paths.LegacyVaultFile, backup);

            await PortableVault.CreateAsync(paths.VaultFile, pin, claimed, ct);
            createdHostVault = true;
            await WriteClaimAsync(paths.LegacyClaimFile, normalizedHostKey, ct);
            return claimed;
        }
        catch
        {
            if (createdHostVault && !File.Exists(paths.LegacyClaimFile))
            {
                try { File.Delete(paths.VaultFile); } catch (IOException) { }
            }
            throw;
        }
        finally
        {
            Gate.Release();
        }
    }

    public static async Task RetireForHostAsync(
        PortablePaths paths,
        string hostKey,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var normalizedHostKey = HostKey.Validate(hostKey);

        await Gate.WaitAsync(ct);
        try
        {
            if (!File.Exists(paths.LegacyClaimFile)) return;
            var claim = ReadClaim(paths.LegacyClaimFile);
            if (!string.Equals(claim.HostKey, normalizedHostKey, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "다른 PC가 소유한 기존 장치 설정은 초기화할 수 없습니다.");
            }

            File.Delete(paths.LegacyVaultFile);
            File.Delete(paths.LegacyVaultFile + ".pre-hosts.bak");
            File.Delete(paths.LegacyClaimFile);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static LegacyClaim ReadClaim(string path)
    {
        try
        {
            var claim = JsonSerializer.Deserialize<LegacyClaim>(File.ReadAllText(path), JsonOptions);
            if (claim is null || claim.Version != 1)
                throw new InvalidDataException("기존 장치 소유 정보를 읽을 수 없습니다.");
            return claim with { HostKey = HostKey.Validate(claim.HostKey) };
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new InvalidDataException("기존 장치 소유 정보를 읽을 수 없습니다.", exception);
        }
    }

    private static async Task WriteClaimAsync(string path, string hostKey, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporaryPath = path + ".new";
        await File.WriteAllTextAsync(
            temporaryPath,
            JsonSerializer.Serialize(new LegacyClaim(1, hostKey), JsonOptions),
            ct);
        File.Move(temporaryPath, path, overwrite: false);
    }

    private sealed record LegacyClaim(int Version, string HostKey);
}
