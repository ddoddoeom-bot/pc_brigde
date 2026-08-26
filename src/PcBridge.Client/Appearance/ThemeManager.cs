using System.Windows;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;

namespace PcBridge.Client.Appearance;

public static class ThemeManager
{
    public static void Apply(ResourceDictionary resources, ThemePalette palette)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(palette);

        resources["AccentBrush"] = CreateBrush(palette.Accent);
        resources["AccentHoverBrush"] = CreateBrush(palette.AccentHover);
        resources["AccentSoftBrush"] = CreateBrush(palette.AccentSoft);
        resources["AccentBorderBrush"] = CreateBrush(palette.AccentBorder);
        resources["HeaderBrush"] = CreateBrush(palette.Header);
        resources["OnAccentBrush"] = CreateBrush(palette.OnAccent);
    }

    private static SolidColorBrush CreateBrush(MediaColor color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
