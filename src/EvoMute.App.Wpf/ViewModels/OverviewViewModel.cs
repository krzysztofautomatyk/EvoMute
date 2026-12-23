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
    private IReadOnlyList<AudioDeviceInfo> _microphones = [];
    private IReadOnlyList<AudioDeviceInfo> _outputs = [];
    private bool _stale = true;

    public OverviewViewModel(IEvoMuteController controller, SettingsService settings, IAudioDeviceManager devices, TrayViewModel tray)
    {
        _controller = controller;
        _settings = settings;
        _devices = devices;
        _tray = tray;
        settings.Changed += OnSettingsChanged;
        devices.DevicesChanged += OnDevicesChanged;
        Refresh();
    }

    [ObservableProperty]
    public partial string Microphone { get; private set; } = "";

    [ObservableProperty]
    public partial string Output { get; private set; } = "";

    [ObservableProperty]
    public partial string ModeText { get; private set; } = "";

    /// <summary>0..1 on a logarithmic scale from -60 dB to 0 dB.</summary>
    [ObservableProperty]
    public partial double Level { get; private set; }

    /// <summary>How sure the detector is that it hears speech, 0..1.</summary>
    [ObservableProperty]
    public partial double Probability { get; private set; }

    [ObservableProperty]
    public partial bool IsSpeech { get; private set; }

    [ObservableProperty]
    public partial string SpeechText { get; private set; } = "";

    [ObservableProperty]
    public partial int ManagedCount { get; private set; }

    [ObservableProperty]
    public partial int ProtectedCount { get; private set; }

    [ObservableProperty]
    public partial string MutedText { get; private set; } = "0";

    [ObservableProperty]
    public partial string RecoveryText { get; private set; } = "";

    [ObservableProperty]
    public partial string PauseText { get; private set; } = "";

    [ObservableProperty]
    public partial bool CanPause { get; private set; }

    /// <summary>Why the microphone meters stand still; empty while EvoMute listens.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Listening), nameof(NotListening))]
    public partial string MicrophoneNote { get; private set; } = "";

    public bool Listening => MicrophoneNote.Length == 0;

    public bool NotListening => !Listening;

    /// <summary>Called by the window while it is visible.</summary>
    public void Refresh()
    {
        var status = _controller.Status;
        if (_stale)
        {
            _stale = false;
            LoadSettings();
        }

        Microphone = status.Microphone?.Name ?? NameOf(_microphones, _settings.Current.MicrophoneDeviceId);
        Level = Math.Round(Math.Clamp(1 + (20 * Math.Log10(Math.Max(status.Level, 1e-6)) / 60), 0, 1), 2);
        Probability = Math.Round(status.SpeechProbability, 2);
        IsSpeech = status.IsSpeech;
        SpeechText = Strings.Get(status.IsSpeech ? "SpeechYes" : "SpeechNo");

        var current = _settings.Current;
        var note = !current.Enabled ? "Off"
            : status.Paused || status.SuspendedBy is not null ? "Paused"
            : current.Trigger == MuteTrigger.HeadsetCallMode ? "Headset"
            : status.InCall ? "Call"
            : "";
        MicrophoneNote = note.Length == 0 ? "" : Strings.Get("NotListening." + note);

        var muting = status.State is EvoMuteState.Muted or EvoMuteState.ReleasePending or EvoMuteState.Restoring;
        MutedText = muting && status.MutedApplications == 0
            ? Strings.Get("Overview.WholeOutput")
            : status.MutedApplications.ToString(System.Globalization.CultureInfo.CurrentCulture);
        RecoveryText = Strings.Get(status.RestorePending ? "Recovery.Pending" : muting ? "Recovery.Muting" : "Recovery.Clean");
        PauseText = Strings.Get(status.Paused ? "Resume" : "Pause");
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        _devices.DevicesChanged -= OnDevicesChanged;
    }

    [RelayCommand]
    private void MuteNow() => _controller.MuteNow();

    [RelayCommand]
    private void RestoreAudio() => _controller.RestoreAudio();

    [RelayCommand]
    private void TestMute() => _controller.TestMute(TimeSpan.FromSeconds(2));

    [RelayCommand]
    private void TogglePause() => _tray.TogglePause();

    // Read on the next refresh: listing devices is too slow to do ten times a second, and they change rarely.
    private void OnDevicesChanged() => _stale = true;

    private void OnSettingsChanged(AppSettings settings) => _stale = true;

    private void LoadSettings()
    {
        var settings = _settings.Current;
        CanPause = settings.Enabled;
        _microphones = _devices.GetMicrophones();
        _outputs = _devices.GetOutputs();
        Output = NameOf(_outputs, settings.OutputDeviceId);
        ModeText = Strings.Get("Mode." + settings.MuteMode);
        var enabled = settings.Rules.Where(r => r.Enabled).ToList();
        ManagedCount = enabled.Count;
        ProtectedCount = enabled.Count(r => r.Policy is RulePolicy.Exclude or RulePolicy.Suspend);
    }

    private static string NameOf(IReadOnlyList<AudioDeviceInfo> devices, string id) =>
        devices.FirstOrDefault(d => id == AppSettings.DefaultDevice ? d.IsDefault : d.Id == id)?.Name
            ?? Strings.Get("DefaultDevice");
}
