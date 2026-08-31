using System.Reflection;
using PcBridge.Client.Localization;

namespace PcBridge.Client.Distribution;

public static class AppVersionInfo
{
    public static string DisplayText { get; } = GetDisplayText(typeof(AppVersionInfo).Assembly);

    public static string GetDisplayText(Assembly assembly)
    {
        var version = GetVersionNumber(assembly);
        if (version is null)
        {
            return "버전 정보 없음";
        }
        return $"버전 {version}";
    }

    public static string GetDisplayText(Assembly assembly, ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(localization);
        var version = GetVersionNumber(assembly);
        if (version is null)
            return localization["VersionUnavailable"];
        return localization.Format("VersionFormat", version);
    }

    public static string? GetVersionNumber(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion
            .Split('+', 2)[0];
        var versionText = string.IsNullOrWhiteSpace(informational)
            ? assembly.GetName().Version?.ToString()
            : informational;
        return Version.TryParse(versionText, out var version)
            ? $"{version.Major}.{version.Minor}.{version.Build}"
            : null;
    }
}
