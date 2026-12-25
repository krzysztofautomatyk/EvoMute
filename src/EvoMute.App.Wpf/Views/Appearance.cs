using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;
using EvoMute.Core;
using Color = System.Windows.Media.Color;

namespace EvoMute.Desktop.Views;

/// <summary>
/// Theme and accent of all windows. High Contrast of Windows goes before the chosen theme. Needs the application object
/// that the first window creates; the tray menu has <see cref="TrayAppearance"/>.
/// </summary>
internal static class Appearance
{
    private const string Personalize = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>
    /// The colours of the WPF-UI controls that are used as they are: sliders, scroll bars, menus, tool tips. Changed here and
    /// not through ApplicationThemeManager, which also replaces the background of every open window.
    /// </summary>
    private static readonly ResourceDictionary Library = new();

    /// <summary>The styles of all windows. Once, for the application object.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Load(System.Windows.Application app)
    {
        app.Resources.MergedDictionaries.Add(Library);
        app.Resources.MergedDictionaries.Add(new ControlsDictionary());
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/EvoMute.Wpf;component/Themes/Styles.xaml"),
        });
    }

    public static void Apply(AppSettings settings) =>
        Apply(settings, SystemParameters.HighContrast, SystemIsDark(), SystemParameters.WindowGlassColor);

    /// <summary>With the state of Windows given, so that tests do not depend on the computer.</summary>
    internal static void Apply(AppSettings settings, bool highContrast, bool systemIsDark, Color systemAccent)
    {
        var dark = settings.Theme == AppTheme.Dark || (settings.Theme == AppTheme.System && systemIsDark);
        Color? accent = settings.AccentColor switch
        {
            "" => null,
            AppSettings.SystemAccent => Color.FromRgb(systemAccent.R, systemAccent.G, systemAccent.B),
            var chosen => (Color)System.Windows.Media.ColorConverter.ConvertFromString(chosen),
        };

        var colors = highContrast ? Palette.HighContrast() : Palette.Of(dark, accent);
        var onDark = Palette.Contrast(colors["Bg"], Colors.White) > Palette.Contrast(colors["Bg"], Colors.Black);
        var source = new Uri("pack://application:,,,/Wpf.Ui;component/Resources/Theme/"
            + (highContrast ? onDark ? "HCBlack" : "HCWhite" : dark ? "Dark" : "Light") + ".xaml");
        if (Library.Source != source)
        {
            Library.Source = source;
        }

        if (!highContrast)
        {
            ApplicationAccentColorManager.Apply(colors["Switch"], dark ? ApplicationTheme.Dark : ApplicationTheme.Light);
        }

        var resources = System.Windows.Application.Current.Resources;
        foreach (var (name, color) in colors)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources["Evo." + name] = brush;
        }

        // Surfaces are told apart by their colour; a contrast theme has only lines for that.
        resources["Evo.CardBorder"] = new Thickness(highContrast ? 1 : 0);
    }

    private static bool SystemIsDark() => Registry.GetValue(Personalize, "AppsUseLightTheme", 1) is 0;
}
