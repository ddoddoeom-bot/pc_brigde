using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PcBridge.Core.Security;

public sealed class VaultUnlockException : Exception
{
    public VaultUnlockException() : base("PIN이 올바르지 않거나 보안 데이터가 손상되었습니다.")
    {
    }
}

public static class PortableVault
{
    private const int LegacyVersion = 1;
    private const int ProtectedVersion = 2;
    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int KeySize = 32;
    private const int PepperSize = 32;
    private const int Iterations = 210_000;
    private const long MaximumEnvelopeBytes = 4L * 1024 * 1024;
    private static readonly byte[] ProtectedAdditionalData =
        Encoding.UTF8.GetBytes($"PCBridgeVault|{ProtectedVersion}|{Iterations}");
    private static readonly byte[] ProtectedKeyInfo =
        Encoding.UTF8.GetBytes("PCBridge Vault v2 host-protected key");

    public static Task CreateAsync(
        string path,
        string pin,
        PortableProfile profile,
        CancellationToken cancellationToken = default) =>
        CreateCoreAsync(path, pin, profile, LegacyVersion, pepper: null, cancellationToken);

    public static async Task CreateProtectedAsync(
        string path,
        string pin,
        PortableProfile profile,
        IVaultPepperProvider pepperProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pepperProvider);
        var pepper = await pepperProvider.GetOrCreateAsync(path, cancellationToken);
        try
        {
            ValidatePepper(pepper);
            await CreateCoreAsync(
                path, pin, profile, ProtectedVersion, pepper, cancellationToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pepper);
        }
    }

    public static async Task<PortableProfile> UnlockAsync(
        string path,
        string pin,
        CancellationToken cancellationToken = default)
    {
        ValidatePin(pin);
        var envelope = await ReadEnvelopeAsync(path, cancellationToken);
        if (envelope.Version != LegacyVersion || envelope.Iterations != Iterations)
        {
            throw new VaultUnlockException();
        }
        return Decrypt(envelope, pin, pepper: null);
    }

    public static async Task<VaultUnlockResult> UnlockProtectedAsync(
        string path,
        string pin,
        IVaultPepperProvider pepperProvider,
        CancellationToken cancellationToken = default)
    {
        ValidatePin(pin);
        ArgumentNullException.ThrowIfNull(pepperProvider);
        var envelope = await ReadEnvelopeAsync(path, cancellationToken);
        if (envelope.Iterations != Iterations)
        {
            throw new VaultUnlockException();
        }

        if (envelope.Version == LegacyVersion)
        {
            var profile = Decrypt(envelope, pin, pepper: null);
            var pepper = await pepperProvider.GetOrCreateAsync(path, cancellationToken);
            try
            {
                ValidatePepper(pepper);
                var backupPath = path + ".pre-v2.bak";
                if (!File.Exists(backupPath))
                {
                    File.Copy(path, backupPath, overwrite: false);
                }
                await CreateCoreAsync(
                    path, pin, profile, ProtectedVersion, pepper, cancellationToken);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(pepper);
            }
            return new VaultUnlockResult(profile, Migrated: true);
        }

        if (envelope.Version != ProtectedVersion)
        {
            throw new VaultUnlockException();
        }

        var existingPepper = await pepperProvider.GetExistingAsync(path, cancellationToken);
        if (existingPepper is null)
        {
            throw new VaultUnlockException();
        }
        try
        {
            ValidatePepper(existingPepper);
            return new VaultUnlockResult(
                Decrypt(envelope, pin, existingPepper),
                Migrated: false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(existingPepper);
        }
    }

    private static async Task CreateCoreAsync(
        string path,
        string pin,
        PortableProfile profile,
        int version,
        byte[]? pepper,
        CancellationToken cancellationToken)
    {
        ValidatePin(pin);
        ArgumentNullException.ThrowIfNull(profile);
        if (version == ProtectedVersion)
        {
            ValidatePepper(pepper);
        }

        var parent = Path.GetDirectoryName(Path.GetFullPath(path));
        if (parent is not null)
        {
            Directory.CreateDirectory(parent);
        }

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var pinKey = DerivePinKey(pin, salt);
        var key = ComposeKey(pinKey, pepper);
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(profile);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(
                nonce,
                plaintext,
                ciphertext,
                tag,
                version == ProtectedVersion ? ProtectedAdditionalData : null);
            var envelope = new VaultEnvelope(
                version,
                Iterations,
                Convert.ToBase64String(salt),
                Convert.ToBase64String(nonce),
                Convert.ToBase64String(ciphertext),
                Convert.ToBase64String(tag));

            var temporaryPath = path + ".new";
            try
            {
                await File.WriteAllTextAsync(
                    temporaryPath,
                    JsonSerializer.Serialize(envelope),
                    cancellationToken);
                File.Move(temporaryPath, path, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pinKey);
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static PortableProfile Decrypt(
        VaultEnvelope envelope,
        string pin,
        byte[]? pepper)
    {
        try
        {
            var salt = Convert.FromBase64String(envelope.Salt);
            var nonce = Convert.FromBase64String(envelope.Nonce);
            var ciphertext = Convert.FromBase64String(envelope.Ciphertext);
            var tag = Convert.FromBase64String(envelope.Tag);
            if (salt.Length != SaltSize || nonce.Length != NonceSize ||
                tag.Length != TagSize || ciphertext.Length == 0)
            {
                throw new VaultUnlockException();
            }

            var plaintext = new byte[ciphertext.Length];
            var pinKey = DerivePinKey(pin, salt);
            var key = ComposeKey(pinKey, pepper);
            try
            {
                using var aes = new AesGcm(key, TagSize);
                aes.Decrypt(
                    nonce,
                    ciphertext,
                    tag,
                    plaintext,
                    envelope.Version == ProtectedVersion ? ProtectedAdditionalData : null);
                return JsonSerializer.Deserialize<PortableProfile>(plaintext)
                    ?? throw new VaultUnlockException();
            }
            finally
            {
                CryptographicOperations.ZeroMemory(pinKey);
                CryptographicOperations.ZeroMemory(key);
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
        catch (VaultUnlockException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is CryptographicException or JsonException or FormatException or ArgumentException)
        {
            throw new VaultUnlockException();
        }
    }

    private static async Task<VaultEnvelope> ReadEnvelopeAsync(
        string path,
        CancellationToken cancellationToken)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length is <= 0 or > MaximumEnvelopeBytes)
            {
                throw new VaultUnlockException();
            }
            var json = await File.ReadAllTextAsync(path, cancellationToken);
            return JsonSerializer.Deserialize<VaultEnvelope>(json)
                ?? throw new VaultUnlockException();
        }
        catch (VaultUnlockException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or FormatException)
        {
            throw new VaultUnlockException();
        }
    }

    private static byte[] DerivePinKey(string pin, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(pin, salt, Iterations, HashAlgorithmName.SHA256, KeySize);

    private static byte[] ComposeKey(byte[] pinKey, byte[]? pepper)
    {
        if (pepper is null)
        {
            return pinKey.ToArray();
        }

        ValidatePepper(pepper);
        var key = new byte[KeySize];
        HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            pinKey,
            key,
            pepper,
            ProtectedKeyInfo);
        return key;
    }

    private static void ValidatePepper(byte[]? pepper)
    {
        if (pepper is null || pepper.Length != PepperSize)
        {
            throw new VaultUnlockException();
        }
    }

    private static void ValidatePin(string pin)
    {
        if (pin is null || pin.Length != 8 || pin.Any(character => character is < '0' or > '9'))
        {
            throw new ArgumentException("PIN은 숫자 8자리여야 합니다.", nameof(pin));
        }
    }

    private sealed record VaultEnvelope(
        int Version,
        int Iterations,
        string Salt,
        string Nonce,
        string Ciphertext,
        string Tag);
}
