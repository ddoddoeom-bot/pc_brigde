using PcBridge.Core.Portable;
using System.IO;

namespace PcBridge.Client.Distribution;

public static class RuntimePathProvider
{
    public static PortablePaths Create(string hostKey)
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var localAppData = ResolveInstalledLocalAppDataDirectory(
            userProfile,
            Environment.GetEnvironmentVariable("LOCALAPPDATA"),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        var downloads = Path.Combine(userProfile, "Downloads");
        return CreateFor(
            DistributionMode.Current,
            hostKey,
            AppContext.BaseDirectory,
            localAppData,
            downloads);
    }

    public static string ResolveInstalledLocalAppDataDirectory(
        string? environmentLocalAppData,
        string knownFolderLocalAppData)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(knownFolderLocalAppData);
        var candidate = !string.IsNullOrWhiteSpace(environmentLocalAppData) &&
            Path.IsPathRooted(environmentLocalAppData)
                ? environmentLocalAppData
                : knownFolderLocalAppData;
        return Path.GetFullPath(candidate);
    }

    public static string ResolveInstalledLocalAppDataDirectory(
        string userProfile,
        string? environmentLocalAppData,
        string knownFolderLocalAppData)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userProfile);
        var resolved = ResolveInstalledLocalAppDataDirectory(
            environmentLocalAppData,
            knownFolderLocalAppData);
        var separator = Path.DirectorySeparatorChar;
        var packagesMarker = $"{separator}Packages{separator}";
        var localCacheMarker = $"{separator}LocalCache{separator}Local";
        var isPackagedLocalCache = resolved.Contains(
                packagesMarker,
                StringComparison.OrdinalIgnoreCase) &&
            resolved.Contains(localCacheMarker, StringComparison.OrdinalIgnoreCase);
        return isPackagedLocalCache
            ? Path.Combine(Path.GetFullPath(userProfile), "AppData", "Local")
            : resolved;
    }

    public static PortablePaths CreateFor(
        AppDistributionKind distribution,
        string hostKey,
        string executableDirectory,
        string localAppDataDirectory,
        string downloadsDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executableDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(localAppDataDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(downloadsDirectory);

        if (distribution == AppDistributionKind.Portable)
        {
            return PortablePaths.CreateForHost(executableDirectory, hostKey);
        }

        var installedRoot = Path.Combine(localAppDataDirectory, "PCBridge");
        var installedDownloads = Path.Combine(downloadsDirectory, "PCBridge");
        return PortablePaths.CreateForHost(installedRoot, installedDownloads, hostKey);
    }
}
