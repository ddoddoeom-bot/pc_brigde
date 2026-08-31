using System.ComponentModel;
using System.Globalization;

namespace PcBridge.Client.Localization;

public interface ILocalizationService : INotifyPropertyChanged
{
    string this[string key] { get; }
    string CultureName { get; }
    CultureInfo Culture { get; }
    void SetCulture(string? cultureName);
    string Format(string key, params object?[] arguments);
}
