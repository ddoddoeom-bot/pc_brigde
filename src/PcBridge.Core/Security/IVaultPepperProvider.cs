namespace PcBridge.Core.Security;

public interface IVaultPepperProvider
{
    Task<byte[]?> GetExistingAsync(
        string vaultPath,
        CancellationToken cancellationToken = default);

    Task<byte[]> GetOrCreateAsync(
        string vaultPath,
        CancellationToken cancellationToken = default);
}

public sealed record VaultUnlockResult(PortableProfile Profile, bool Migrated);
