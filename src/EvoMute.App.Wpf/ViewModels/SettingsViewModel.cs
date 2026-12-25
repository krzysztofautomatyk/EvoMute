using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoMute.App;
using EvoMute.Core;
using EvoMute.Infrastructure;

namespace EvoMute.Desktop.ViewModels;

/// <summary>
/// One shortcut with why it does not work, or an empty text. Changed in place: a new row would be a new text box, and the
/// keyboard focus would be lost.
/// </summary>
public sealed partial class ShortcutRow(ShortcutAction action) : ObservableObject
{
    public ShortcutAction Action => action;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClearName))]
    public partial string Label { get; set; } = "";

    [ObservableProperty]
    public partial string Keys { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    public partial string Problem { get; set; } = "";

    public bool HasProblem => Problem.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasKeys))]
    public partial string Shown { get; set; } = "";

    public bool HasKeys => Keys.Length > 0;

    /// <summary>Waits for the keys; ends with the first ones, so that they are seen.</summary>
    [ObservableProperty]
    public partial bool Recording { get; set; }

    public string ClearName => $"{Label}: {Strings.Get("Shortcuts.Clear")}";
}

public sealed record Choice<T>(T Value, string Text)
{
    public override string ToString() => Text;
}

/// <summary>
/// The settings window. Every change is applied and saved by itself; sliders fire often, so those changes
/// are collected for a moment and only the last value of each is saved.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly IEvoMuteController _controller;
    private readonly SettingsService _settings;
    private readonly IAudioDeviceManager _devices;
    private readonly AppActions _actions;
    private readonly TrayViewModel _tray;
    private readonly IDialogs _dialogs;
    private readonly IDebouncer _debouncer;
    private readonly IUiDispatcher _ui;
    private readonly Dictionary<string, Func<AppSettings, AppSettings>> _pending = [];
    private ShortcutAction? _rejected;
    private float _level;
    private bool _disposed;

    public SettingsViewModel(
        IEvoMuteController controller,
        SettingsService settings,
        IAudioDeviceManager devices,
        AppActions actions,
        TrayViewModel tray,
        IDialogs dialogs,
        IDebouncer debouncer,
        IUiDispatcher ui)
    {
        _controller = controller;
        _settings = settings;
        _devices = devices;
        _actions = actions;
        _tray = tray;
        _dialogs = dialogs;
        _debouncer = debouncer;
        _ui = ui;
        OnboardingStep = settings.Current.OnboardingPending ? 1 : 0;

        LoadChoices();
        Refresh();
        _profile = settings.Current.ActiveProfile;
        settings.Changed += OnSettingsChanged;
        devices.DevicesChanged += OnDevicesChanged;
        controller.KeepListening = true;
    }

    /// <summary>The saved settings with the changes that still wait to be saved.</summary>
    private AppSettings Shown => _pending.Values.Aggregate(_settings.Current, (s, change) => change(s));

    // --- status ---------------------------------------------------------------

    public TrayGlyph Glyph { get; private set; }

    public string StatusText { get; private set; } = "";

    /// <summary>0..1 on a logarithmic scale from -60 dB to 0 dB, falling slowly.</summary>
    public double Level => _level;

    public bool IsSpeech { get; private set; }

    public string SpeechText => Strings.Get(IsSpeech ? "SpeechYes" : "SpeechNo");

    public string ProblemText { get; private set; } = "";

    /// <summary>What happens and when with the current settings, one step a line.</summary>
    public string BehaviourText { get; private set; } = "";

    /// <summary>What happens to the sound, for "playing → this → back".</summary>
    public string ActionText => Strings.Get(Shown is { MuteMode: MuteMode.AudioDucking } ? "Flow.Lower"
        : Shown.PauseMedia ? "Flow.Pause" : "Flow.Mute");

    /// <summary>When the sound is back, for the trigger in use.</summary>
    public string ReturnText => Shown.Trigger == MuteTrigger.Speech
        ? Strings.Format("Flow.AfterSpeech", (Shown.SpeechReleaseMs / 1000.0).ToString("0.0", Strings.CurrentCulture))
        : Strings.Get("Flow.AfterMicrophone");

    public bool HasProblem { get; private set; }

    public bool SaveFailed { get; private set; }

    public bool MicrophoneBlocked { get; private set; }

    public bool HasOutputProblem { get; private set; }

    /// <summary>The engine ignores a test while it is paused.</summary>
    public bool CanTest { get; private set; } = true;

    public bool CannotTest { get; private set; }

    private void OnTestPossible() => Set(CannotTest, !CanTest, v => CannotTest = v, nameof(CannotTest));

    /// <summary>Something is wrong with the microphone, not with the output or the program.</summary>
    public bool HasMicrophoneProblem { get; private set; }

    [RelayCommand]
    private void OpenMicrophonePrivacy() => _actions.OpenMicrophonePrivacy();

    public bool AskAboutBrowserCalls
    {
        get => Shown.AskAboutBrowserCalls;
        set => Change(value, AskAboutBrowserCalls, s => s with { AskAboutBrowserCalls = value });
    }

    // --- calibration ----------------------------------------------------------

    public string CalibrationText { get; private set; } = "";

    public bool HasCalibrationText => CalibrationText.Length > 0;

    [RelayCommand]
    private async Task Calibrate()
    {
        ShowCalibration(Strings.Get("Calibrate.Running"));
        var level = await _controller.CalibrateAsync(TimeSpan.FromSeconds(5));
        _ui.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            if (level is { } decibels)
            {
                MinimumLevel = decibels;
                ShowCalibration(Strings.Format("Calibrate.Done", decibels));
            }
            else
            {
                ShowCalibration(Strings.Get("Calibrate.NoSpeech"));
            }
        });
    }

    private void ShowCalibration(string text)
    {
        CalibrationText = text;
        OnPropertyChanged(nameof(CalibrationText));
        OnPropertyChanged(nameof(HasCalibrationText));
    }

    public IReadOnlyList<ShortcutRow> Shortcuts { get; } = [.. Enum.GetValues<ShortcutAction>().Select(a => new ShortcutRow(a))];

    public bool ShowBluetoothWarning { get; private set; }

    /// <summary>Called by the window about twenty times a second.</summary>
    public void Refresh()
    {
        var status = _controller.Status;
        Set(Glyph, TrayIcons.GlyphOf(status), v => Glyph = v, nameof(Glyph));
        Set(StatusText, StatusPresentation.Text(status), v => StatusText = v, nameof(StatusText));
        if (status.IsSpeech != IsSpeech)
        {
            IsSpeech = status.IsSpeech;
            OnPropertyChanged(nameof(IsSpeech));
            OnPropertyChanged(nameof(SpeechText));
        }

        var target = Math.Clamp(1 + (20 * MathF.Log10(Math.Max(status.Level, 1e-6f)) / 60), 0, 1);
        var next = target > _level ? target : _level + ((target - _level) * 0.3f);
        if (Math.Abs(next - _level) > 0.002f)
        {
            _level = next;
            OnPropertyChanged(nameof(Level));
        }

        Set(HasProblem, status.Problem != StatusProblem.None, v => HasProblem = v, nameof(HasProblem));
        Set(MicrophoneBlocked, status.Problem == StatusProblem.MicrophoneAccessDenied, v => MicrophoneBlocked = v,
            nameof(MicrophoneBlocked));
        Set(HasOutputProblem, status.Problem == StatusProblem.NoOutput, v => HasOutputProblem = v, nameof(HasOutputProblem));
        Set(CanTest, !status.Paused && status.SuspendedBy is null, v => CanTest = v, nameof(CanTest));
        OnTestPossible();
        Set(HasMicrophoneProblem,
            status.Problem is StatusProblem.NoMicrophone or StatusProblem.MicrophoneAccessDenied or StatusProblem.MicrophoneFailed,
            v => HasMicrophoneProblem = v, nameof(HasMicrophoneProblem));
        if (HasProblem)
        {
            Set(ProblemText, Strings.Get("Problem." + status.Problem), v => ProblemText = v, nameof(ProblemText));
        }

        Set(ShowBluetoothWarning, status.Microphone?.IsBluetooth == true, v => ShowBluetoothWarning = v, nameof(ShowBluetoothWarning));
        Set(SaveFailed, _settings.SaveFailed, v => SaveFailed = v, nameof(SaveFailed));
        Set(PauseText, Strings.Get(status.Paused ? "Resume" : "Pause"), v => PauseText = v, nameof(PauseText));
        var activeLabel = ProfileRow.Label(_settings.Current.ActiveProfile);
        Set(ProfileText, Strings.Format("Profiles.Menu", activeLabel), v => ProfileText = v, nameof(ProfileText));
        Set(EditingProfileText, Strings.Format("Profile.Editing", activeLabel), v => EditingProfileText = v, nameof(EditingProfileText));
        foreach (var row in Shortcuts)
        {
            Fill(row);
        }
        ShowActivity(status.RecentMutes);
        ShowBehaviour();
        RefreshOnboarding(status);
    }

    private void ShowBehaviour()
    {
        var s = Shown;
        var action = s.MuteMode switch
        {
            MuteMode.ApplicationMuting => Strings.Get("Behaviour.Applications"),
            MuteMode.AudioDucking => Strings.Format("Behaviour.Ducking", s.MutedVolumePercent),
            _ => Strings.Get("Behaviour.Silence"),
        };
        var lines = s.Trigger == MuteTrigger.Speech
            ? new List<string>
            {
                Strings.Get(s.OnlyWhenMicrophoneInUse ? "Behaviour.Speech.ListenInUse" : "Behaviour.Speech.ListenAlways"),
                Strings.Format("Behaviour.Speech.Start", s.SpeechActivationMs, action),
                Strings.Format("Behaviour.Speech.End", s.SpeechReleaseMs),
            }
            : [Strings.Get("Behaviour.Headset.Listen"), Strings.Format("Behaviour.Headset.Start", action), Strings.Get("Behaviour.Headset.End")];
        if (s.PauseMedia)
        {
            lines.Add(Strings.Get("Behaviour.PauseMedia"));
        }

        if (s.PauseDuringCalls)
        {
            lines.Add(Strings.Get("Behaviour.Calls"));
        }

        Set(BehaviourText, string.Join(Environment.NewLine, lines.Select((line, i) => $"{i + 1}. {line}")),
            v => BehaviourText = v, nameof(BehaviourText));
    }

    // --- choices --------------------------------------------------------------

    public IReadOnlyList<Choice<string>> Microphones { get; private set; } = [];

    public IReadOnlyList<Choice<string>> Outputs { get; private set; } = [];

    public IReadOnlyList<Choice<MuteTrigger>> Triggers { get; private set; } = [];

    public IReadOnlyList<Choice<MuteMode>> Modes { get; private set; } = [];

    public IReadOnlyList<Choice<string>> Languages { get; private set; } = [];

    public bool ShowLoudspeakerWarning { get; private set; }

    // --- settings -------------------------------------------------------------

    public bool Enabled
    {
        get => Shown.Enabled;
        set => Change(value, Enabled, s => s with { Enabled = value });
    }

    // A list that is replaced reports null for a moment; that is not a choice of the user.
    public string? MicrophoneId
    {
        get => Shown.MicrophoneDeviceId;
        set
        {
            if (value is not null)
            {
                Change(value, MicrophoneId, s => s with { MicrophoneDeviceId = value });
            }
        }
    }

    public string? OutputId
    {
        get => Shown.OutputDeviceId;
        set
        {
            if (value is not null)
            {
                Change(value, OutputId, s => s with { OutputDeviceId = value });
            }
        }
    }

    public MuteTrigger Trigger
    {
        get => Shown.Trigger;
        set
        {
            if (value != Trigger)
            {
                Apply(s => s with { Trigger = value });
            }
        }
    }

    public bool SpeechTrigger => Trigger == MuteTrigger.Speech;

    public bool HeadsetTrigger => !SpeechTrigger;

    public bool ShowTuning => SpeechTrigger && IsAdvanced;

    public string TriggerHelp => Strings.Get(SpeechTrigger ? "OnlyInUseHelp" : "Trigger.HeadsetHelp");

    public bool OnlyInUse
    {
        get => Shown.OnlyWhenMicrophoneInUse;
        set => Change(value, OnlyInUse, s => s with { OnlyWhenMicrophoneInUse = value });
    }

    public int Sensitivity
    {
        get => (int)Math.Round(Shown.VoiceSensitivity * 100);
        set => Change(value, Sensitivity, s => s with { VoiceSensitivity = value / 100.0 });
    }

    public int MinimumLevel
    {
        get => Shown.MinimumLevelDb;
        set => Change(value, MinimumLevel, s => s with { MinimumLevelDb = value });
    }

    public int Activation
    {
        get => Shown.SpeechActivationMs;
        set => Change(value, Activation, s => s with { SpeechActivationMs = value });
    }

    public int Release
    {
        get => Shown.SpeechReleaseMs;
        set => Change(value, Release, s => s with { SpeechReleaseMs = value });
    }

    public bool PauseMedia
    {
        get => Shown.PauseMedia;
        set => Change(value, PauseMedia, s => s with { PauseMedia = value });
    }

    public bool PauseDuringCalls
    {
        get => Shown.PauseDuringCalls;
        set => Change(value, PauseDuringCalls, s => s with { PauseDuringCalls = value });
    }

    public string CallApplications
    {
        get => _callText ?? string.Join(", ", Shown.CallApplications);
        set
        {
            // The text is kept as typed, or the box would rewrite itself while the user writes a comma.
            _callText = value;
            var names = value.Split(',');
            Queue(nameof(CallApplications), s => s with { CallApplications = names });
        }
    }

    private string? _callText;

    public MuteMode Mode
    {
        get => Shown.MuteMode;
        set
        {
            if (value == Mode)
            {
                return;
            }

            // At 0 % "lower the volume" would be the same as silence.
            if (value == MuteMode.AudioDucking && Shown.MutedVolumePercent == 0)
            {
                Apply(s => s with { MuteMode = value, MutedVolumePercent = 20 });
                return;
            }

            Queue(nameof(Mode), s => s with { MuteMode = value });
            OnPropertyChanged(nameof(ShowVolume));
            OnPropertyChanged(nameof(CanFade));
        }
    }

    public int MutedVolume
    {
        get => Shown.MutedVolumePercent;
        set => Change(value, MutedVolume, s => s with { MutedVolumePercent = value });
    }

    public int Fade
    {
        get => Shown.RestoreFadeMs;
        set => Change(value, Fade, s => s with { RestoreFadeMs = value });
    }

    public bool ShowVolume => Mode == MuteMode.AudioDucking;

    /// <summary>Sessions of single applications are restored at once.</summary>
    public bool CanFade => Mode != MuteMode.ApplicationMuting;

    public bool StartWithWindows
    {
        get => Shown.StartWithWindows;
        set => Change(value, StartWithWindows, s => s with { StartWithWindows = value });
    }

    public bool StartMinimized
    {
        get => Shown.StartMinimized;
        set => Change(value, StartMinimized, s => s with { StartMinimized = value });
    }

    public AppTheme Theme
    {
        get => Shown.Theme;
        set
        {
            Change(value, Theme, s => s with { Theme = value });
            OnPropertyChanged(nameof(AppearanceText));
        }
    }

    public string AccentColor
    {
        get => Shown.AccentColor;
        set
        {
            if (value is not null) // a list that is being replaced
            {
                Change(value, AccentColor, s => s with { AccentColor = value });
                OnPropertyChanged(nameof(AppearanceText));
            }
        }
    }

    public IReadOnlyList<Choice<AppTheme>> Themes { get; private set; } = [];

    public IReadOnlyList<Choice<string>> Accents { get; private set; } = [];

    public string PauseText { get; private set; } = "";

    public string ProfileText { get; private set; } = "";

    public string EditingProfileText { get; private set; } = "";

    public string VersionText => Strings.Format("About.Version", ProductInfo.Version);

    [RelayCommand]
    private void TogglePause() => _tray.TogglePause();

    [RelayCommand]
    private void ShowAbout() => _actions.ShowAbout();

    [RelayCommand]
    private void OpenProjectPage(ProjectPage page) => _actions.OpenProjectPage(page);

    /// <summary>The chosen theme and accent in one line.</summary>
    public string AppearanceText => string.Join(" · ", new[]
    {
        Themes.FirstOrDefault(t => t.Value == Theme)?.Text,
        Accents.FirstOrDefault(a => a.Value == AccentColor)?.Text ?? AccentColor,
    }.OfType<string>().Distinct());

    [RelayCommand]
    private void OpenLogs() => _actions.OpenLogs();

    public bool ShowNotifications
    {
        get => Shown.ShowNotifications;
        set => Change(value, ShowNotifications, s => s with { ShowNotifications = value });
    }

    private void Fill(ShortcutRow row)
    {
        var state = _tray.ShortcutStates.GetValueOrDefault(row.Action, ShortcutState.Off);
        row.Label = Strings.Get("Shortcut." + row.Action);
        row.Keys = Shown.ShortcutOf(row.Action);
        row.Shown = row.HasKeys ? row.Keys.Replace("+", " + ") : Strings.Get("Shortcuts.None");
        row.Problem = row.Action == _rejected ? Strings.Get("Shortcut.Invalid")
            : state is ShortcutState.Active or ShortcutState.Off ? "" : Strings.Get("Shortcut." + state);
    }

    /// <summary>Takes a shortcut the user pressed; "" removes it.</summary>
    public void SetShortcut(ShortcutAction action, string keys)
    {
        _rejected = null;
        Queue("Shortcut." + action, s => s.WithShortcut(action, keys));
        Shortcuts.First(r => r.Action == action).Recording = false;
        Fill(Shortcuts.First(r => r.Action == action));
    }

    /// <summary>Says that the keys just pressed cannot be a shortcut.</summary>
    public void RejectShortcut(ShortcutAction action)
    {
        _rejected = action;
        Fill(Shortcuts.First(r => r.Action == action));
    }

    public string? Language
    {
        get => Languages.FirstOrDefault(l => l.Value.Equals(Shown.Language, StringComparison.OrdinalIgnoreCase))?.Value ?? "auto";
        set
        {
            if (value is not null && value != Language)
            {
                Apply(s => s with { Language = value });
            }
        }
    }

    public bool IsAdvanced
    {
        get => Shown.ShowAdvanced;
        set
        {
            if (value != IsAdvanced)
            {
                Apply(s => s with { ShowAdvanced = value });
                OnPropertyChanged(string.Empty);
            }
        }
    }

    // --- commands -------------------------------------------------------------

    [RelayCommand]
    private void TestMute() => _controller.TestMute(TimeSpan.FromSeconds(2));

    [RelayCommand]
    private void RestoreAudio() => _controller.RestoreAudio();

    [RelayCommand]
    private void OpenApplications() => _tray.ShowApplications();

    [RelayCommand]
    private void OpenProfiles() => _tray.ShowProfiles();

    [RelayCommand]
    private void ResetShortcuts() => Apply(s => s.ResetShortcuts());

    public void CaptureShortcuts(bool capturing) => _tray.CaptureShortcuts(capturing);

    [RelayCommand]
    private void SaveDiagnostics() => _actions.SaveDiagnostics();

    [RelayCommand]
    private void AddLanguage() => _actions.AddLanguage();

    [RelayCommand]
    private void Reset()
    {
        var current = _settings.Current;
        if (_dialogs.Confirm(Strings.Format(
            "ResetConfirm", current.Profiles.Count(p => !Profile.IsBuiltIn(p.Name)), current.Rules.Count), Strings.Get("Reset")))
        {
            _pending.Clear();
            _debouncer.Cancel();
            _callText = null;
            Apply(_ => new AppSettings());
        }
    }

    /// <summary>Saves what still waits. Also called when the window closes.</summary>
    private string _profile;

    /// <summary>The microphone stays open for the level meter only while the window can be seen.</summary>
    public void ShowsLevels(bool visible) => _controller.KeepListening = visible && !_disposed;

    public void Flush()
    {
        _debouncer.Cancel();
        if (_pending.Count == 0)
        {
            return;
        }

        var changes = _pending.Values.ToList();
        _pending.Clear();
        _settings.Update(s => changes.Aggregate(s, (current, change) => change(current)));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Flush();
        _settings.Changed -= OnSettingsChanged;
        _devices.DevicesChanged -= OnDevicesChanged;
        _controller.KeepListening = false;
    }

    private void Change<T>(T value, T current, Func<AppSettings, AppSettings> change,
        [System.Runtime.CompilerServices.CallerMemberName] string property = "")
    {
        if (!EqualityComparer<T>.Default.Equals(value, current))
        {
            Queue(property, change);
            OnPropertyChanged(property);
        }
    }

    private void Queue(string key, Func<AppSettings, AppSettings> change)
    {
        _pending[key] = change;
        _debouncer.Schedule(Flush);
    }

    private void Apply(Func<AppSettings, AppSettings> change)
    {
        Flush();
        _settings.Update(change);
    }

    // The tray menu and the shortcut also change settings while the window is open.
    private void OnSettingsChanged(AppSettings settings)
    {
        if (settings.ActiveProfile != _profile)
        {
            // What still waits belongs to the profile that was just left.
            _profile = settings.ActiveProfile;
            _debouncer.Cancel();
            _pending.Clear();
            _callText = null;
        }

        LoadChoices();
        OnPropertyChanged(string.Empty);
    }

    private void OnDevicesChanged() => _ui.Post(() =>
    {
        if (!_disposed)
        {
            LoadChoices();
            OnPropertyChanged(string.Empty);
        }
    });

    private void LoadChoices()
    {
        var settings = Shown;
        var outputs = _devices.GetOutputs();
        Microphones = Keep(Microphones, DeviceChoices(_devices.GetMicrophones(), settings.MicrophoneDeviceId));
        Outputs = Keep(Outputs, DeviceChoices(outputs, settings.OutputDeviceId));
        Triggers = Keep(Triggers, [.. Enum.GetValues<MuteTrigger>().Select(t => new Choice<MuteTrigger>(t, Strings.Get("Trigger." + t)))]);
        Modes = Keep(Modes, [.. Enum.GetValues<MuteMode>().Select(m => new Choice<MuteMode>(m, Strings.Get("Mode." + m)))]);

        Themes = Keep(Themes, [.. Enum.GetValues<AppTheme>().Select(t => new Choice<AppTheme>(t, Strings.Get("Theme." + t)))]);
        Accents = Keep(Accents,
        [
            new("", Strings.Get("Accent.EvoMute")),
            new(AppSettings.SystemAccent, Strings.Get("Accent.System")),
            new("#0078D4", Strings.Get("Accent.Blue")),
            new("#107C10", Strings.Get("Accent.Green")),
            new("#8764B8", Strings.Get("Accent.Purple")),
            new("#C94F12", Strings.Get("Accent.Orange")),
        ]);

        Strings.Load(Strings.UserFolder);
        Languages = Keep(Languages,
            [new("auto", Strings.Get("LanguageAuto")), .. Strings.Available.Select(l => new Choice<string>(l.Code, l.Name))]);

        var chosen = settings.OutputDeviceId;
        ShowLoudspeakerWarning = settings.Trigger == MuteTrigger.Speech
            && outputs.Any(o => o.IsLoudspeaker && (chosen == AppSettings.DefaultDevice ? o.IsDefault : o.Id == chosen));
    }

    // An equal list is kept, so that an open drop-down does not jump.
    private static IReadOnlyList<Choice<T>> Keep<T>(IReadOnlyList<Choice<T>> old, IReadOnlyList<Choice<T>> loaded) =>
        old.SequenceEqual(loaded) ? old : loaded;

    private static List<Choice<string>> DeviceChoices(IReadOnlyList<AudioDeviceInfo> devices, string selected)
    {
        var current = devices.FirstOrDefault(d => d.IsDefault)?.Name;
        var choices = new List<Choice<string>>
        {
            new(AppSettings.DefaultDevice, Strings.Get("DefaultDevice") + (current is null ? "" : $" - {current}")),
        };
        choices.AddRange(devices.Select(d => new Choice<string>(d.Id, d.Name)));
        if (choices.TrueForAll(c => c.Value != selected))
        {
            choices.Add(new(selected, Strings.Get("MissingDevice")));
        }

        return choices;
    }

    private void Set<T>(T current, T value, Action<T> assign, string property)
    {
        if (!EqualityComparer<T>.Default.Equals(current, value))
        {
            assign(value);
            OnPropertyChanged(property);
        }
    }
}
