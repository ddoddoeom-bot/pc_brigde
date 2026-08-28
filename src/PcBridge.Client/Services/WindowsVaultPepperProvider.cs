using PcBridge.Core.Security;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace PcBridge.Client.Services;

public sealed class WindowsVaultPepperProvider : IVaultPepperProvider
{
    private const int PepperSize = 32;
    private const int MaximumProtectedBytes = 16 * 1024;
    private static readonly byte[] AdditionalEntropy =
        Encoding.UTF8.GetBytes("PCBridge Vault v2 host pepper");

    public async Task<byte[]?> GetExistingAsync(
        string vaultPath,
        CancellationToken cancellationToken = default)
    {
        var sidecarPath = GetSidecarPath(vaultPath);
        if (!File.Exists(sidecarPath))
        {
            return null;
        }

        try
        {
            var info = new FileInfo(sidecarPath);
            if (info.Length is <= 0 or > MaximumProtectedBytes)
            {
                throw new VaultUnlockException();
            }
            var protectedBytes = await File.ReadAllBytesAsync(sidecarPath, cancellationToken);
            try
            {
                var pepper = ProtectedData.Unprotect(
                    protectedBytes,
                    AdditionalEntropy,
                    DataProtectionScope.CurrentUser);
                if (pepper.Length != PepperSize)
                {
                    CryptographicOperations.ZeroMemory(pepper);
                    throw new VaultUnlockException();
                }
                return pepper;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(protectedBytes);
            }
        }
        catch (VaultUnlockException)
        {
            throw;
        }
        catch (CryptographicException)
        {
            throw new VaultUnlockException();
        }
    }

    public async Task<byte[]> GetOrCreateAsync(
        string vaultPath,
        CancellationToken cancellationToken = default)
    {
        var existing = await GetExistingAsync(vaultPath, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var pepper = RandomNumberGenerator.GetBytes(PepperSize);
        var protectedBytes = ProtectedData.Protect(
            pepper,
            AdditionalEntropy,
            DataProtectionScope.CurrentUser);
        var sidecarPath = GetSidecarPath(vaultPath);
        var parent = Path.GetDirectoryName(sidecarPath);
        if (parent is not null)
        {
            Directory.CreateDirectory(parent);
        }
        var temporaryPath = sidecarPath + $".{Guid.NewGuid():N}.new";
        try
        {
            await File.WriteAllBytesAsync(temporaryPath, protectedBytes, cancellationToken);
            try
            {
                File.Move(temporaryPath, sidecarPath, overwrite: false);
                TryHide(sidecarPath);
                return pepper;
            }
            catch (IOException) when (File.Exists(sidecarPath))
            {
                CryptographicOperations.ZeroMemory(pepper);
                return await GetExistingAsync(vaultPath, cancellationToken)
                    ?? throw new VaultUnlockException();
            }
        }
        catch
        {
            CryptographicOperations.ZeroMemory(pepper);
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protectedBytes);
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static string GetSidecarPath(string vaultPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(vaultPath);
        return Path.GetFullPath(vaultPath) + ".hostkey";
    }

    private static void TryHide(string path)
    {
        try
        {
            File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.Hidden);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // DPAPI is the security boundary; Hidden is only accidental-discovery protection.
        }
    }
}
