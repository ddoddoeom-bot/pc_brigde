using PcBridge.Client.Appearance;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;
using MediaColor = System.Windows.Media.Color;

namespace PcBridge.Client.Tests;

public sealed class ThemePaletteTests
{
    [Fact]
    public void Catalog_contains_exactly_ten_unique_themes_with_toss_blue_default()
    {
        Assert.Equal(10, ThemePalette.All.Count);
        Assert.Equal(10, ThemePalette.All.Select(theme => theme.Key).Distinct().Count());
        Assert.Equal("toss-blue", ThemePalette.Default.Key);
    }

    [Fact]
    public void Catalog_uses_the_selected_compact_option_three_palette()
    {
        var expected = new (string Key, string Name, MediaColor Accent)[]
        {
            ("toss-blue", "블루", MediaColor.FromRgb(0x24, 0x6B, 0xFD)),
            ("turquoise", "터쿼이즈", MediaColor.FromRgb(0x00, 0x7A, 0x82)),
            ("green", "그린", MediaColor.FromRgb(0x23, 0x86, 0x36)),
            ("mustard", "머스타드", MediaColor.FromRgb(0x7A, 0x72, 0x00)),
            ("gold", "골드", MediaColor.FromRgb(0x93, 0x60, 0x00)),
            ("orange", "오렌지", MediaColor.FromRgb(0xC9, 0x4A, 0x12)),
            ("coral-red", "코랄 레드", MediaColor.FromRgb(0xC9, 0x3B, 0x3B)),
            ("pink", "핑크", MediaColor.FromRgb(0xC0, 0x27, 0x70)),
            ("purple", "퍼플", MediaColor.FromRgb(0x7C, 0x3A, 0xED)),
            ("charcoal", "차콜", MediaColor.FromRgb(0x44, 0x51, 0x5F))
        };

        Assert.Equal(expected, ThemePalette.All.Select(theme => (theme.Key, theme.DisplayName, theme.Accent)));
    }

    [Theory]
    [InlineData("sky", "turquoise")]
    [InlineData("teal", "turquoise")]
    [InlineData("lime", "mustard")]
    [InlineData("amber", "gold")]
    [InlineData("red", "coral-red")]
    public void Legacy_theme_keys_keep_a_close_equivalent(string legacyKey, string currentKey)
    {
        Assert.Equal(currentKey, ThemePalette.Get(legacyKey).Key);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("")]
    public void Unknown_theme_falls_back_to_toss_blue(string key)
    {
        Assert.Equal(ThemePalette.Default, ThemePalette.Get(key));
    }

    [Fact]
    public void Every_theme_keeps_white_accent_text_at_wcag_aa_contrast()
    {
        Assert.All(ThemePalette.All, theme =>
            Assert.True(
                ContrastRatio(theme.Accent, theme.OnAccent) >= 4.5,
                $"{theme.Key} contrast was {ContrastRatio(theme.Accent, theme.OnAccent):0.00}:1"));
    }

    [Theory]
    [InlineData("HeaderControlHoverBrush")]
    [InlineData("HeaderControlPressedBrush")]
    public void Every_theme_keeps_white_window_icons_visible_in_pointer_states(string resourceKey)
    {
        var document = XDocument.Parse(File.ReadAllText(FindThemeSourceFile()));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var value = document.Descendants().Single(element =>
            element.Name.LocalName == "SolidColorBrush" &&
            element.Attribute(xaml + "Key")?.Value == resourceKey)
            .Attribute("Color")?.Value;
        var overlay = (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(value ?? string.Empty)!;

        Assert.All(ThemePalette.All, theme =>
        {
            var renderedBackground = Composite(overlay, theme.Header);
            Assert.True(
                ContrastRatio(renderedBackground, theme.OnAccent) >= 4.5,
                $"{theme.Key} {resourceKey} contrast was {ContrastRatio(renderedBackground, theme.OnAccent):0.00}:1");
        });
    }

    [Fact]
    public void Applying_a_theme_replaces_all_six_appearance_tokens()
    {
        var resources = new ResourceDictionary();

        ThemeManager.Apply(resources, ThemePalette.Get("purple"));

        Assert.Equal(ThemePalette.Get("purple").Accent, AssertBrush(resources, "AccentBrush").Color);
        Assert.Equal(ThemePalette.Get("purple").AccentHover, AssertBrush(resources, "AccentHoverBrush").Color);
        Assert.Equal(ThemePalette.Get("purple").AccentSoft, AssertBrush(resources, "AccentSoftBrush").Color);
        Assert.Equal(ThemePalette.Get("purple").AccentBorder, AssertBrush(resources, "AccentBorderBrush").Color);
        Assert.Equal(ThemePalette.Get("purple").Header, AssertBrush(resources, "HeaderBrush").Color);
        Assert.Equal(ThemePalette.Get("purple").OnAccent, AssertBrush(resources, "OnAccentBrush").Color);
    }

    private static SolidColorBrush AssertBrush(ResourceDictionary resources, string key) =>
        Assert.IsType<SolidColorBrush>(resources[key]);

    private static double ContrastRatio(MediaColor left, MediaColor right)
    {
        var lighter = Math.Max(RelativeLuminance(left), RelativeLuminance(right));
        var darker = Math.Min(RelativeLuminance(left), RelativeLuminance(right));
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance(MediaColor color)
    {
        static double Channel(byte value)
        {
            var normalized = value / 255d;
            return normalized <= 0.04045
                ? normalized / 12.92
                : Math.Pow((normalized + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(color.R) +
               0.7152 * Channel(color.G) +
               0.0722 * Channel(color.B);
    }

    private static MediaColor Composite(MediaColor foreground, MediaColor background)
    {
        var alpha = foreground.A / 255d;
        static byte Blend(byte foreground, byte background, double alpha) =>
            (byte)Math.Round(foreground * alpha + background * (1 - alpha));

        return MediaColor.FromRgb(
            Blend(foreground.R, background.R, alpha),
            Blend(foreground.G, background.G, alpha),
            Blend(foreground.B, background.B, alpha));
    }

    private static string FindThemeSourceFile()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "PcBridge.Client", "Styles", "Theme.xaml");
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new FileNotFoundException("Theme.xaml 원본을 찾을 수 없습니다.");
    }
}
