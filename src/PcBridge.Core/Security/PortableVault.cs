using System.Security.Cryptography;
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
    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int KeySize = 32;
    private const int Iterations = 210_000;

    public static async Task CreateAsync(
        string path,
        string pin,
        PortableProfile profile,
        CancellationToken cancellationToken = default)
    {
        ValidatePin(pin);
        ArgumentNullException.ThrowIfNull(profile);

        var parent = Path.GetDirectoryName(Path.GetFullPath(path));
        if (parent is not null)
        {
            Directory.CreateDirectory(parent);
        }

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var key = DeriveKey(pin, salt);
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(profile);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, plaintext, ciphertext, tag);

            var envelope = new VaultEnvelope(
                Version: 1,
                Iterations,
                Convert.ToBase64String(salt),
                Convert.ToBase64String(nonce),
                Convert.ToBase64String(ciphertext),
                Convert.ToBase64String(tag));

            var temporaryPath = path + ".new";
            await File.WriteAllTextAsync(
                temporaryPath,
                JsonSerializer.Serialize(envelope),
                cancellationToken);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public static async Task<PortableProfile> UnlockAsync(
        string path,
        string pin,
        CancellationToken cancellationToken = default)
    {
        ValidatePin(pin);

        try
        {
            var json = await File.ReadAllTextAsync(path, cancellationToken);
            var envelope = JsonSerializer.Deserialize<VaultEnvelope>(json)
                ?? throw new VaultUnlockException();
            if (envelope.Version != 1 || envelope.Iterations != Iterations)
            {
                throw new VaultUnlockException();
            }

            var salt = Convert.FromBase64String(envelope.Salt);
            var nonce = Convert.FromBase64String(envelope.Nonce);
            var ciphertext = Convert.FromBase64String(envelope.Ciphertext);
            var tag = Convert.FromBase64String(envelope.Tag);
            var plaintext = new byte[ciphertext.Length];
            var key = DeriveKey(pin, salt);

            try
            {
                using var aes = new AesGcm(key, TagSize);
                aes.Decrypt(nonce, ciphertext, tag, plaintext);
                return JsonSerializer.Deserialize<PortableProfile>(plaintext)
                    ?? throw new VaultUnlockException();
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
        catch (VaultUnlockException)
        {
            throw;
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException or FormatException)
        {
            throw new VaultUnlockException();
        }
    }

    private static byte[] DeriveKey(string pin, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(pin, salt, Iterations, HashAlgorithmName.SHA256, KeySize);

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
