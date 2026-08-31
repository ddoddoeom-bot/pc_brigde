using PcBridge.Core.Security;
using System.Text.Json;

namespace PcBridge.Core.Tests;

public sealed class PortableProfileMigrationTests
{
    [Fact]
    public void Legacy_profile_without_a_culture_uses_the_supported_operating_system_language()
    {
        var legacy = new PortableProfile(
            Guid.NewGuid(), "secret", "기존 PC", string.Empty, false, true);

        var result = PortableProfileMigrator.EnsureCurrent(legacy, "ko-KR");

        Assert.True(result.Changed);
        Assert.Equal("ko-KR", result.Profile.CultureName);
    }

    [Theory]
    [InlineData("ko-KR", "ko-KR")]
    [InlineData("en-US", "en-US")]
    [InlineData("fr-FR", "en-US")]
    [InlineData("", "en-US")]
    public void Profile_culture_is_restricted_to_the_two_supported_languages(
        string requested,
        string expected)
    {
        var profile = new PortableProfile(
            Guid.NewGuid(), "secret", "언어 PC", string.Empty, false, true,
            CultureName: requested);

        var result = PortableProfileMigrator.EnsureCurrent(profile, "en-US");

        Assert.Equal(expected, result.Profile.CultureName);
    }

    [Fact]
    public void Legacy_profile_json_without_a_theme_uses_toss_blue()
    {
        var profile = JsonSerializer.Deserialize<PortableProfile>("""
            {
              "DeviceId": "83fd0fb9-9403-481f-9c42-1b44144b8ccf",
              "DeviceSecret": "legacy-secret",
              "DisplayName": "기존 PC",
              "ServerUrl": "",
              "ReceiveOnly": false,
              "SoundsEnabled": true
            }
            """);

        Assert.NotNull(profile);
        Assert.Equal("toss-blue", profile.ThemeKey);
    }

    [Fact]
    public async Task Vault_round_trip_preserves_a_selected_theme()
    {
        var root = Path.Combine(Path.GetTempPath(), $"pcbridge-theme-vault-{Guid.NewGuid():N}");
        var vault = Path.Combine(root, "vault.dat");
        try
        {
            var profile = new PortableProfile(
                Guid.NewGuid(), "secret", "테마 PC", string.Empty, false, true,
                ThemeKey: "purple");

            await PortableVault.CreateAsync(vault, "12345678", profile);
            var reloaded = await PortableVault.UnlockAsync(vault, "12345678");

            Assert.Equal("purple", reloaded.ThemeKey);
            Assert.Equal(profile.DeviceId, reloaded.DeviceId);
            Assert.Equal(profile.DeviceSecret, reloaded.DeviceSecret);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void EnsureP2pIdentity_preserves_legacy_profile_and_adds_identity_once()
    {
        var legacy = new PortableProfile(
            Guid.Parse("83fd0fb9-9403-481f-9c42-1b44144b8ccf"),
            "legacy-device-secret",
            "집 PC",
            "http://localhost:5084",
            false,
            true);

        var first = PortableProfileMigrator.EnsureP2pIdentity(legacy);
        var second = PortableProfileMigrator.EnsureP2pIdentity(first.Profile);

        Assert.True(first.Changed);
        Assert.False(second.Changed);
        Assert.Equal(legacy.DeviceId, first.Profile.DeviceId);
        Assert.Equal(legacy.DeviceSecret, first.Profile.DeviceSecret);
        Assert.Equal(legacy.DisplayName, first.Profile.DisplayName);
        Assert.Equal(legacy.ServerUrl, first.Profile.ServerUrl);
        Assert.Equal(legacy.ReceiveOnly, first.Profile.ReceiveOnly);
        Assert.Equal(legacy.SoundsEnabled, first.Profile.SoundsEnabled);
        Assert.NotNull(first.Profile.P2pIdentity);
        Assert.Equal(first.Profile.P2pIdentity, second.Profile.P2pIdentity);
        Assert.Empty(first.Profile.TrustedPeers!);
        Assert.Equal("https://0.peerjs.com", first.Profile.P2pSettings!.SignalServerUrl);
    }

    [Fact]
    public void EnsureP2pIdentity_preserves_existing_trust_and_custom_signal_server()
    {
        var legacy = new PortableProfile(
            Guid.NewGuid(), "secret", "학원 PC", "http://localhost:5084", false, true);
        var migrated = PortableProfileMigrator.EnsureP2pIdentity(legacy).Profile;
        var trusted = new TrustedPeerProfile(
            Guid.NewGuid(), "와이프 PC", "FAMILY-PC", migrated.P2pIdentity!.PublicKeySpki,
            migrated.P2pIdentity.StablePeerId);
        var configured = migrated with
        {
            TrustedPeers = new Dictionary<Guid, TrustedPeerProfile> { [trusted.DeviceId] = trusted },
            P2pSettings = new P2pSettings("https://signal.example.com")
        };

        var result = PortableProfileMigrator.EnsureP2pIdentity(configured);

        Assert.False(result.Changed);
        Assert.Same(configured, result.Profile);
        Assert.Equal(trusted, result.Profile.TrustedPeers![trusted.DeviceId]);
        Assert.Equal("https://signal.example.com", result.Profile.P2pSettings!.SignalServerUrl);
    }

    [Fact]
    public void EnsureConnectionSpaces_adds_one_deterministic_legacy_relation_to_existing_trust()
    {
        using var localIdentity = PcBridge.Core.P2p.P2pIdentity.Create();
        using var remoteIdentity = PcBridge.Core.P2p.P2pIdentity.Create();
        var remoteId = Guid.Parse("8a27f8ef-c0b4-40dc-a816-c62269114067");
        var peer = new TrustedPeerProfile(
            remoteId,
            "학원 PC",
            "ACADEMY-PC",
            remoteIdentity.Profile.PublicKeySpki,
            remoteIdentity.Profile.StablePeerId);
        var profile = new PortableProfile(
            Guid.Parse("9bc2dff8-2d18-47ce-9ff6-7dbbfac65315"),
            "secret",
            "노트북",
            string.Empty,
            false,
            true,
            P2pIdentity: localIdentity.Profile,
            TrustedPeers: new Dictionary<Guid, TrustedPeerProfile> { [remoteId] = peer },
            P2pSettings: new P2pSettings("https://0.peerjs.com"));

        var first = PortableProfileMigrator.EnsureConnectionSpaces(profile);
        var second = PortableProfileMigrator.EnsureConnectionSpaces(first.Profile);

        Assert.True(first.Changed);
        var relation = Assert.Single(first.Profile.TrustedPeers![remoteId].SpaceRelations!);
        Assert.Equal("기존 직접 연결", relation.SpaceName);
        Assert.False(second.Changed);
        Assert.Equal(relation, Assert.Single(second.Profile.TrustedPeers![remoteId].SpaceRelations!));
        Assert.Empty(first.Profile.JoinedSpaces!);
    }
}
