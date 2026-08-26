using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;

namespace PcBridge.Client.Appearance;

public static class ThemeColorMath
{
    public static MediaColor Blend(MediaColor left, MediaColor right, double amount)
    {
        var ratio = Math.Clamp(amount, 0, 1);
        return MediaColor.FromArgb(
            Interpolate(left.A, right.A, ratio),
            Interpolate(left.R, right.R, ratio),
            Interpolate(left.G, right.G, ratio),
            Interpolate(left.B, right.B, ratio));
    }

    private static byte Interpolate(byte left, byte right, double amount) =>
        (byte)Math.Clamp(Math.Round(left + (right - left) * amount), byte.MinValue, byte.MaxValue);
}
