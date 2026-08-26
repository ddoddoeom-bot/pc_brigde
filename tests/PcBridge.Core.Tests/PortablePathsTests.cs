using PcBridge.Core.Portable;

namespace PcBridge.Core.Tests;

public sealed class PortablePathsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pcbridge-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Create_builds_all_runtime_directories_beside_the_executable()
    {
        var paths = PortablePaths.Create(_root);

        Assert.Equal(Path.Combine(_root, "다운로드"), paths.DownloadDirectory);
        Assert.Equal(Path.Combine(_root, ".pcbridge"), paths.DataDirectory);
        Assert.Equal(Path.Combine(_root, ".pcbridge", "temp"), paths.TempDirectory);
        Assert.Equal(Path.Combine(_root, ".pcbridge", "logs"), paths.LogsDirectory);
        Assert.Equal(Path.Combine(_root, ".pcbridge", "history.json"), paths.HistoryFile);
        Assert.Equal(Path.Combine(_root, ".pcbridge", "webview"), paths.WebViewDataDirectory);
        Assert.True(Directory.Exists(paths.DownloadDirectory));
        Assert.True(Directory.Exists(paths.TempDirectory));
        Assert.True(Directory.Exists(paths.LogsDirectory));
        Assert.True(Directory.Exists(paths.WebViewDataDirectory));
    }

    [Fact]
    public void Create_uses_the_new_base_directory_when_a_portable_folder_moves()
    {
        var movedRoot = Path.Combine(_root, "moved-usb");

        var paths = PortablePaths.Create(movedRoot);

        Assert.StartsWith(Path.GetFullPath(movedRoot), paths.VaultFile, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("C:\\Program Files", paths.VaultFile, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
