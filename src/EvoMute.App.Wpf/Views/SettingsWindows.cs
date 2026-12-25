using EvoMute.Updates;
using System.Runtime.CompilerServices;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using EvoMute.Core;
using EvoMute.Infrastructure;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Views;

/// <summary>
/// At most one main window; it is built when opened and released when closed. Windows Presentation Foundation and the
/// themes are loaded by the first window: in the tray the program does without them, which saves memory and start time.
/// Whatever names their types therefore stays in methods that run only once a window was asked for.
/// </summary>
internal sealed class SettingsWindows : IDisposable
{
    private readonly IServiceProvider _services;
    private readonly TrayViewModel _tray;
    private readonly IUiDispatcher _ui;
    private readonly SettingsService _settings;
    private (AppTheme Theme, string Accent) _appearance;
    private bool _loaded;
    private System.Threading.Timer? _trim;
    private MainViewModel? _model;
    private MainWindow? _window;

    public SettingsWindows(IServiceProvider services, TrayViewModel tray, IUiDispatcher ui)
    {
        _services = services;
        _tray = tray;
        _ui = ui;
        _settings = services.GetRequiredService<SettingsService>();
        _appearance = (_settings.Current.Theme, _settings.Current.AccentColor);
        TrayAppearance.Apply(_settings.Current);
        _settings.Changed += OnSettingsChanged;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
    }

    public void Show(Section? section = null)
    {
        if (_window is null)
        {
            Load();
            Localizer.Instance.Refresh();
            var dialogs = _services.GetRequiredService<IDialogs>();
            var model = new MainViewModel(
                new OverviewViewModel(
                    _services.GetRequiredService<IEvoMuteController>(),
                    _settings,
                    _services.GetRequiredService<IAudioDeviceManager>(),
                    _tray,
                    _services.GetRequiredService<AppActions>(),
                    _services.GetRequiredService<IAudioOutputs>()),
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
                    new IconStore(Path.Combine(AppPaths.DataDirectory, "icons"), ProgramIcons.Extract, ProgramIcons.ToPng, describe: ProgramIcons.Describe)),
                new ProfilesViewModel(_settings, dialogs, _services.GetRequiredService<IAudioDeviceManager>(), _ui),
                new UpdatesViewModel(_services.GetRequiredService<UpdateCoordinator>(), _settings, dialogs, _ui, Updating.ChecksPublisher));
            var window = new MainWindow(model);
            window.Closed += (_, _) =>
            {
                model.Dispose();
                (_model, _window) = (null, null);
                TrimSoon();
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

    // A moment later, so that the closing has finished; not at all when the window was opened again meanwhile.
    private void TrimSoon()
    {
        _trim?.Dispose();
        _trim = new System.Threading.Timer(
            _ => _ui.Post(() =>
            {
                if (_window is null)
                {
                    MemoryTrim.Run();
                }
            }),
            null, TimeSpan.FromSeconds(3), System.Threading.Timeout.InfiniteTimeSpan);
    }

    public void Close()
    {
        if (_window is not null)
        {
            CloseWindow();
        }
    }

    public void Dispose()
    {
        _trim?.Dispose();
        _settings.Changed -= OnSettingsChanged;
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        if (_loaded)
        {
            Unload();
        }
    }

    /// <summary>
    /// The application object carries the themes of all windows. It never runs its own message loop, so only an
    /// explicit shutdown may end it: with the default, closing the window would be the end of all later windows.
    /// </summary>
    private void Load()
    {
        if (_loaded)
        {
            return;
        }

        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Appearance.Load(app);
        SystemParameters.StaticPropertyChanged += OnSystemChanged;
        _loaded = true;
        Appearance.Apply(_settings.Current);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Unload() => SystemParameters.StaticPropertyChanged -= OnSystemChanged;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CloseWindow() => _window?.Close();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ApplyToWindows(AppSettings settings) => Appearance.Apply(settings);

    private void Apply(AppSettings settings)
    {
        TrayAppearance.Apply(settings);
        if (_loaded)
        {
            ApplyToWindows(settings);
        }
    }

    private void OnSettingsChanged(AppSettings settings)
    {
        if (_appearance != (settings.Theme, settings.AccentColor))
        {
            _appearance = (settings.Theme, settings.AccentColor);
            Apply(settings);
        }
    }

    // Theme, accent or High Contrast changed in Windows. Raised on a thread of its own.
    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.Accessibility)
        {
            _ui.Post(() => Apply(_settings.Current));
        }
        else if (_loaded && e.Category is (UserPreferenceCategory.General or UserPreferenceCategory.Color))
        {
            // Programs send "General" for many reasons; without a window there is nothing to colour.
            _ui.Post(() =>
            {
                if (_window is not null)
                {
                    ApplyToWindows(_settings.Current);
                }
            });
        }
    }

    private void OnSystemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SystemParameters.HighContrast) or nameof(SystemParameters.WindowGlassColor))
        {
            Apply(_settings.Current);
        }
    }
}
