using PcBridge.Client.Appearance;
using System.Windows.Media;

namespace PcBridge.Client.ViewModels;

public sealed class ThemeOptionViewModel : ObservableObject
{
    private bool _isSelected;

    public ThemeOptionViewModel(ThemePalette palette)
    {
        Key = palette.Key;
        DisplayName = palette.DisplayName;
        var brush = new SolidColorBrush(palette.Accent);
        brush.Freeze();
        SwatchBrush = brush;
    }

    public string Key { get; }
    public string DisplayName { get; }
    public SolidColorBrush SwatchBrush { get; }
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
}
