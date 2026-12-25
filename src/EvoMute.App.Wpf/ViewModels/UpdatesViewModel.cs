using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoMute.App;
using EvoMute.Core;
using EvoMute.Infrastructure;
using EvoMute.Updates;

namespace EvoMute.Desktop.ViewModels;

/// <summary>The Updates screen. What happens when is decided by <see cref="UpdateCoordinator"/>.</summary>
public sealed partial class UpdatesViewModel : ObservableObject, IDisposable
{
    private readonly UpdateCoordinator _updates;
    private readonly SettingsService _settings;
    private readonly IDialogs _dialogs;
    private readonly IUiDispatcher _ui;
    private string _language;

    /// <param name="signed">This build installs only releases that the publisher signed.</param>
    public UpdatesViewModel(
        UpdateCoordinator updates, SettingsService settings, IDialogs dialogs, IUiDispatcher ui, bool signed = false)
    {
        ChecksPublisher = signed;
        _updates = updates;
        _settings = settings;
        _dialogs = dialogs;
        _ui = ui;
        _language = Strings.CurrentCode;
        updates.Changed += OnChanged;
        settings.Changed += OnSettingsChanged;
    }

    public void Dispose()
    {
        _updates.Changed -= OnChanged;
        _settings.Changed -= OnSettingsChanged;
    }

    private void OnSettingsChanged(AppSettings settings)
    {
        if (Strings.CurrentCode != _language)
        {
            _language = Strings.CurrentCode;
            Modes = BuildModes();
            Channels = BuildChannels();
            _ui.Post(() => OnPropertyChanged(string.Empty));
        }
    }

    private UpdateState State => _updates.State;

    public string Installed => _updates.CurrentVersion == default ? Strings.Format("Updates.NotInstalled", ProductInfo.Version) : _updates.CurrentVersion.ToString();

    public string Available => State.Version?.ToString() ?? "-";

    /// <summary>The newest version that is known to be the newest, or that nobody looked.</summary>
    public string Latest => State.Phase == UpdatePhase.UpToDate ? Installed
        : State.Version is not null ? string.Join(" · ", new[] { Available, SizeText }.Where(t => t.Length > 0))
        : Strings.Get("Updates.Unknown");

    public bool ChecksPublisher { get; }

    public string PublisherTitle => Strings.Get(ChecksPublisher ? "Updates.Publisher.Checked" : "Updates.Publisher.Unchecked");

    public string PublisherText => Strings.Get(ChecksPublisher ? "Updates.Signed" : "Updates.Unsigned");

    public string Notes => State.Release?.Notes ?? "";

    public bool HasNotes => Notes.Length > 0;

    public string SizeText => State.Release is { Size: > 0 } release
        ? string.Format(Strings.CurrentCulture, "{0:0.#} MB", release.Size / (1024.0 * 1024.0))
        : "";

    public int Progress => State.Progress;

    public bool IsDownloading => State.Phase == UpdatePhase.Downloading;

    public string StatusText => _settings.Current.UpdateMode == UpdateMode.Disabled && State.Phase != UpdatePhase.Unsupported
        ? Strings.Get("Updates.Off")
        : State.Phase == UpdatePhase.Failed ? Strings.Get("Updates.Error." + State.Error)
        : Strings.Format("Updates.Phase." + State.Phase, Available);

    public string LastChecked => Time(State.LastChecked);

    public string NextCheck => _settings.Current.UpdateMode > UpdateMode.Manual ? Time(State.NextCheck) : "-";

    public IReadOnlyList<string> History =>
    [
        .. _updates.Record.History.Select(h => string.Join("  ",
            new[] { Time(h.At), $"{h.From} → {h.To}", Strings.Get("Updates.Outcome." + h.Outcome) }.Where(t => t != "-"))),
    ];

    public string? Previous => _updates.PreviousVersion?.ToString();

    // Also for a copy that cannot update: pressing the button then says why, a greyed one says nothing.
    public bool CanCheck => _settings.Current.UpdateMode != UpdateMode.Disabled;

    public bool CanDownload => CanCheck && State.Phase == UpdatePhase.Available;

    public bool CanInstall => CanCheck && State.Phase == UpdatePhase.ReadyToInstall;

    public bool HasHistory => _updates.Record.History.Count > 0;

    public bool CanRollBack => Previous is not null;

    /// <summary>Worth a reminder outside this screen.</summary>
    public bool HasUpdate => CanCheck && _updates.ShouldNotify;

    public string Banner => Strings.Format("Updates.Phase.Available", Available);

    public IReadOnlyList<Choice<UpdateMode>> Modes { get; private set; } = BuildModes();

    public IReadOnlyList<Choice<UpdateChannel>> Channels { get; private set; } = BuildChannels();

    private static IReadOnlyList<Choice<UpdateMode>> BuildModes() =>
        [.. Enum.GetValues<UpdateMode>().Select(m => new Choice<UpdateMode>(m, Strings.Get("Updates.Mode." + m)))];

    private static IReadOnlyList<Choice<UpdateChannel>> BuildChannels() =>
        [.. Enum.GetValues<UpdateChannel>().Select(c => new Choice<UpdateChannel>(c, Strings.Get("Updates.Channel." + c)))];

    public UpdateMode Mode
    {
        get => _settings.Current.UpdateMode;
        set
        {
            if (value != Mode)
            {
                _settings.Update(s => s with { UpdateMode = value });
                OnPropertyChanged(string.Empty);
            }
        }
    }

    public UpdateChannel Channel
    {
        get => _settings.Current.UpdateChannel;
        set
        {
            if (value != Channel)
            {
                _settings.Update(s => s with { UpdateChannel = value });
                OnPropertyChanged(string.Empty);
                _ = _updates.CheckAsync(manual: true); // what was found belongs to the other channel
            }
        }
    }

    [RelayCommand]
    private async Task Check()
    {
        await _updates.CheckAsync(manual: true);
        switch (State.Phase)
        {
            case UpdatePhase.Unsupported:
                _dialogs.Info(Strings.Format("Updates.CannotCheck", Installed));
                break;
            case UpdatePhase.UpToDate:
                _dialogs.Info(Strings.Format("Updates.Newest", Installed));
                break;
            case UpdatePhase.Available:
                _dialogs.Info(Strings.Format("Updates.Found", Available, Installed));
                break;
            case UpdatePhase.Failed:
                _dialogs.Error(StatusText);
                break;
        }
    }

    [RelayCommand]
    private Task Download() => _updates.DownloadAsync();

    [RelayCommand]
    private void Cancel() => _updates.CancelDownload();

    [RelayCommand]
    private Task Install() => _updates.InstallAsync();

    [RelayCommand]
    private void RemindLater() => _updates.RemindLater();

    [RelayCommand]
    private void Skip() => _updates.SkipVersion();

    [RelayCommand]
    private async Task RollBack()
    {
        if (Previous is { } previous && _dialogs.Confirm(Strings.Format("Updates.RollBackConfirm", previous), Strings.Get("Updates.RollBackAction")))
        {
            await _updates.RollBackAsync();
        }
    }

    private static string Time(DateTimeOffset? time) => time?.ToLocalTime().ToString("g", Strings.CurrentCulture) ?? "-";

    private void OnChanged(UpdateState state) => _ui.Post(() => OnPropertyChanged(string.Empty));
}
