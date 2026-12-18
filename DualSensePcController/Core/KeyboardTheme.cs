using MediaColor = System.Windows.Media.Color;

namespace DualSensePcController.Core;

public readonly record struct KeyboardTheme(
    MediaColor Shell,
    MediaColor Key,
    MediaColor Pressed,
    MediaColor Accent,
    MediaColor Ink,
    MediaColor Line,
    MediaColor Chip,
    int Radius)
{
    public static KeyboardTheme For(string style) => KeyboardStyles.Normalize(style) switch
    {
        KeyboardStyles.Light => new(
            MediaColor.FromRgb(0xF7, 0xF4, 0xEE),
            MediaColor.FromRgb(0xFF, 0xFC, 0xF8),
            MediaColor.FromRgb(0xE7, 0xE1, 0xD6),
            MediaColor.FromRgb(0x2F, 0x6F, 0xED),
            MediaColor.FromRgb(0x1C, 0x19, 0x15),
            MediaColor.FromRgb(0xD5, 0xCF, 0xC3),
            MediaColor.FromRgb(0xFF, 0xF9, 0xF2),
            10),
        KeyboardStyles.Plain => new(
            MediaColor.FromRgb(0x0E, 0x0E, 0x0E),
            MediaColor.FromRgb(0x0E, 0x0E, 0x0E),
            MediaColor.FromRgb(0x2A, 0x2A, 0x2A),
            MediaColor.FromRgb(0xF5, 0xF5, 0xF5),
            MediaColor.FromRgb(0xF5, 0xF5, 0xF5),
            MediaColor.FromRgb(0xF5, 0xF5, 0xF5),
            MediaColor.FromRgb(0x0E, 0x0E, 0x0E),
            0),
        _ => new(
            MediaColor.FromRgb(0x12, 0x14, 0x18),
            MediaColor.FromRgb(0x2C, 0x31, 0x3A),
            MediaColor.FromRgb(0x46, 0x50, 0x66),
            MediaColor.FromRgb(0x3D, 0x8B, 0xFD),
            MediaColor.FromRgb(0xF4, 0xF7, 0xFB),
            MediaColor.FromRgb(0x46, 0x4E, 0x5C),
            MediaColor.FromRgb(0x1E, 0x23, 0x2B),
            8)
    };
}
