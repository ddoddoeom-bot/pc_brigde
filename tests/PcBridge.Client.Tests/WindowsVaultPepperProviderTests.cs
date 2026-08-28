using PcBridge.Client.Services;
using PcBridge.Core.Security;

namespace PcBridge.Client.Tests;

public sealed class WindowsVaultPepperProviderTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "pcbridge-pepper-tests",
        Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Provider_creates_a_dpapi_protected_pepper_and_reloads_the_same_value()
    {
        var path = Path.Combine(_root, "secure.dat");
        var provider = new WindowsVaultPepperProvider();

        var created = await provider.GetOrCreateAsync(path);
        var protectedBytes = await File.ReadAllBytesAsync(path + ".hostkey");
        var reloaded = await provider.GetExistingAsync(path);

        Assert.Equal(32, created.Length);
        Assert.Equal(created, reloaded);
        Assert.NotEqual(created, protectedBytes);
        Assert.True(protectedBytes.Length > created.Length);
    }

    [Fact]
    public async Task Missing_sidecar_returns_null_without_creating_a_file()
    {
        var path = Path.Combine(_root, "secure.dat");
        var provider = new WindowsVaultPepperProvider();

        var existing = await provider.GetExistingAsync(path);

        Assert.Null(existing);
        Assert.False(File.Exists(path + ".hostkey"));
    }

    [Fact]
    public async Task Corrupt_sidecar_is_rejected_instead_of_being_replaced()
    {
        var path = Path.Combine(_root, "secure.dat");
        Directory.CreateDirectory(_root);
        await File.WriteAllBytesAsync(path + ".hostkey", [1, 2, 3, 4]);
        var provider = new WindowsVaultPepperProvider();

        await Assert.ThrowsAsync<VaultUnlockException>(() => provider.GetExistingAsync(path));
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, await File.ReadAllBytesAsync(path + ".hostkey"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
