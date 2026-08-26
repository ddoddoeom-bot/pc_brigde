using System.Security.Cryptography;

namespace PcBridge.Core.P2p;

public sealed record P2pIdentityProfile(
    string PublicKeySpki,
    string PrivateKeyPkcs8,
    string StablePeerId);

public sealed class P2pIdentity : IDisposable
{
    private const string PeerIdPrefix = "pcbridge-v1-";
    private readonly ECDsa _key;

    private P2pIdentity(ECDsa key, P2pIdentityProfile profile)
    {
        _key = key;
        Profile = profile;
    }

    public P2pIdentityProfile Profile { get; }

    public static P2pIdentity Create()
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var publicKey = key.ExportSubjectPublicKeyInfo();
        var profile = new P2pIdentityProfile(
            Convert.ToBase64String(publicKey),
            Convert.ToBase64String(key.ExportPkcs8PrivateKey()),
            GetStablePeerId(publicKey));
        return new P2pIdentity(key, profile);
    }

    public static P2pIdentity FromProfile(P2pIdentityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var key = ECDsa.Create();
        try
        {
            key.ImportPkcs8PrivateKey(Convert.FromBase64String(profile.PrivateKeyPkcs8), out _);
            var actualPublicKey = key.ExportSubjectPublicKeyInfo();
            var expectedPublicKey = Convert.FromBase64String(profile.PublicKeySpki);
            if (!CryptographicOperations.FixedTimeEquals(actualPublicKey, expectedPublicKey)
                || !string.Equals(profile.StablePeerId, GetStablePeerId(actualPublicKey), StringComparison.Ordinal))
            {
                throw new CryptographicException("P2P 장치 키가 서로 일치하지 않습니다.");
            }

            return new P2pIdentity(key, profile);
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    public byte[] Sign(ReadOnlySpan<byte> data) =>
        _key.SignData(data, HashAlgorithmName.SHA256);

    public static bool Verify(
        string publicKeySpki,
        ReadOnlySpan<byte> data,
        ReadOnlySpan<byte> signature)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKeySpki), out _);
            return key.VerifyData(data, signature, HashAlgorithmName.SHA256);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return false;
        }
    }

    public static string GetStablePeerId(string publicKeySpki) =>
        GetStablePeerId(Convert.FromBase64String(publicKeySpki));

    private static string GetStablePeerId(ReadOnlySpan<byte> publicKey) =>
        PeerIdPrefix + Base32.Encode(SHA256.HashData(publicKey));

    public void Dispose() => _key.Dispose();
}
