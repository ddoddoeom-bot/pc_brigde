using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;

namespace PcBridge.Client.Appearance;

public sealed record ThemePalette(
    string Key,
    string DisplayName,
    MediaColor Accent,
    MediaColor AccentHover,
    MediaColor AccentSoft,
    MediaColor AccentBorder,
    MediaColor Header,
    MediaColor OnAccent)
{
    public static IReadOnlyList<ThemePalette> All { get; } =
    [
        Create("toss-blue", "블루", 0x24, 0x6B, 0xFD),
        Create("turquoise", "터쿼이즈", 0x00, 0x7A, 0x82),
        Create("green", "그린", 0x23, 0x86, 0x36),
        Create("mustard", "머스타드", 0x7A, 0x72, 0x00),
        Create("gold", "골드", 0x93, 0x60, 0x00),
        Create("orange", "오렌지", 0xC9, 0x4A, 0x12),
        Create("coral-red", "코랄 레드", 0xC9, 0x3B, 0x3B),
        Create("pink", "핑크", 0xC0, 0x27, 0x70),
        Create("purple", "퍼플", 0x7C, 0x3A, 0xED),
        Create("charcoal", "차콜", 0x44, 0x51, 0x5F)
    ];

    private static IReadOnlyDictionary<string, string> LegacyAliases { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["sky"] = "turquoise",
            ["teal"] = "turquoise",
            ["lime"] = "mustard",
            ["amber"] = "gold",
            ["red"] = "coral-red"
        };

    public static ThemePalette Default => All[0];

    public static ThemePalette Get(string? key)
    {
        var current = All.FirstOrDefault(theme =>
            string.Equals(theme.Key, key, StringComparison.OrdinalIgnoreCase));
        if (current is not null) return current;

        if (key is not null && LegacyAliases.TryGetValue(key, out var mappedKey))
        {
            return All.First(theme => string.Equals(theme.Key, mappedKey, StringComparison.OrdinalIgnoreCase));
        }

        return Default;
    }

    private static ThemePalette Create(string key, string displayName, byte red, byte green, byte blue)
    {
        var accent = MediaColor.FromRgb(red, green, blue);
        return new ThemePalette(
            key,
            displayName,
            accent,
            ThemeColorMath.Blend(accent, Colors.Black, 0.18),
            ThemeColorMath.Blend(accent, Colors.White, 0.91),
            ThemeColorMath.Blend(accent, Colors.White, 0.72),
            ThemeColorMath.Blend(accent, Colors.Black, 0.55),
            Colors.White);
    }
}
