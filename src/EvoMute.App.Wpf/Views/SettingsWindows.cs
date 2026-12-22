using Microsoft.Extensions.DependencyInjection;
using EvoMute.Core;
using EvoMute.Infrastructure;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Views;

/// <summary>At most one window of each kind; it is built when opened and released when closed.</summary>
internal sealed class SettingsWindows(IServiceProvider services, TrayViewModel tray, IUiDispatcher ui)
{
    private SettingsWindow? _window;
    private ApplicationsWindow? _applications;
    private ProfilesWindow? _profiles;

    public void ShowProfiles()
    {
        if (_profiles is null)
        {
            Localizer.Instance.Refresh();
            var model = new ProfilesViewModel(
                services.GetRequiredService<SettingsService>(), services.GetRequiredService<IDialogs>());
            _profiles = new ProfilesWindow(model);
            _profiles.Closed += (_, _) =>
            {
                model.Dispose();
                _profiles = null;
            };
        }

        Bring(_profiles);
    }

    public void ShowApplications()
    {
        if (_applications is null)
        {
            Localizer.Instance.Refresh();
            var model = new ApplicationsViewModel(
                services.GetRequiredService<SettingsService>(),
                services.GetRequiredService<IAudioOutputs>(),
                services.GetRequiredService<IDialogs>(),
                new TimerDebouncer());
            _applications = new ApplicationsWindow(model);
            _applications.Closed += (_, _) =>
            {
                model.Dispose();
                _applications = null;
            };
        }

        Bring(_applications);
    }

    public void Show()
    {
        if (_window is null)
        {
            Localizer.Instance.Refresh();
            var model = new SettingsViewModel(
                services.GetRequiredService<IEvoMuteController>(),
                services.GetRequiredService<SettingsService>(),
                services.GetRequiredService<IAudioDeviceManager>(),
                services.GetRequiredService<AppActions>(),
                tray,
                services.GetRequiredService<IDialogs>(),
                new TimerDebouncer(),
                ui);
            _window = new SettingsWindow(model);
            _window.Closed += (_, _) =>
            {
                model.Dispose();
                _window = null;
            };
        }

        Bring(_window);
    }

    public void Close()
    {
        _applications?.Close();
        _profiles?.Close();
        _window?.Close();
    }

    private static void Bring(System.Windows.Window window)
    {
        window.Show();
        if (window.WindowState == System.Windows.WindowState.Minimized)
        {
            window.WindowState = System.Windows.WindowState.Normal;
        }

        window.Activate();
    }
}
