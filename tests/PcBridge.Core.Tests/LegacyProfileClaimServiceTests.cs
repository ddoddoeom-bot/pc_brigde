using PcBridge.Core.Portable;
using PcBridge.Core.Security;

namespace PcBridge.Core.Tests;

public sealed class LegacyProfileClaimServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "pcbridge-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task First_host_claims_legacy_vault_but_a_different_host_cannot_clone_it()
    {
        var laptopKey = HostKey.FromStableMachineId("laptop-machine-guid");
        var academyKey = HostKey.FromStableMachineId("academy-machine-guid");
        var laptop = PortablePaths.CreateForHost(_root, laptopKey);
        var academy = PortablePaths.CreateForHost(_root, academyKey);
        var legacy = LegacyProfile();
        await PortableVault.CreateAsync(laptop.LegacyVaultFile, "12345678", legacy);

        var claimed = await LegacyProfileClaimService.ClaimAsync(
            laptop,
            "12345678",
            laptopKey);

        Assert.Equal(laptopKey, claimed.BoundHostKey);
        Assert.True(File.Exists(laptop.VaultFile));
        Assert.True(File.Exists(laptop.LegacyVaultFile));
        Assert.True(File.Exists(laptop.LegacyVaultFile + ".pre-hosts.bak"));
        Assert.Equal(LegacyProfileState.ClaimedByAnotherHost,
            LegacyProfileClaimService.GetState(academy, academyKey));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            LegacyProfileClaimService.ClaimAsync(academy, "12345678", academyKey));
        Assert.False(File.Exists(academy.VaultFile));
    }

    [Fact]
    public async Task Wrong_pin_does_not_create_a_claim_or_host_vault()
    {
        var hostKey = HostKey.FromStableMachineId("laptop-machine-guid");
        var paths = PortablePaths.CreateForHost(_root, hostKey);
        await PortableVault.CreateAsync(paths.LegacyVaultFile, "12345678", LegacyProfile());

        await Assert.ThrowsAsync<VaultUnlockException>(() =>
            LegacyProfileClaimService.ClaimAsync(paths, "87654321", hostKey));

        Assert.Equal(LegacyProfileState.Claimable,
            LegacyProfileClaimService.GetState(paths, hostKey));
        Assert.False(File.Exists(paths.VaultFile));
        Assert.False(File.Exists(paths.LegacyClaimFile));
    }

    [Fact]
    public async Task Resetting_the_host_that_claimed_a_legacy_profile_does_not_make_it_claimable_again()
    {
        var hostKey = HostKey.FromStableMachineId("laptop-machine-guid");
        var paths = PortablePaths.CreateForHost(_root, hostKey);
        await PortableVault.CreateAsync(paths.LegacyVaultFile, "12345678", LegacyProfile());
        await LegacyProfileClaimService.ClaimAsync(paths, "12345678", hostKey);

        await LegacyProfileClaimService.RetireForHostAsync(paths, hostKey);

        Assert.Equal(LegacyProfileState.CurrentHostProfile,
            LegacyProfileClaimService.GetState(paths, hostKey));
        Assert.False(File.Exists(paths.LegacyVaultFile));
        Assert.False(File.Exists(paths.LegacyClaimFile));
        Assert.False(File.Exists(paths.LegacyVaultFile + ".pre-hosts.bak"));
    }

    private static PortableProfile LegacyProfile() => new(
        Guid.Parse("0fb00e26-f925-469f-9b64-542fed706bb1"),
        "legacy-secret",
        "노트북",
        string.Empty,
        false,
        true);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
