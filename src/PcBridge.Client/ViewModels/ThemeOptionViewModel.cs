using PcBridge.Client.Appearance;
using PcBridge.Client.Localization;
using System.Windows.Media;

namespace PcBridge.Client.ViewModels;

public sealed class ThemeOptionViewModel : ObservableObject
{
    private bool _isSelected;
    private readonly ILocalizationService _localization;

    public ThemeOptionViewModel(ThemePalette palette, ILocalizationService? localization = null)
    {
        _localization = localization ?? LocalizationService.Current;
        Key = palette.Key;
        var brush = new SolidColorBrush(palette.Accent);
        brush.Freeze();
        SwatchBrush = brush;
    }

    public string Key { get; }
    public string DisplayName => _localization[Key switch
    {
        "toss-blue" => "ThemeTossBlue",
        "turquoise" => "ThemeTurquoise",
        "green" => "ThemeGreen",
        "mustard" => "ThemeMustard",
        "gold" => "ThemeGold",
        "orange" => "ThemeOrange",
        "coral-red" => "ThemeCoralRed",
        "pink" => "ThemePink",
        "purple" => "ThemePurple",
        "charcoal" => "ThemeCharcoal",
        _ => "ThemeTossBlue"
    }];
    public SolidColorBrush SwatchBrush { get; }
    public string AutomationName => _localization.Format("ThemeColorA11yFormat", DisplayName);
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(AutomationName));
    }
}
