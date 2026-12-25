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
    private string _registered = "";
    private StatusProblem _notifiedProblem;
    private Action? _clicked;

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

        RegisterShortcuts(settings.Current);
        hotkey.Pressed += OnShortcut;
        startup.Apply(settings.Current.StartWithWindows);
        controller.StateChanged += OnStateChanged;
        controller.ProfileRequested += OnProfileRequested;
        controller.BrowserCallSuspected += OnBrowserCallSuspected;
        settings.Changed += OnSettingsChanged;
    }

    public TrayGlyph Glyph { get; private set; }

    public string Tooltip { get; private set; } = "EvoMute";

    public IReadOnlyDictionary<ShortcutAction, ShortcutState> ShortcutStates { get; private set; } =
        new Dictionary<ShortcutAction, ShortcutState>();

    /// <summary>Icon or tooltip changed.</summary>
    public event Action? Changed;

    /// <summary>A problem that the user has to see.</summary>
    public event Action<string>? Notify;

    /// <summary>Whether the message being raised reports something wrong, not just something to know.</summary>
    public bool NotificationIsWarning { get; private set; }

    public event Action? SettingsRequested;

    public event Action? ApplicationsRequested;

    public event Action? ProfilesRequested;
    public event Action? UpdatesRequested;

    private string? _update;

    /// <summary>A version worth a reminder, or null; told once when it first appears.</summary>
    public void ShowUpdate(string? version)
    {
        if (version is not null && version != _update && _settings.Current.ShowNotifications)
        {
            Raise(Strings.Format("Updates.Phase.Available", version), warning: false, () => UpdatesRequested?.Invoke());
        }

        _update = version;
    }

    public event Action? ExitRequested;

    public void RequestExit() => ExitRequested?.Invoke();

    /// <summary>Shows the current status; call after subscribing to the events.</summary>
    public void Refresh() => Show(_controller.Status);

    public void ShowSettings() => SettingsRequested?.Invoke();

    public void ShowApplications() => ApplicationsRequested?.Invoke();

    /// <summary>While one is being typed, the keys must reach the window.</summary>
    public void CaptureShortcuts(bool capturing)
    {
        if (capturing)
        {
            _hotkey.Release();
        }
        else
        {
            RegisterShortcuts(_settings.Current);
        }
    }

    public void ShowProfiles() => ProfilesRequested?.Invoke();

    /// <summary>A click on the message shown last.</summary>
    public void NotificationClicked() => (_clicked ?? ShowSettings)();

    private void Raise(string text, bool warning, Action clicked)
    {
        _clicked = clicked;
        NotificationIsWarning = warning;
        Notify?.Invoke(text);
    }

    // Asked even with notifications off: this one has its own switch, and without the answer a call stays silent.
    private void OnBrowserCallSuspected(string browser) => _ui.Post(() =>
        Raise(Strings.Format("BrowserCall.Question", browser), warning: false, _controller.TreatBrowserAsCall));

    public IReadOnlyList<MenuEntry> BuildMenu()
    {
        var settings = _settings.Current;
        return
        [
            new(StatusPresentation.Text(_controller.Status), Enabled: false),
            MenuEntry.Separator,
            new(Strings.Get(settings.Enabled ? "Disable" : "Enable"), ToggleEnabled),
            new(Strings.Get(_controller.Status.Paused ? "Resume" : "Pause"), TogglePause, Enabled: settings.Enabled),
            .. _controller.Status.Browser is null
                ? []
                : new MenuEntry[] { new(Strings.Get("BrowserCall.Menu"), _controller.TreatBrowserAsCall) },
            new(Strings.Get("MuteNow"), _controller.MuteNow),
            new(Strings.Get("RestoreAudio"), _controller.RestoreAudio),
            MenuEntry.Separator,
            DeviceMenu("SelectMicrophone", _devices.GetMicrophones(), settings.MicrophoneDeviceId, (s, id) => s with { MicrophoneDeviceId = id }),
            DeviceMenu("SelectOutput", _devices.GetOutputs(), settings.OutputDeviceId, (s, id) => s with { OutputDeviceId = id }),
            MenuEntry.Separator,
            ProfileMenu(settings),
            new(Strings.Get("AppRules"), ShowApplications),
            new(Strings.Get("Settings"), ShowSettings, IsDefault: true),
            .. _update is { } version
                ? new MenuEntry[] { new(Strings.Format("Updates.Phase.Available", version), () => UpdatesRequested?.Invoke()) }
                : [],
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
        _hotkey.Pressed -= OnShortcut;
        _controller.StateChanged -= OnStateChanged;
        _controller.ProfileRequested -= OnProfileRequested;
        _controller.BrowserCallSuspected -= OnBrowserCallSuspected;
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

    private static string ShortcutTexts(AppSettings settings) =>
        string.Join('\n', Enum.GetValues<ShortcutAction>().Select(settings.ShortcutOf));

    private void RegisterShortcuts(AppSettings settings)
    {
        _registered = ShortcutTexts(settings);
        ShortcutStates = _hotkey.Apply(settings);
    }

    private void OnShortcut(ShortcutAction action)
    {
        switch (action)
        {
            case ShortcutAction.Toggle:
                ToggleEnabled();
                break;
            case ShortcutAction.PauseResume:
                TogglePause();
                break;
            case ShortcutAction.EmergencyRestore:
                // Also paused, so that the next word does not mute again.
                _controller.Suspend(SuspendReason.User);
                _controller.RestoreAudio();
                break;
            case ShortcutAction.NextProfile:
                SwitchProfile(_settings.Current.AdjacentProfile(1));
                break;
            case ShortcutAction.PreviousProfile:
                SwitchProfile(_settings.Current.AdjacentProfile(-1));
                break;
            case ShortcutAction.Open:
                ShowSettings();
                break;
        }
    }

    public void TogglePause()
    {
        if (_controller.Status.Paused)
        {
            _controller.Resume(SuspendReason.User);
        }
        else
        {
            _controller.Suspend(SuspendReason.User);
        }
    }

    private void ToggleEnabled() => _settings.Update(s => s with { Enabled = !s.Enabled });

    private void OnStateChanged(CoordinatorStatus status) => _ui.Post(() => Show(status));

    private void OnSettingsChanged(AppSettings settings)
    {
        Strings.Use(settings.Language);
        _startup.Apply(settings.StartWithWindows);
        if (ShortcutTexts(settings) != _registered)
        {
            RegisterShortcuts(settings);
        }

        Show(_controller.Status);
    }

    private void Show(CoordinatorStatus status)
    {
        Glyph = TrayIcons.GlyphOf(status);
        var text = "EvoMute - " + StatusPresentation.Text(status);
        Tooltip = text.Length <= MaxTooltip ? text : text[..(MaxTooltip - 1)] + "…";
        Changed?.Invoke();

        if (status.Problem != _notifiedProblem)
        {
            _notifiedProblem = status.Problem;
            // Unexplained silence for minutes looks like a defect, so that message cannot be turned off.
            if (status.Problem == StatusProblem.LongMute
                || (status.Problem != StatusProblem.None && _settings.Current.ShowNotifications))
            {
                Raise(Strings.Get("Problem." + status.Problem), warning: true,
                    status.Problem == StatusProblem.LongMute ? _controller.RestoreAudio : ShowSettings);
            }
        }
    }
}
