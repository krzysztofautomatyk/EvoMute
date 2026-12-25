using Microsoft.Win32;

namespace EvoMute.Desktop.Views;

/// <summary>"Text size" of the accessibility settings of Windows, which WPF does not follow by itself.</summary>
internal static class TextScale
{
    public static double Factor => Of(Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Accessibility", "TextScaleFactor", null));

    /// <param name="value">Percent, 100 to 225, or nothing when it was never changed.</param>
    internal static double Of(object? value) => value is int percent ? Math.Clamp(percent, 100, 225) / 100.0 : 1;
}
