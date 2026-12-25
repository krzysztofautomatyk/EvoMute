using Microsoft.Extensions.Logging.Abstractions;
using EvoMute.App;
using EvoMute.Core;
using EvoMute.Infrastructure;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Tests;

internal sealed class FakeController : IEvoMuteController
{
    public event Action<CoordinatorStatus>? StateChanged;

    public CoordinatorStatus Status { get; private set; } = new(
        EvoMuteState.Listening, MuteReason.Speech, StatusProblem.None, null, 0, 0, false,
        MuteMode.CompleteSilence, MuteTrigger.Speech, []);

    public bool KeepListening { get; set; }

    public List<string> Calls { get; } = [];

    public event Action<string>? ProfileRequested;

    public void RequestProfile(string name) => ProfileRequested?.Invoke(name);

    public void Report(Func<CoordinatorStatus, CoordinatorStatus> change)
    {
        Status = change(Status);
        StateChanged?.Invoke(Status);
    }

    public event Action<string>? BrowserCallSuspected;

    public void SuspectBrowserCall(string browser) => BrowserCallSuspected?.Invoke(browser);

    public void TreatBrowserAsCall() => Calls.Add("call");

    public int? Calibration { get; set; }

    public Task<int?> CalibrateAsync(TimeSpan duration) => Task.FromResult(Calibration);

    public void MuteNow() => Calls.Add("mute");

    public void RestoreAudio() => Calls.Add("restore");

    public void TestMute(TimeSpan duration) => Calls.Add("test " + duration.TotalSeconds);

    public void Suspend(SuspendReason reason)
    {
        Calls.Add("suspend " + reason);
        Status = Status with { Paused = reason == SuspendReason.User };
    }

    public void Resume(SuspendReason reason)
    {
        Calls.Add("resume " + reason);
        Status = Status with { Paused = false };
    }
}

internal sealed class FakeDevices : IAudioDeviceManager
{
    public event Action? DevicesChanged;

    public List<AudioDeviceInfo> Microphones { get; } = [new("mic", "USB microphone", false, true)];

    public List<AudioDeviceInfo> Outputs { get; } =
        [new("out", "Headphones", false, true), new("tv", "Television", false, false, IsLoudspeaker: true)];

    public void Change() => DevicesChanged?.Invoke();

    public IReadOnlyList<AudioDeviceInfo> GetMicrophones() => [.. Microphones];

    public IReadOnlyList<AudioDeviceInfo> GetOutputs() => [.. Outputs];

    public AudioDeviceInfo? ResolveMicrophone(string configuredId) => Microphones.FirstOrDefault();

    public IReadOnlyCollection<MicrophoneUser> GetMicrophoneUsers() => [];

    public HeadsetProfile GetHeadsetProfile() => HeadsetProfile.Unknown;
}

internal sealed class FakeOutputs : IAudioOutputs
{
    public event Action? SessionCreated { add { } remove { } }

    public IReadOnlyList<IAudioEndpoint> OpenTargets(string configuredId) => [new Endpoint()];

    public IAudioEndpoint? OpenEndpoint(string id) => null;

    public IReadOnlyList<IAudioSession> OpenSessions(string endpointId) => [new Session("game") { Volume = 0.8f }];

    private sealed class Endpoint : IAudioEndpoint
    {
        public string Id => "out";

        public bool CanFade => true;

        public float Volume { get; set; }

        public bool Muted { get; set; }

        public void Dispose()
        {
        }
    }

    private sealed class Session(string application) : IAudioSession
    {
        public string InstanceId => application;

        public string PersistentId => application;

        public string Application => application;

        public bool Muted { get; set; }

        public float Volume { get; set; } = 1;

        public void Dispose()
        {
        }
    }
}

internal sealed class FakeDialogs : IDialogs
{
    public bool Answer { get; set; } = true;

    public string? SaveFile { get; set; }

    public List<string> Shown { get; } = [];

    public string? OpenFile { get; set; }

    public string? ChooseProgram() => OpenFile;

    public void Info(string text) => Shown.Add("info:" + text);

    public void Error(string text) => Shown.Add("error:" + text);

    public void OpenLink(string address) => Shown.Add("link:" + address);

    public bool Confirm(string text, string? action = null)
    {
        Shown.Add("confirm:" + text);
        return Answer;
    }

    public string? ChooseSaveFile(string fileName, string filter = "ZIP|*.zip") => SaveFile;

    public string? ChooseOpenFile(string filter) => OpenFile;

    public void OpenFolder(string path) => Shown.Add("folder:" + path);

    public void RevealFile(string path) => Shown.Add("reveal:" + path);
}

internal sealed class ImmediateUi : IUiDispatcher
{
    public void Post(Action action) => action();
}

/// <summary>Holds the action until the test lets the quiet time pass.</summary>
internal sealed class ManualDebouncer : IDebouncer
{
    public Action? Pending { get; private set; }

    public void Schedule(Action action) => Pending = action;

    public void Cancel() => Pending = null;

    public void Elapse()
    {
        var action = Pending;
        Pending = null;
        action?.Invoke();
    }
}

internal sealed class FakeHotkey : IGlobalHotkey
{
    public event Action<ShortcutAction>? Pressed;

    public Dictionary<ShortcutAction, string> Registered { get; } = [];

    public bool Succeeds { get; set; } = true;

    public IReadOnlyDictionary<ShortcutAction, ShortcutState> Apply(AppSettings settings)
    {
        Release();
        return ShortcutRegistrar.Apply(settings, (action, _) =>
        {
            if (Succeeds)
            {
                Registered[action] = settings.ShortcutOf(action);
            }

            return Succeeds;
        });
    }

    public void Release() => Registered.Clear();

    public void Press(ShortcutAction action = ShortcutAction.Toggle) => Pressed?.Invoke(action);
}

internal sealed class FakeRunning : IRunningApplications
{
    public List<string> Names { get; } = ["game"];

    public IReadOnlyCollection<string> GetNames() => Names;
}

internal sealed class FakeStartup : IStartupRegistration
{
    public bool? Enabled { get; private set; }

    public void Apply(bool enabled) => Enabled = enabled;
}

/// <summary>The view models with a settings file in a folder of their own.</summary>
internal sealed class Harness : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("evomute-wpf-").FullName;
    private TrayViewModel? _tray;

    public Harness(AppSettings? settings = null, string language = "en")
    {
        Strings.Use(language);
        Settings = new SettingsService(Path.Combine(_folder, "settings.json"), NullLogger<SettingsService>.Instance);
        Settings.Update(_ => (settings ?? new AppSettings()) with { Language = language });
        Actions = new AppActions(Dialogs, Controller, Devices, NullLogger<AppActions>.Instance);
    }

    public FakeController Controller { get; } = new();

    public FakeDevices Devices { get; } = new();

    public FakeDialogs Dialogs { get; } = new();

    public ManualDebouncer Debouncer { get; } = new();

    public FakeHotkey Hotkey { get; } = new();

    public FakeStartup Startup { get; } = new();

    public FakeRunning Running { get; } = new();

    public SettingsService Settings { get; }

    public AppActions Actions { get; }

    public TrayViewModel Tray => _tray ??= new TrayViewModel(Controller, Settings, Devices, Startup, Hotkey, Actions, new ImmediateUi());

    public SettingsViewModel OpenSettings() =>
        new(Controller, Settings, Devices, Actions, Tray, Dialogs, Debouncer, new ImmediateUi());

    public ApplicationsViewModel OpenApplications() =>
        new(Settings, new FakeOutputs(), Running, Dialogs, Debouncer, new IconStore(Path.Combine(_folder, "icons"), _ => null, bytes => bytes));

    /// <summary>The model of the whole window, as <c>SettingsWindows</c> puts it together.</summary>
    public MainViewModel OpenMain(bool signed = false) => new(
        OpenOverview(),
        OpenSettings(),
        OpenApplications(),
        new ProfilesViewModel(Settings, Dialogs, Devices, new ImmediateUi()),
        new UpdatesViewModel(
            new EvoMute.Updates.UpdateCoordinator(
                new UpdatesViewModelTests.Backend(),
                new UpdatesViewModelTests.Host(),
                new EvoMute.Updates.UpdateStore(Path.Combine(_folder, "update.json"), NullLogger.Instance),
                () => new(Settings.Current.UpdateMode, Settings.Current.UpdateChannel),
                NullLogger.Instance),
            Settings, Dialogs, new ImmediateUi(), signed));

    public OverviewViewModel OpenOverview() => new(Controller, Settings, Devices, Tray, Actions) { Clock = () => Now };

    /// <summary>The clock of the overview in milliseconds.</summary>
    public long Now { get; set; } = 1_000_000;

    public string Folder => _folder;

    public void Dispose()
    {
        _tray?.Dispose();
        Directory.Delete(_folder, recursive: true);
    }
}
