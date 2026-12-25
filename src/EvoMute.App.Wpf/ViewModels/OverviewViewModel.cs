using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoMute.App;
using EvoMute.Core;
using EvoMute.Infrastructure;

namespace EvoMute.Desktop.ViewModels;

/// <summary>What is going on right now. Holds numbers only, never audio.</summary>
public sealed partial class OverviewViewModel : ObservableObject, IDisposable
{
    private readonly IEvoMuteController _controller;
    private readonly SettingsService _settings;
    private readonly IAudioDeviceManager _devices;
    private readonly TrayViewModel _tray;
    private readonly AppActions _actions;
    private IReadOnlyList<AudioDeviceInfo> _microphones = [];
    private IReadOnlyList<AudioDeviceInfo> _outputs = [];
    private readonly IAudioOutputs? _sound;
    private bool _connected;
    private volatile OutputState _measured = new(true, false, 1);
    private int _measuring;
    private int _muteChanges;
    private bool _wasMuting;
    private long _soundReturned = long.MinValue / 2;

    /// <summary>What Windows says about the output now, whoever changed it.</summary>
    private sealed record OutputState(bool Exists, bool Muted, float Volume);

    /// <summary>Milliseconds; tests set it.</summary>
    internal Func<long> Clock { get; init; } = () => Environment.TickCount64;
    private volatile bool _stale = true;

    public OverviewViewModel(
        IEvoMuteController controller, SettingsService settings, IAudioDeviceManager devices, TrayViewModel tray, AppActions actions,
        IAudioOutputs? outputs = null)
    {
        _sound = outputs;
        _controller = controller;
        _settings = settings;
        _devices = devices;
        _tray = tray;
        _actions = actions;
        Hero = Hero.Of(controller.Status, settings.Current);
        settings.Changed += OnSettingsChanged;
        devices.DevicesChanged += OnDevicesChanged;
        Refresh();
    }

    /// <summary>Set by the window; opens a page, the applications with a filter.</summary>
    public Action<Section, ApplicationFilter?> Navigate { get; set; } = (_, _) => { };

    // --- the large card -------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionText), nameof(ActionHelp), nameof(NeedsAttention))]
    public partial Hero Hero { get; private set; }

    /// <summary>Something other than "active and waiting"; the other pages then show it too.</summary>
    public bool NeedsAttention => Hero.Tone != HeroTone.Active;

    /// <summary>What the test does and does not show.</summary>
    public string? ActionHelp => Hero.Action == HeroAction.Test ? Strings.Get("Test.Help") : null;

    public string ActionText => Strings.Get("Hero.Action." + Hero.Action);

    [ObservableProperty]
    public partial bool CanAct { get; private set; }

    public bool Enabled
    {
        get => _settings.Current.Enabled;
        set
        {
            if (value != Enabled)
            {
                _settings.Update(s => s with { Enabled = value });
            }
        }
    }

    [ObservableProperty]
    public partial string Profile { get; private set; } = "";

    /// <summary>0..1 on a logarithmic scale from -60 dB to 0 dB.</summary>
    [ObservableProperty]
    public partial double Level { get; private set; }

    /// <summary>One more with every refresh, so that the picture of the level moves on.</summary>
    [ObservableProperty]
    public partial int Tick { get; private set; }

    /// <summary>How sure the detector is that it hears speech, 0..1.</summary>
    [ObservableProperty]
    public partial double Probability { get; private set; }

    [ObservableProperty]
    public partial bool IsSpeech { get; private set; }

    [ObservableProperty]
    public partial string SpeechText { get; private set; } = "";

    /// <summary>Why the microphone meters stand still; empty while EvoMute listens.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Listening), nameof(NotListening))]
    public partial string MicrophoneNote { get; private set; } = "";

    /// <summary>One line below the picture of the level.</summary>
    [ObservableProperty]
    public partial string WaveNote { get; private set; } = "";

    public bool Listening => MicrophoneNote.Length == 0;

    public bool NotListening => !Listening;

    // --- the cards of the devices ---------------------------------------------

    [ObservableProperty]
    public partial string Microphone { get; private set; } = "";

    [ObservableProperty]
    public partial string MicrophoneState { get; private set; } = "";

    [ObservableProperty]
    public partial string Output { get; private set; } = "";

    [ObservableProperty]
    public partial string SoundState { get; private set; } = "";

    [ObservableProperty]
    public partial string SoundDetail { get; private set; } = "";

    /// <summary>EvoMute holds the sound down now, or could not give all of it back yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SoundActionText))]
    public partial bool IsMuting { get; private set; }

    public string SoundActionText => Strings.Get(IsMuting ? "RestoreAudio" : "MuteNow");

    // --- mode, rules, recovery ------------------------------------------------

    public IReadOnlyList<Choice<OperatingMode>> OperatingModeChoices { get; private set; } = [];

    public OperatingMode OperatingMode
    {
        get => OperatingModes.Of(_settings.Current);
        set
        {
            if (value != OperatingMode)
            {
                _settings.Update(s => OperatingModes.With(s, value));
            }
        }
    }

    [ObservableProperty]
    public partial int ManagedCount { get; private set; }

    [ObservableProperty]
    public partial int ProtectedCount { get; private set; }

    public bool HasRules => ManagedCount > 0;

    public bool HasProtected => ProtectedCount > 0;

    public string ManagedText => Strings.Format("Overview.Rules", ManagedCount);

    public string ProtectedText => Strings.Format("Overview.ProtectedRules", ProtectedCount);

    [ObservableProperty]
    public partial string MutedText { get; private set; } = "0";

    [ObservableProperty]
    public partial string RecoveryText { get; private set; } = "";

    [ObservableProperty]
    public partial string PauseText { get; private set; } = "";

    [ObservableProperty]
    public partial bool CanPause { get; private set; }

    /// <summary>Called by the window while it is visible.</summary>
    public void Refresh()
    {
        var status = _controller.Status;
        if (_stale)
        {
            _stale = false;
            LoadSettings();
        }

        var current = _settings.Current;
        Hero = Hero.Of(status, current, _microphones.Count > 0);
        CanAct = Hero.Action != HeroAction.Test || (!status.Paused && status.SuspendedBy is null);

        Microphone = status.Microphone?.Name ?? NameOf(_microphones, current.MicrophoneDeviceId);
        MicrophoneState = Strings.Get(
            status.Problem == StatusProblem.MicrophoneAccessDenied ? "Overview.MicrophoneBlocked"
            : status.State == EvoMuteState.DeviceUnavailable || !_connected ? "Overview.MicrophoneMissing"
            : "Overview.MicrophoneConnected");

        Level = Math.Round(Math.Clamp(1 + (20 * Math.Log10(Math.Max(status.Level, 1e-6)) / 60), 0, 1), 2);
        Probability = Math.Round(status.SpeechProbability, 2);
        IsSpeech = status.IsSpeech;
        SpeechText = Strings.Get(status.IsSpeech ? "SpeechYes" : "SpeechNo");

        var note = !current.Enabled ? "Off"
            : status.Paused || status.SuspendedBy is not null ? "Paused"
            : current.Trigger == MuteTrigger.HeadsetCallMode ? "Headset"
            : status.InCall ? "Call"
            : status.State is EvoMuteState.DeviceUnavailable or EvoMuteState.Error ? "Problem"
            : status.State == EvoMuteState.Standby ? "Standby"
            : "";
        MicrophoneNote = note.Length == 0 ? "" : Strings.Get("NotListening." + note);

        // Said in words below the picture: that nobody listens, or that it is this window that does.
        WaveNote = Strings.Get(note.Length > 0 ? "Wave.Silent" : current.OnlyWhenMicrophoneInUse ? "Wave.Preview" : "Wave.Live");

        var muting = status.State is EvoMuteState.Muted or EvoMuteState.ReleasePending or EvoMuteState.Restoring;
        if (muting != _wasMuting)
        {
            // What was seen while EvoMute changed the sound says nothing about what the user did.
            _wasMuting = muting;
            Interlocked.Increment(ref _muteChanges);
            _measured = new(true, false, 1);
        }

        if (!muting && Tick % 10 == 0)
        {
            MeasureOutput(current.OutputDeviceId);
        }

        var pending = status is { RestorePending: true, WaitsForApplication: false };
        if (IsMuting && !muting && !pending)
        {
            _soundReturned = Clock();
        }

        var output = _measured;
        var missing = status.Problem == StatusProblem.NoOutput || !output.Exists;
        IsMuting = muting || pending; // also without an output: a mute by hand holds until it is taken back
        MutedText = muting && status.MutedApplications == 0
            ? Strings.Get("Overview.WholeOutput")
            : status.MutedApplications.ToString(System.Globalization.CultureInfo.CurrentCulture);
        SoundState = Strings.Get(missing ? "Overview.SoundMissing"
            : !muting ? output.Muted ? "Overview.SoundMuted" : "Overview.SoundPlaying"
            : status.State == EvoMuteState.Restoring ? "Overview.SoundReturning"
            : status.Mode == MuteMode.AudioDucking ? "Overview.SoundLowered"
            : "Overview.SoundMuted");
        SoundDetail = missing ? Strings.Get("Overview.SoundChoose")
            : !muting ? status.RestorePending ? Strings.Get("Overview.SoundPartly")
                : output.Muted ? Strings.Get("Overview.SoundByYou")
                : output.Volume < 0.005f ? Strings.Format("Overview.SoundVolume", 0)
                : Strings.Get("Overview.SoundNormal")
            : status.MutedApplications == 0 ? Strings.Get("Overview.WholeOutput")
            : Strings.Format("Overview.SoundApplications", status.MutedApplications);
        RecoveryText = Strings.Get(status.RestorePending ? "Recovery.Pending" : muting ? "Recovery.Muting" : "Recovery.Clean");
        PauseText = Strings.Get(status.Paused ? "Resume" : "Pause");
        Tick++;
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        _devices.DevicesChanged -= OnDevicesChanged;
    }

    [RelayCommand]
    private void Act()
    {
        switch (Hero.Action)
        {
            case HeroAction.Restore:
                _controller.RestoreAudio();
                break;
            case HeroAction.ChooseMicrophone or HeroAction.ChooseOutput or HeroAction.ConnectHeadset:
                Navigate(Section.Devices, null);
                break;
            case HeroAction.MicrophonePrivacy:
                _actions.OpenMicrophonePrivacy();
                break;
            case HeroAction.Diagnostics:
                Navigate(Section.Diagnostics, null);
                break;
            default:
                TestMute();
                break;
        }
    }

    [RelayCommand]
    private void SwitchSound()
    {
        // The button says something else once the sound is back. Whoever was about to press "Restore" must not mute.
        if (IsMuting || Clock() - _soundReturned < 1000)
        {
            _controller.RestoreAudio();
        }
        else
        {
            _controller.MuteNow();
        }
    }

    // Not on the user interface thread: a device that is just connecting can keep the answer for seconds.
    private void MeasureOutput(string device)
    {
        if (_sound is null || Interlocked.Exchange(ref _measuring, 1) != 0)
        {
            return;
        }

        var changes = Volatile.Read(ref _muteChanges);
        _ = Task.Run(() =>
        {
            try
            {
                var targets = _sound.OpenTargets(device);
                var found = targets.Count == 0
                    ? new OutputState(false, false, 0)
                    : new(true, targets.All(t => t.Muted), targets.Max(t => t.Volume));
                foreach (var target in targets)
                {
                    target.Dispose();
                }

                if (changes == Volatile.Read(ref _muteChanges))
                {
                    _measured = found;
                }
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // It disappears just now; asked again in a second.
            }
            finally
            {
                Volatile.Write(ref _measuring, 0);
            }
        });
    }

    [RelayCommand]
    private void TestMute() => _controller.TestMute(TimeSpan.FromSeconds(2));

    [RelayCommand]
    private void TogglePause() => _tray.TogglePause();

    [RelayCommand]
    private void ShowOverview() => Navigate(Section.Overview, null);

    [RelayCommand]
    private void ShowProfiles() => Navigate(Section.Profiles, null);

    [RelayCommand]
    private void ShowRules() => Navigate(Section.Applications, ApplicationFilter.WithRule);

    [RelayCommand]
    private void ShowProtected() => Navigate(Section.Applications, ApplicationFilter.Protected);

    // Read on the next refresh: listing devices is too slow to do ten times a second, and they change rarely.
    private void OnDevicesChanged() => _stale = true;

    private void OnSettingsChanged(AppSettings settings)
    {
        _stale = true;
        OnPropertyChanged(nameof(Enabled));
        OnPropertyChanged(nameof(OperatingMode));
    }

    private void LoadSettings()
    {
        var settings = _settings.Current;
        CanPause = settings.Enabled;
        Profile = ProfileRow.Label(settings.ActiveProfile);
        _microphones = _devices.GetMicrophones();
        _outputs = _devices.GetOutputs();
        _connected = settings.MicrophoneDeviceId == AppSettings.DefaultDevice
            ? _microphones.Count > 0
            : _microphones.Any(m => m.Id == settings.MicrophoneDeviceId);
        Output = NameOf(_outputs, settings.OutputDeviceId);
        var modes = OperatingModes.Choices(settings.MuteMode);
        if (!modes.SequenceEqual(OperatingModeChoices))
        {
            OperatingModeChoices = modes;
            OnPropertyChanged(nameof(OperatingModeChoices));
        }

        OnPropertyChanged(nameof(OperatingMode));
        var enabled = settings.Rules.Where(r => r.Enabled).ToList();
        ManagedCount = enabled.Count;
        ProtectedCount = enabled.Count(r => r.Policy is RulePolicy.Exclude or RulePolicy.Suspend);
        foreach (var name in new[] { nameof(HasRules), nameof(HasProtected), nameof(ManagedText), nameof(ProtectedText),
            nameof(ActionText), nameof(SoundActionText) })
        {
            OnPropertyChanged(name);
        }
    }

    private static string NameOf(IReadOnlyList<AudioDeviceInfo> devices, string id) =>
        devices.FirstOrDefault(d => id == AppSettings.DefaultDevice ? d.IsDefault : d.Id == id)?.Name
            ?? Strings.Get(id == AppSettings.DefaultDevice ? "DefaultDevice" : "MissingDevice");
}
