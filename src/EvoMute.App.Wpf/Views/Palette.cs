using System.Windows;
using System.Windows.Media;
using Color = System.Windows.Media.Color;

namespace EvoMute.Desktop.Views;

/// <summary>
/// Every colour of the interface, by the name XAML uses with the prefix "Evo.". The values of the two themes come from the
/// design pack (tokens.json, MASTER.webp); an accent chosen by the user replaces the violet and is made readable.
/// </summary>
internal static class Palette
{
    public static readonly Color Violet = Rgb(0x6948DC);

    /// <summary>The least contrast of text on its background (WCAG 2.2 AA).</summary>
    public const double TextContrast = 4.5;

    public static IReadOnlyDictionary<string, Color> Of(bool dark, Color? accent = null)
    {
        var colors = dark ? Dark() : Light();
        if (accent is { } chosen && chosen != Violet)
        {
            var bg = colors["Bg"];
            var active = Mix(bg, chosen, dark ? 0.24 : 0.14);
            colors["Primary"] = chosen;
            colors["OnPrimary"] = Contrast(Colors.White, chosen) >= TextContrast ? Colors.White : Better(chosen);
            // Away from the text, so that it stays readable under the pointer.
            colors["PrimaryHover"] = Mix(chosen, colors["OnPrimary"] == Colors.White ? Colors.Black : Colors.White, 0.12);
            colors["Switch"] = ReadableNonText(chosen, dark, colors["Surface"]);
            colors["Active"] = active;
            colors["ActiveText"] = Readable(chosen, dark, active);
            colors["ActiveIcon"] = colors["ActiveText"];
            colors["AccentIcon"] = Readable(chosen, dark, colors["Surface"], bg);
            colors["Selected"] = colors["AccentIcon"];
        }

        return colors;
    }

    /// <summary>The colours of the contrast theme chosen in Windows, and nothing else.</summary>
    public static IReadOnlyDictionary<string, Color> HighContrast() => new Dictionary<string, Color>
    {
        ["Bg"] = SystemColors.WindowColor,
        ["Surface"] = SystemColors.WindowColor,
        ["SurfaceHover"] = SystemColors.WindowColor,
        ["CardStroke"] = SystemColors.WindowTextColor,
        ["Hero"] = SystemColors.WindowColor,
        ["Popup"] = SystemColors.WindowColor,
        ["Secondary"] = SystemColors.ControlColor,
        ["SecondaryHover"] = SystemColors.ControlColor,
        ["SecondaryText"] = SystemColors.ControlTextColor,
        ["Primary"] = SystemColors.HighlightColor,
        ["PrimaryHover"] = SystemColors.HighlightColor,
        ["OnPrimary"] = SystemColors.HighlightTextColor,
        ["Switch"] = SystemColors.HighlightColor,
        ["SwitchOff"] = SystemColors.WindowColor,
        ["KnobOff"] = SystemColors.WindowTextColor,
        ["Active"] = SystemColors.HighlightColor,
        ["ActiveText"] = SystemColors.HighlightTextColor,
        ["ActiveIcon"] = SystemColors.HighlightTextColor,
        ["AccentIcon"] = SystemColors.WindowTextColor,
        ["Text"] = SystemColors.WindowTextColor,
        ["Muted"] = SystemColors.WindowTextColor,
        ["Line"] = SystemColors.WindowTextColor,
        ["Stroke"] = SystemColors.WindowTextColor,
        ["Green"] = SystemColors.WindowTextColor,
        ["Warning"] = SystemColors.WindowTextColor,
        ["Error"] = SystemColors.WindowTextColor,
        ["Info"] = SystemColors.WindowTextColor,
        ["Selected"] = SystemColors.WindowTextColor, // 3 wide, the other cards have 1
        ["MeterTrack"] = SystemColors.WindowColor,
        ["MeterFill"] = SystemColors.HighlightColor,
    };

    private static Dictionary<string, Color> Dark() => new()
    {
        ["Bg"] = Rgb(0x131519),
        ["Surface"] = Rgb(0x23242A),
        ["SurfaceHover"] = Rgb(0x2A2B32),
        ["CardStroke"] = Rgb(0x23242A),
        ["Hero"] = Rgb(0x1E2525),
        ["Popup"] = Rgb(0x2B2C34),
        ["Secondary"] = Rgb(0x2B2B35),
        ["SecondaryHover"] = Rgb(0x363642),
        ["SecondaryText"] = Rgb(0xF2F2F5),
        ["Primary"] = Violet,
        ["PrimaryHover"] = Rgb(0x7657E0),
        ["OnPrimary"] = Colors.White,
        ["Switch"] = Rgb(0x7854DB),
        ["SwitchOff"] = Rgb(0x393A40),
        ["KnobOff"] = Colors.White,
        ["Active"] = Rgb(0x292240),
        ["ActiveText"] = Rgb(0xCFC1FF),
        ["ActiveIcon"] = Rgb(0xB7A2FF),
        ["AccentIcon"] = Rgb(0xB7A2FF),
        ["Text"] = Rgb(0xF2F2F5),
        ["Muted"] = Rgb(0xB9BBC5),
        ["Line"] = Rgb(0x393A40),
        ["Stroke"] = Rgb(0x858894),
        ["Green"] = Rgb(0x65D5AC),
        ["Warning"] = Rgb(0xF1C36D),
        ["Error"] = Rgb(0xFF858D),
        ["Info"] = Rgb(0x72A8FF),
        ["Selected"] = Rgb(0xB7A2FF),
        ["MeterTrack"] = Rgb(0x393A40),
        ["MeterFill"] = Rgb(0x65D5AC),
    };

    private static Dictionary<string, Color> Light() => new()
    {
        ["Bg"] = Rgb(0xF5F5F8),
        ["Surface"] = Colors.White,
        ["SurfaceHover"] = Rgb(0xF0EFF6),
        ["CardStroke"] = Colors.White,
        ["Hero"] = Rgb(0xE3F3EB),
        ["Popup"] = Colors.White,
        ["Secondary"] = Rgb(0xE6E6EE),
        ["SecondaryHover"] = Rgb(0xDADAE5),
        ["SecondaryText"] = Rgb(0x202128),
        ["Primary"] = Rgb(0x6240C5),
        ["PrimaryHover"] = Rgb(0x5535B0),
        ["OnPrimary"] = Colors.White,
        ["Switch"] = Rgb(0x6240C5),
        ["SwitchOff"] = Rgb(0xE6E6EE),
        ["KnobOff"] = Rgb(0x535664),
        ["Active"] = Rgb(0xEAE3FC),
        ["ActiveText"] = Rgb(0x4B2FA0),
        ["ActiveIcon"] = Rgb(0x6240C5),
        ["AccentIcon"] = Rgb(0x6240C5),
        ["Text"] = Rgb(0x202128),
        ["Muted"] = Rgb(0x535664),
        ["Line"] = Rgb(0xD5D5DF),
        ["Stroke"] = Rgb(0x7C7F8C),
        ["Green"] = Rgb(0x176B4B),
        ["Warning"] = Rgb(0x805300),
        ["Error"] = Rgb(0xB42332),
        ["Info"] = Rgb(0x245CB8),
        ["Selected"] = Rgb(0x6240C5),
        ["MeterTrack"] = Rgb(0xD5D5DF),
        ["MeterFill"] = Rgb(0x176B4B),
    };

    /// <summary>Contrast ratio of WCAG, 1 to 21.</summary>
    public static double Contrast(Color a, Color b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static Color Better(Color background) =>
        Contrast(Colors.White, background) >= Contrast(Rgb(0x131519), background) ? Colors.White : Rgb(0x131519);

    // Lighter on dark and darker on light, until it can be read on all of them.
    private static Color Readable(Color color, bool dark, params Color[] backgrounds) =>
        ReadableRatio(color, dark, TextContrast, backgrounds);

    // Non-text UI controls (switches, indicators) require at least 3:1 contrast (WCAG 1.4.11).
    private static Color ReadableNonText(Color color, bool dark, params Color[] backgrounds) =>
        ReadableRatio(color, dark, 3.0, backgrounds);

    private static Color ReadableRatio(Color color, bool dark, double ratio, params Color[] backgrounds)
    {
        var goal = dark ? Colors.White : Colors.Black;
        for (var share = 0.0; share < 1; share += 0.05)
        {
            var mixed = Mix(color, goal, share);
            if (backgrounds.All(b => Contrast(mixed, b) >= ratio))
            {
                return mixed;
            }
        }

        return goal;
    }

    private static Color Mix(Color from, Color to, double share)
    {
        byte Part(byte a, byte b) => (byte)Math.Round(a + ((b - a) * share));
        return Color.FromRgb(Part(from.R, to.R), Part(from.G, to.G), Part(from.B, to.B));
    }

    private static double Luminance(Color c)
    {
        static double Linear(byte value)
        {
            var part = value / 255.0;
            return part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Linear(c.R)) + (0.7152 * Linear(c.G)) + (0.0722 * Linear(c.B));
    }

    private static Color Rgb(int value) => Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
}
