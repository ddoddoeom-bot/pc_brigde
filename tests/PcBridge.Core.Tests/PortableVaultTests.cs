using PcBridge.Core.Security;
using System.Security.Cryptography;

namespace PcBridge.Core.Tests;

public sealed class PortableVaultTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pcbridge-tests", Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData("")]
    [InlineData("1234567")]
    [InlineData("123456789")]
    [InlineData("abcdefgh")]
    public async Task Create_rejects_a_pin_that_is_not_exactly_eight_digits(string pin)
    {
        var profile = CreateProfile();

        var error = await Assert.ThrowsAsync<ArgumentException>(() =>
            PortableVault.CreateAsync(Path.Combine(_root, "secure.dat"), pin, profile));

        Assert.Equal("pin", error.ParamName);
    }

    [Fact]
    public async Task Unlock_round_trips_the_profile_with_the_correct_pin()
    {
        var path = Path.Combine(_root, "secure.dat");
        var profile = CreateProfile();

        await PortableVault.CreateAsync(path, "58319042", profile);
        var unlocked = await PortableVault.UnlockAsync(path, "58319042");

        Assert.Equal(profile, unlocked);
        Assert.DoesNotContain("58319042", await File.ReadAllTextAsync(path), StringComparison.Ordinal);
        Assert.DoesNotContain(profile.DeviceSecret, await File.ReadAllTextAsync(path), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unlock_rejects_a_wrong_pin_without_exposing_profile_data()
    {
        var path = Path.Combine(_root, "secure.dat");
        await PortableVault.CreateAsync(path, "58319042", CreateProfile());

        await Assert.ThrowsAsync<VaultUnlockException>(() => PortableVault.UnlockAsync(path, "11112222"));
    }

    [Fact]
    public async Task Protected_vault_round_trip_requires_the_same_host_pepper()
    {
        var path = Path.Combine(_root, "secure.dat");
        var profile = CreateProfile();
        var provider = new TestPepperProvider(Enumerable.Range(1, 32).Select(value => (byte)value).ToArray());

        await PortableVault.CreateProtectedAsync(path, "58319042", profile, provider);
        var unlocked = await PortableVault.UnlockProtectedAsync(path, "58319042", provider);

        Assert.Equal(profile, unlocked.Profile);
        Assert.False(unlocked.Migrated);
        Assert.Contains("\"Version\":2", await File.ReadAllTextAsync(path), StringComparison.Ordinal);
        await Assert.ThrowsAsync<VaultUnlockException>(() => PortableVault.UnlockProtectedAsync(
            path,
            "58319042",
            new TestPepperProvider(RandomNumberGenerator.GetBytes(32))));
    }

    [Fact]
    public async Task Legacy_v1_is_backed_up_once_and_atomically_migrated_to_v2()
    {
        var path = Path.Combine(_root, "secure.dat");
        var profile = CreateProfile();
        var provider = new TestPepperProvider(RandomNumberGenerator.GetBytes(32));
        await PortableVault.CreateAsync(path, "58319042", profile);
        var legacyBytes = await File.ReadAllBytesAsync(path);

        var first = await PortableVault.UnlockProtectedAsync(path, "58319042", provider);
        var backupPath = path + ".pre-v2.bak";
        var backupBytes = await File.ReadAllBytesAsync(backupPath);
        var second = await PortableVault.UnlockProtectedAsync(path, "58319042", provider);

        Assert.True(first.Migrated);
        Assert.False(second.Migrated);
        Assert.Equal(profile, first.Profile);
        Assert.Equal(profile, second.Profile);
        Assert.Equal(legacyBytes, backupBytes);
        Assert.Contains("\"Version\":2", await File.ReadAllTextAsync(path), StringComparison.Ordinal);
        Assert.Equal(1, provider.CreateCalls);
    }

    [Fact]
    public async Task Wrong_pin_on_v1_does_not_create_a_host_pepper_or_change_the_vault()
    {
        var path = Path.Combine(_root, "secure.dat");
        await PortableVault.CreateAsync(path, "58319042", CreateProfile());
        var original = await File.ReadAllBytesAsync(path);
        var provider = new TestPepperProvider(RandomNumberGenerator.GetBytes(32));

        await Assert.ThrowsAsync<VaultUnlockException>(() =>
            PortableVault.UnlockProtectedAsync(path, "11112222", provider));

        Assert.Equal(0, provider.CreateCalls);
        Assert.Equal(original, await File.ReadAllBytesAsync(path));
        Assert.False(File.Exists(path + ".pre-v2.bak"));
    }

    private static PortableProfile CreateProfile() => new(
        DeviceId: Guid.Parse("b150b265-ab46-4a0e-a444-e410e9a159ad"),
        DeviceSecret: "C28D5A53E0FB4D0B9AE0549C03685F34",
        DisplayName: "내 파일 USB",
        ServerUrl: "http://localhost:5084",
        ReceiveOnly: false,
        SoundsEnabled: true);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed class TestPepperProvider(byte[] pepper) : IVaultPepperProvider
    {
        private readonly byte[] _pepper = pepper;
        public int CreateCalls { get; private set; }

        public Task<byte[]?> GetExistingAsync(string vaultPath, CancellationToken ct = default) =>
            Task.FromResult<byte[]?>(_pepper.ToArray());

        public Task<byte[]> GetOrCreateAsync(string vaultPath, CancellationToken ct = default)
        {
            CreateCalls++;
            return Task.FromResult(_pepper.ToArray());
        }
    }
}
