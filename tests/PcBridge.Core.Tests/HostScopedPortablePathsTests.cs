using PcBridge.Core.Portable;

namespace PcBridge.Core.Tests;

public sealed class HostScopedPortablePathsTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "pcbridge-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Same_folder_uses_separate_runtime_files_for_each_windows_host()
    {
        var laptop = PortablePaths.CreateForHost(
            _root,
            HostKey.FromStableMachineId("laptop-machine-guid"));
        var academy = PortablePaths.CreateForHost(
            _root,
            HostKey.FromStableMachineId("academy-machine-guid"));

        Assert.NotEqual(laptop.VaultFile, academy.VaultFile);
        Assert.NotEqual(laptop.HistoryFile, academy.HistoryFile);
        Assert.NotEqual(laptop.TempDirectory, academy.TempDirectory);
        Assert.NotEqual(laptop.WebViewDataDirectory, academy.WebViewDataDirectory);
        Assert.Equal(laptop.DownloadDirectory, academy.DownloadDirectory);
        Assert.Contains(Path.Combine(".pcbridge", "hosts"), laptop.VaultFile);
        Assert.True(Directory.Exists(laptop.TempDirectory));
        Assert.True(Directory.Exists(academy.TempDirectory));
    }

    [Fact]
    public void Host_key_is_stable_lowercase_and_does_not_expose_the_machine_identifier()
    {
        const string machineId = "A1B2C3D4-PRIVATE-MACHINE-ID";

        var first = HostKey.FromStableMachineId(machineId);
        var second = HostKey.FromStableMachineId("  " + machineId + "  ");

        Assert.Equal(first, second);
        Assert.Equal(24, first.Length);
        Assert.Equal(first.ToLowerInvariant(), first);
        Assert.DoesNotContain("private", first, StringComparison.OrdinalIgnoreCase);
        Assert.Matches("^[0-9a-f]{24}$", first);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
