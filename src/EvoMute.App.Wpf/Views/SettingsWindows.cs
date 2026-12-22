using Microsoft.Extensions.DependencyInjection;
using EvoMute.Core;
using EvoMute.Infrastructure;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Views;

/// <summary>At most one settings window; it is built when opened and released when closed.</summary>
internal sealed class SettingsWindows(IServiceProvider services, TrayViewModel tray, IUiDispatcher ui)
{
    private SettingsWindow? _window;

    public void Show()
    {
        if (_window is null)
        {
            Localizer.Instance.Refresh();
            var model = new SettingsViewModel(
                services.GetRequiredService<IEvoMuteController>(),
                services.GetRequiredService<SettingsService>(),
                services.GetRequiredService<IAudioDeviceManager>(),
                services.GetRequiredService<IAudioOutputs>(),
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

        _window.Show();
        if (_window.WindowState == System.Windows.WindowState.Minimized)
        {
            _window.WindowState = System.Windows.WindowState.Normal;
        }

        _window.Activate();
    }

    public void Close() => _window?.Close();
}
