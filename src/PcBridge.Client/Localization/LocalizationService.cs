using PcBridge.Core.Security;
using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace PcBridge.Client.Localization;

public sealed class LocalizationService : ILocalizationService
{
    private static readonly ResourceManager Resources = new(
        "PcBridge.Client.Resources.Strings",
        typeof(LocalizationService).Assembly);
    private CultureInfo _culture;

    public LocalizationService(string? cultureName = null)
    {
        var normalized = string.IsNullOrWhiteSpace(cultureName)
            ? PortableProfileMigrator.NormalizeCultureName(null, CultureInfo.CurrentUICulture.Name)
            : NormalizeCultureName(cultureName);
        _culture = CultureInfo.GetCultureInfo(normalized);
    }

    public static LocalizationService Current { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key]
    {
        get
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            return Resources.GetString(key, _culture) ?? key;
        }
    }

    public string CultureName => _culture.Name;
    public CultureInfo Culture => _culture;

    public void SetCulture(string? cultureName)
    {
        var normalized = NormalizeCultureName(cultureName);
        if (string.Equals(_culture.Name, normalized, StringComparison.Ordinal)) return;
        _culture = CultureInfo.GetCultureInfo(normalized);
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _culture;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CultureName)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Culture)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }

    public string Format(string key, params object?[] arguments) =>
        string.Format(_culture, this[key], arguments);

    public static string NormalizeCultureName(string? cultureName) =>
        PortableProfileMigrator.NormalizeCultureName(cultureName, "en-US");
}
