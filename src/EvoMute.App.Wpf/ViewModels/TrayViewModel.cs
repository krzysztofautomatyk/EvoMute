using EvoMute.App;
using EvoMute.Core;
using EvoMute.Infrastructure;

namespace EvoMute.Desktop.ViewModels;

/// <summary>One line of the tray menu. A separator has no text.</summary>
public sealed record MenuEntry(
    string Text,
    Action? Run = null,
    bool Checked = false,
    bool Enabled = true,
    bool IsDefault = false,
    IReadOnlyList<MenuEntry>? Children = null)
{
    public static MenuEntry Separator { get; } = new("");

    public bool IsSeparator => Text.Length == 0;
}

/// <summary>Tray icon, menu, notifications and the global shortcut. Lives on the UI thread.</summary>
public sealed class TrayViewModel : IDisposable
{
    private const int MaxTooltip = 127;

    private readonly IEvoMuteController _controller;
    private readonly SettingsService _settings;
    private readonly IAudioDeviceManager _devices;
    private readonly IStartupRegistration _startup;
    private readonly IGlobalHotkey _hotkey;
    private readonly AppActions _actions;
    private readonly IUiDispatcher _ui;
    private string _registeredHotkey;
    private StatusProblem _notifiedProblem;

    public TrayViewModel(
        IEvoMuteController controller,
        SettingsService settings,
        IAudioDeviceManager devices,
        IStartupRegistration startup,
        IGlobalHotkey hotkey,
        AppActions actions,
        IUiDispatcher ui)
    {
        _controller = controller;
        _settings = settings;
        _devices = devices;
        _startup = startup;
        _hotkey = hotkey;
        _actions = actions;
        _ui = ui;

        _registeredHotkey = settings.Current.GlobalHotkey;
        HotkeyRegistered = hotkey.Register(_registeredHotkey);
        hotkey.Pressed += ToggleEnabled;
        startup.Apply(settings.Current.StartWithWindows);
        controller.StateChanged += OnStateChanged;
        controller.ProfileRequested += OnProfileRequested;
        settings.Changed += OnSettingsChanged;
    }

    public TrayGlyph Glyph { get; private set; }

    public string Tooltip { get; private set; } = "EvoMute";

    public bool HotkeyRegistered { get; private set; }

    /// <summary>Icon or tooltip changed.</summary>
    public event Action? Changed;

    /// <summary>A problem that the user has to see.</summary>
    public event Action<string>? Notify;

    public event Action? SettingsRequested;

    public event Action? ApplicationsRequested;

    public event Action? ProfilesRequested;

    public event Action? ExitRequested;

    /// <summary>Shows the current status; call after subscribing to the events.</summary>
    public void Refresh() => Show(_controller.Status);

    public void ShowSettings() => SettingsRequested?.Invoke();

    public void ShowApplications() => ApplicationsRequested?.Invoke();

    public void ShowProfiles() => ProfilesRequested?.Invoke();

    public void NotificationClicked()
    {
        if (_controller.Status.Problem == StatusProblem.LongMute)
        {
            _controller.RestoreAudio();
        }
        else
        {
            ShowSettings();
        }
    }

    public IReadOnlyList<MenuEntry> BuildMenu()
    {
        var settings = _settings.Current;
        return
        [
            new(StatusPresentation.Text(_controller.Status), Enabled: false),
            MenuEntry.Separator,
            new(Strings.Get(settings.Enabled ? "Disable" : "Enable"), ToggleEnabled),
            new(Strings.Get("MuteNow"), _controller.MuteNow),
            new(Strings.Get("RestoreAudio"), _controller.RestoreAudio),
            MenuEntry.Separator,
            DeviceMenu("SelectMicrophone", _devices.GetMicrophones(), settings.MicrophoneDeviceId, (s, id) => s with { MicrophoneDeviceId = id }),
            DeviceMenu("SelectOutput", _devices.GetOutputs(), settings.OutputDeviceId, (s, id) => s with { OutputDeviceId = id }),
            MenuEntry.Separator,
            ProfileMenu(settings),
            new(Strings.Get("AppRules"), ShowApplications),
            new(Strings.Get("Settings"), ShowSettings, IsDefault: true),
            new(Strings.Get("StartWithWindows"),
                () => _settings.Update(s => s with { StartWithWindows = !s.StartWithWindows }), settings.StartWithWindows),
            new(Strings.Get("OpenLogs"), _actions.OpenLogs),
            new(Strings.Get("Diagnostics"), _actions.SaveDiagnostics),
            new(Strings.Get("About"), _actions.ShowAbout),
            MenuEntry.Separator,
            new(Strings.Get("Exit"), () => ExitRequested?.Invoke()),
        ];
    }

    public void Dispose()
    {
        _hotkey.Pressed -= ToggleEnabled;
        _controller.StateChanged -= OnStateChanged;
        _controller.ProfileRequested -= OnProfileRequested;
        _settings.Changed -= OnSettingsChanged;
    }

    private MenuEntry DeviceMenu(
        string key, IReadOnlyList<AudioDeviceInfo> devices, string selected, Func<AppSettings, string, AppSettings> change)
    {
        MenuEntry Entry(string text, string id) => new(text, () => _settings.Update(s => change(s, id)), id == selected);

        return new(Strings.Get(key), Children:
        [
            Entry(Strings.Get("DefaultDevice"), AppSettings.DefaultDevice),
            .. devices.Select(d => Entry(d.Name, d.Id)),
        ]);
    }

    private MenuEntry ProfileMenu(AppSettings settings) => new(
        Strings.Format("Profiles.Menu", ProfileRow.Label(settings.ActiveProfile)),
        Children:
        [
            .. settings.Profiles.Select(p => new MenuEntry(
                ProfileRow.Label(p.Name), () => SwitchProfile(p.Name), p.Name == settings.ActiveProfile)),
            MenuEntry.Separator,
            new(Strings.Get("Profiles.Manage"), ShowProfiles),
        ]);

    private void SwitchProfile(string name) => _settings.Update(s => s.SwitchProfile(name));

    private void OnProfileRequested(string name) => _ui.Post(() =>
    {
        // Asked again until the settings say so; only the first request has something to write.
        if (!_settings.Current.ActiveProfile.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            SwitchProfile(name);
        }
    });

    private void ToggleEnabled() => _settings.Update(s => s with { Enabled = !s.Enabled });

    private void OnStateChanged(CoordinatorStatus status) => _ui.Post(() => Show(status));

    private void OnSettingsChanged(AppSettings settings)
    {
        Strings.Use(settings.Language);
        _startup.Apply(settings.StartWithWindows);
        if (settings.GlobalHotkey != _registeredHotkey)
        {
            _registeredHotkey = settings.GlobalHotkey;
            HotkeyRegistered = _hotkey.Register(_registeredHotkey);
        }

        Show(_controller.Status);
    }

    private void Show(CoordinatorStatus status)
    {
        Glyph = StatusPresentation.Glyph(status.State);
        var text = "EvoMute - " + StatusPresentation.Text(status);
        Tooltip = text.Length <= MaxTooltip ? text : text[..MaxTooltip];
        Changed?.Invoke();

        if (status.Problem != _notifiedProblem)
        {
            _notifiedProblem = status.Problem;
            // Unexplained silence for minutes looks like a defect, so that message cannot be turned off.
            if (status.Problem == StatusProblem.LongMute
                || (status.Problem != StatusProblem.None && _settings.Current.ShowNotifications))
            {
                Notify?.Invoke(Strings.Get("Problem." + status.Problem));
            }
        }
    }
}
