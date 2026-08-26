namespace PcBridge.Core.Portable;

public sealed record PortablePaths(
    string BaseDirectory,
    string DownloadDirectory,
    string RootDataDirectory,
    string DataDirectory,
    string TempDirectory,
    string LogsDirectory,
    string WebViewDataDirectory,
    string HistoryFile,
    string VaultFile,
    string LegacyVaultFile,
    string LegacyClaimFile,
    string? HostKey)
{
    public static PortablePaths Create(string baseDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);

        var root = Path.GetFullPath(baseDirectory);
        var rootData = Path.Combine(root, ".pcbridge");
        return CreateCore(root, Path.Combine(root, "다운로드"), rootData, rootData, null);
    }

    public static PortablePaths CreateForHost(string baseDirectory, string hostKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        var root = Path.GetFullPath(baseDirectory);
        return CreateForHost(root, Path.Combine(root, "다운로드"), hostKey);
    }

    public static PortablePaths CreateForHost(
        string baseDirectory,
        string downloadDirectory,
        string hostKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(downloadDirectory);
        var normalizedHostKey = Portable.HostKey.Validate(hostKey);
        var root = Path.GetFullPath(baseDirectory);
        var downloads = Path.GetFullPath(downloadDirectory);
        var rootData = Path.Combine(root, ".pcbridge");
        var hostData = Path.Combine(rootData, "hosts", normalizedHostKey);
        return CreateCore(root, downloads, rootData, hostData, normalizedHostKey);
    }

    private static PortablePaths CreateCore(
        string root,
        string downloads,
        string rootData,
        string data,
        string? hostKey)
    {
        var temp = Path.Combine(data, "temp");
        var logs = Path.Combine(data, "logs");
        var webView = Path.Combine(data, "webview");

        Directory.CreateDirectory(root);
        Directory.CreateDirectory(downloads);
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(temp);
        Directory.CreateDirectory(logs);
        Directory.CreateDirectory(webView);

        return new PortablePaths(
            root,
            downloads,
            rootData,
            data,
            temp,
            logs,
            webView,
            Path.Combine(data, "history.json"),
            Path.Combine(data, "secure.dat"),
            Path.Combine(rootData, "secure.dat"),
            Path.Combine(rootData, "legacy-owner.json"),
            hostKey);
    }
}
