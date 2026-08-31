using System.Reflection;

namespace PcBridge.Client.Distribution;

public static class AppVersionInfo
{
    public static string DisplayText { get; } = GetDisplayText(typeof(AppVersionInfo).Assembly);

    public static string GetDisplayText(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion
            .Split('+', 2)[0];
        var versionText = string.IsNullOrWhiteSpace(informational)
            ? assembly.GetName().Version?.ToString()
            : informational;
        if (!Version.TryParse(versionText, out var version))
        {
            return "버전 정보 없음";
        }
        return $"버전 {version.Major}.{version.Minor}.{version.Build}";
    }
}
