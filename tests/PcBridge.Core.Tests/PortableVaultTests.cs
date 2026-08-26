using PcBridge.Core.Security;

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
}
