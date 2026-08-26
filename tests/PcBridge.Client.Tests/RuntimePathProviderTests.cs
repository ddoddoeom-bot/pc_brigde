using PcBridge.Client.Distribution;
using PcBridge.Core.Portable;

namespace PcBridge.Client.Tests;

public sealed class RuntimePathProviderTests : IDisposable
{
    private const string HostKey = "0123456789abcdef01234567";
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "pcbridge-runtime-path-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Portable_mode_keeps_profile_and_downloads_beside_the_executable()
    {
        var executable = Path.Combine(_root, "portable");
        var paths = RuntimePathProvider.CreateFor(
            AppDistributionKind.Portable,
            HostKey,
            executable,
            Path.Combine(_root, "local"),
            Path.Combine(_root, "downloads"));

        Assert.Equal(Path.GetFullPath(executable), paths.BaseDirectory);
        Assert.Equal(Path.Combine(Path.GetFullPath(executable), "다운로드"), paths.DownloadDirectory);
        Assert.StartsWith(Path.Combine(Path.GetFullPath(executable), ".pcbridge"), paths.DataDirectory);
    }

    [Fact]
    public void Installed_mode_uses_local_app_data_and_the_user_downloads_folder()
    {
        var localAppData = Path.Combine(_root, "local");
        var downloads = Path.Combine(_root, "downloads");
        var paths = RuntimePathProvider.CreateFor(
            AppDistributionKind.Installed,
            HostKey,
            Path.Combine(_root, "program"),
            localAppData,
            downloads);

        Assert.Equal(Path.Combine(Path.GetFullPath(localAppData), "PCBridge"), paths.BaseDirectory);
        Assert.Equal(Path.Combine(Path.GetFullPath(downloads), "PCBridge"), paths.DownloadDirectory);
        Assert.StartsWith(Path.Combine(Path.GetFullPath(localAppData), "PCBridge", ".pcbridge"), paths.DataDirectory);
    }

    [Fact]
    public void Installed_and_portable_profiles_cannot_resolve_to_the_same_vault()
    {
        var portable = RuntimePathProvider.CreateFor(
            AppDistributionKind.Portable,
            HostKey,
            Path.Combine(_root, "program"),
            Path.Combine(_root, "local"),
            Path.Combine(_root, "downloads"));
        var installed = RuntimePathProvider.CreateFor(
            AppDistributionKind.Installed,
            HostKey,
            Path.Combine(_root, "program"),
            Path.Combine(_root, "local"),
            Path.Combine(_root, "downloads"));

        Assert.NotEqual(portable.VaultFile, installed.VaultFile);
        Assert.NotEqual(portable.DownloadDirectory, installed.DownloadDirectory);
    }

    [Fact]
    public void Installed_data_root_prefers_LOCALAPPDATA_environment_over_a_virtualized_known_folder()
    {
        var physicalLocalAppData = Path.Combine(_root, "physical-local-app-data");
        var virtualizedKnownFolder = Path.Combine(_root, "package-local-cache");

        var resolved = RuntimePathProvider.ResolveInstalledLocalAppDataDirectory(
            physicalLocalAppData,
            virtualizedKnownFolder);

        Assert.Equal(Path.GetFullPath(physicalLocalAppData), resolved);
    }

    [Fact]
    public void Installed_data_root_escapes_a_packaged_parent_local_cache()
    {
        var userProfile = Path.Combine(_root, "Users", "owner");
        var virtualizedLocalAppData = Path.Combine(
            userProfile,
            "AppData",
            "Local",
            "Packages",
            "Host.App_123",
            "LocalCache",
            "Local");

        var resolved = RuntimePathProvider.ResolveInstalledLocalAppDataDirectory(
            userProfile,
            virtualizedLocalAppData,
            virtualizedLocalAppData);

        Assert.Equal(Path.Combine(Path.GetFullPath(userProfile), "AppData", "Local"), resolved);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
