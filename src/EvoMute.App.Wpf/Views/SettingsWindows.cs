using EvoMute.Updates;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using EvoMute.Core;
using EvoMute.Infrastructure;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Views;

/// <summary>At most one main window; it is built when opened and released when closed.</summary>
internal sealed class SettingsWindows : IDisposable
{
    private readonly IServiceProvider _services;
    private readonly TrayViewModel _tray;
    private readonly IUiDispatcher _ui;
    private readonly SettingsService _settings;
    private (AppTheme Theme, string Accent) _appearance;
    private MainViewModel? _model;
    private MainWindow? _window;

    public SettingsWindows(IServiceProvider services, TrayViewModel tray, IUiDispatcher ui)
    {
        _services = services;
        _tray = tray;
        _ui = ui;
        _settings = services.GetRequiredService<SettingsService>();
        _appearance = (_settings.Current.Theme, _settings.Current.AccentColor);
        Appearance.Apply(_settings.Current);
        _settings.Changed += OnSettingsChanged;
        SystemParameters.StaticPropertyChanged += OnSystemChanged;
    }

    public void Show(Section? section = null)
    {
        if (_window is null)
        {
            Localizer.Instance.Refresh();
            var dialogs = _services.GetRequiredService<IDialogs>();
            var model = new MainViewModel(
                new OverviewViewModel(
                    _services.GetRequiredService<IEvoMuteController>(),
                    _settings,
                    _services.GetRequiredService<IAudioDeviceManager>(),
                    _tray),
                new SettingsViewModel(
                    _services.GetRequiredService<IEvoMuteController>(),
                    _settings,
                    _services.GetRequiredService<IAudioDeviceManager>(),
                    _services.GetRequiredService<AppActions>(),
                    _tray,
                    dialogs,
                    new TimerDebouncer(),
                    _ui),
                new ApplicationsViewModel(
                    _settings,
                    _services.GetRequiredService<IAudioOutputs>(),
                    _services.GetRequiredService<IRunningApplications>(),
                    dialogs,
                    new TimerDebouncer(),
                    new IconStore(Path.Combine(AppPaths.DataDirectory, "icons"), ProgramIcons.Extract, ProgramIcons.ToPng)),
                new ProfilesViewModel(_settings, dialogs),
                new UpdatesViewModel(_services.GetRequiredService<UpdateCoordinator>(), _settings, dialogs, _ui));
            var window = new MainWindow(model);
            window.Closed += (_, _) =>
            {
                model.Dispose();
                (_model, _window) = (null, null);
            };
            (_model, _window) = (model, window);
            Appearance.Apply(_settings.Current);
        }

        if (section is { } wanted)
        {
            _model!.Show(wanted);
        }

        _window.Show();
        if (_window.WindowState == WindowState.Minimized)
        {
            _window.WindowState = WindowState.Normal;
        }

        _window.Activate();
    }

    public void Close() => _window?.Close();

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        SystemParameters.StaticPropertyChanged -= OnSystemChanged;
    }

    private void OnSettingsChanged(AppSettings settings)
    {
        if (_appearance != (settings.Theme, settings.AccentColor))
        {
            _appearance = (settings.Theme, settings.AccentColor);
            Appearance.Apply(settings);
        }
    }

    private void OnSystemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast))
        {
            Appearance.Apply(_settings.Current);
        }
    }
}
