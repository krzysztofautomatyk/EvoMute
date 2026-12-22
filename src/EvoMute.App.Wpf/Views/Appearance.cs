using System.Windows;
using Wpf.Ui.Appearance;
using EvoMute.Core;

namespace EvoMute.Desktop.Views;

/// <summary>Theme and accent of all windows. High Contrast of Windows goes before the chosen theme.</summary>
internal static class Appearance
{
    private static readonly HashSet<Window> Watched = [];

    public static void Apply(AppSettings settings)
    {
        var followSystem = SystemParameters.HighContrast || settings.Theme == AppTheme.System;
        foreach (var window in System.Windows.Application.Current.Windows.OfType<Window>())
        {
            Watch(window, followSystem);
        }

        if (followSystem)
        {
            ApplicationThemeManager.ApplySystemTheme(updateAccent: true);
        }
        else
        {
            ApplicationThemeManager.Apply(settings.Theme == AppTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light);
        }

        if (!SystemParameters.HighContrast && settings.AccentColor.Length > 0)
        {
            var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(settings.AccentColor);
            ApplicationAccentColorManager.Apply(color, ApplicationThemeManager.GetAppTheme());
        }
        else
        {
            ApplicationAccentColorManager.ApplySystemAccent();
        }

        // The tray menu comes from Windows Forms.
        System.Windows.Forms.Application.SetColorMode(followSystem ? System.Windows.Forms.SystemColorMode.System
            : settings.Theme == AppTheme.Dark ? System.Windows.Forms.SystemColorMode.Dark
            : System.Windows.Forms.SystemColorMode.Classic);
    }

    // The watcher would undo a chosen theme, so it only runs while the system is followed.
    private static void Watch(Window window, bool follow)
    {
        if (follow && Watched.Add(window))
        {
            window.Closed += (_, _) => Watched.Remove(window);
            SystemThemeWatcher.Watch(window);
        }
        else if (!follow && Watched.Remove(window) && window.IsLoaded)
        {
            SystemThemeWatcher.UnWatch(window);
        }
    }
}
