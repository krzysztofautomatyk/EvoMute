using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Desktop.ViewModels;

public sealed record ProfileRow(
    string Name,
    bool IsActive,
    bool IsDefault,
    string Subtitle = "",
    string Footer = "")
{
    public string Display => Label(Name);

    public bool IsCustom => !Profile.IsBuiltIn(Name);

    public bool HasFooter => Footer.Length > 0;

    /// <summary>Honest runtime state or summary for the card.</summary>
    public string Purpose => Subtitle.Length > 0 ? Subtitle
        : IsActive ? Strings.Get("Profiles.ActiveCard")
        : IsCustom ? Strings.Get("Profiles.Custom")
        : Strings.Get("Profile.Purpose." + Name);

    /// <summary>What a screen reader says for the list item.</summary>
    public override string ToString() => string.Join(", ", new[]
    {
        Display,
        IsActive ? Strings.Get("Profiles.Active") : null,
        IsDefault ? Strings.Get("Profiles.Default") : null,
    }.OfType<string>());

    /// <summary>Built-in profiles have a translated name, the user's own ones the name they were given.</summary>
    public static string Label(string name) => Profile.IsBuiltIn(name) ? Strings.Get("Profile." + name) : name;
}

public sealed partial class ProfilesViewModel : ObservableObject, IDisposable
{
    private const string Filter = "EvoMute|*.json";

    private readonly SettingsService _settings;
    private readonly IDialogs _dialogs;
    private readonly IAudioDeviceManager? _devices;
    private readonly IUiDispatcher? _ui;
    private IReadOnlyList<AudioDeviceInfo> _microphones = [];
    private IReadOnlyList<AudioDeviceInfo> _outputs = [];
    private bool _loading;
    private bool _disposed;

    public ProfilesViewModel(SettingsService settings, IDialogs dialogs, IAudioDeviceManager? devices = null, IUiDispatcher? ui = null)
    {
        _settings = settings;
        _dialogs = dialogs;
        _devices = devices;
        _ui = ui;
        RefreshDevices();
        settings.Changed += OnSettingsChanged;
        if (_devices is not null)
        {
            _devices.DevicesChanged += OnDevicesChanged;
        }

        Load(settings.Current.ActiveProfile);
    }

    public Action<Section>? Navigate { get; set; }

    public ObservableCollection<ProfileRow> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(Applications), nameof(SelectedTitle), nameof(SelectedStatus), nameof(CanActivate), nameof(CanSetDefault),
        nameof(IsCustomSelected), nameof(IsSelectedActive), nameof(SummaryHeading), nameof(SummaryTrigger),
        nameof(SummaryMuting), nameof(SummaryDevices), nameof(SummaryCalls), nameof(SummaryRules))]
    [NotifyCanExecuteChangedFor(
        nameof(ActivateCommand), nameof(SetDefaultCommand), nameof(DuplicateCommand), nameof(RenameCommand),
        nameof(DeleteCommand), nameof(ExportCommand))]
    public partial ProfileRow? Selected { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial string NewName { get; set; } = "";

    /// <summary>The other name for the selected profile.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand))]
    public partial string OtherName { get; set; } = "";

    // A name typed for one profile must not go to another.
    partial void OnSelectedChanged(ProfileRow? oldValue, ProfileRow? newValue)
    {
        if (oldValue?.Name != newValue?.Name && !_loading)
        {
            OtherName = "";
        }
    }

    private bool HasNewName => !string.IsNullOrWhiteSpace(NewName);

    private bool CanRename => HasCustomSelection && !string.IsNullOrWhiteSpace(OtherName);

    /// <summary>The programs of the selected profile, separated by commas; saved at once.</summary>
    public string Applications
    {
        get => Selected is { } row && _settings.Current.FindProfile(row.Name) is { } profile
            ? string.Join(", ", profile.Applications)
            : "";
        set
        {
            if (Selected is { } row && value != Applications)
            {
                _settings.Update(s => s.AssignApplications(row.Name, value.Split(',').Select(ApplicationRules.CleanName).ToList()));
                OnPropertyChanged();
            }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _settings.Changed -= OnSettingsChanged;
        if (_devices is not null)
        {
            _devices.DevicesChanged -= OnDevicesChanged;
        }
    }

    public string SelectedTitle => Selected is { } row ? row.Display : "";

    public string SelectedStatus
    {
        get
        {
            if (Selected is not { } row || _settings.Current.FindProfile(row.Name) is not { } profile)
            {
                return "";
            }

            if (row.IsActive)
            {
                return Strings.Get("Profiles.ActiveStatus");
            }

            return _settings.Current.GetConfigurationState(profile) == ProfileConfigurationState.Unconfigured
                ? Strings.Get("Profiles.InactiveDefaultStatus")
                : Strings.Get("Profiles.InactiveStatus");
        }
    }

    public string SummaryHeading
    {
        get
        {
            if (Selected is not { } row || _settings.Current.FindProfile(row.Name) is not { } profile)
            {
                return Strings.Get("Profiles.Summary");
            }

            var state = _settings.Current.GetConfigurationState(profile);
            return state is ProfileConfigurationState.Unconfigured or ProfileConfigurationState.SameAsDefault
                ? Strings.Get("Profiles.SummaryInherits")
                : Strings.Get("Profiles.Summary");
        }
    }

    public string SummaryTrigger => SelectedSettings is { } s ? Strings.Get("Trigger." + s.Trigger) : "";

    public string SummaryMuting
    {
        get
        {
            if (SelectedSettings is not { } s)
            {
                return "";
            }

            var text = FormatMuting(s);
            return s.PauseMedia ? $"{text} · {Strings.Get("Profiles.Summary.PauseMedia")}" : text;
        }
    }

    public string SummaryDevices => SelectedSettings is { } s
        ? $"{ResolveDevice(_microphones, s.MicrophoneDeviceId)} → {ResolveDevice(_outputs, s.OutputDeviceId)}"
        : "";

    public string SummaryCalls => SelectedSettings is { } s
        ? Strings.Get(s.PauseDuringCalls ? "Profiles.Summary.CallsOn" : "Profiles.Summary.CallsOff")
        : "";

    public string SummaryRules
    {
        get
        {
            if (SelectedSettings is not { } s)
            {
                return "";
            }

            var enabled = s.Rules.Count(r => r.Enabled);
            return enabled == 0
                ? Strings.Get("Profiles.Summary.RulesNone")
                : Strings.Format("Profiles.Summary.RulesCount", enabled);
        }
    }

    // Not shown for what is so already.
    public bool CanActivate => Selected is { IsActive: false };

    public bool CanSetDefault => Selected is { IsDefault: false };

    public bool IsCustomSelected => HasCustomSelection;

    public bool IsSelectedActive => Selected is { IsActive: true };

    private ProfileSettings? SelectedSettings =>
        Selected is { } row && _settings.Current.FindProfile(row.Name) is { } profile
            ? _settings.Current.SettingsOf(profile)
            : null;

    [RelayCommand]
    private void EditIn(Section section) => Navigate?.Invoke(section);

    private bool HasSelection => Selected is not null;

    private bool HasCustomSelection => Selected is { IsCustom: true };

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Activate() => _settings.Update(s => s.SwitchProfile(Selected!.Name));

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void SetDefault() => _settings.Update(s => s.SetDefaultProfile(Selected!.Name));

    [RelayCommand(CanExecute = nameof(HasNewName))]
    private void Add() => Added(s => s.AddProfile(NewName));

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Duplicate()
    {
        var source = Selected!.Name;
        Added(s => s.DuplicateProfile(source, NewName.Trim().Length > 0 ? NewName : source));
    }

    [RelayCommand(CanExecute = nameof(CanRename))]
    private void Rename()
    {
        var old = Selected!.Name;
        var at = Rows.IndexOf(Selected);
        _settings.Update(s => s.RenameProfile(old, OtherName));
        Selected = Rows.ElementAtOrDefault(at);
        OtherName = "";
    }

    [RelayCommand(CanExecute = nameof(HasCustomSelection))]
    private void Delete()
    {
        var name = Selected!.Name;
        if (_dialogs.Confirm(string.Format(Strings.Get("Profiles.ConfirmDelete"), name), Strings.Get("Profiles.Delete")))
        {
            _settings.Update(s => s.RemoveProfile(name));
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Export()
    {
        var name = Selected!.Name;
        var file = string.Join("_", name.Split(Path.GetInvalidFileNameChars())) + ".json";
        if (_dialogs.ChooseSaveFile(file, Filter) is not { } path)
        {
            return;
        }

        try
        {
            File.WriteAllBytes(path, ProfileFile.Write(_settings.Current, name));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _dialogs.Error(e.Message);
        }
    }

    [RelayCommand]
    private void Import()
    {
        if (_dialogs.ChooseOpenFile(Filter) is not { } path)
        {
            return;
        }

        try
        {
            if (new FileInfo(path).Length <= 1024 * 1024 && ProfileFile.Read(File.ReadAllBytes(path)) is { } profile)
            {
                Added(s => s.ImportProfile(profile));
            }
            else
            {
                _dialogs.Error(Strings.Get("Profiles.ImportFailed"));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _dialogs.Error(e.Message);
        }
    }

    // A new profile is the last one; select it.
    private void Added(Func<AppSettings, AppSettings> change)
    {
        var before = Rows.Count;
        _settings.Update(change);
        if (Rows.Count > before)
        {
            Selected = Rows[^1];
            NewName = "";
        }
    }

    private void OnSettingsChanged(AppSettings settings)
    {
        if (!_loading)
        {
            Load(Selected?.Name);
            NotifySummaryChanged();
        }
    }

    private void OnDevicesChanged()
    {
        void Update()
        {
            if (!_disposed)
            {
                RefreshDevices();
                OnPropertyChanged(nameof(SummaryDevices));
            }
        }

        if (_ui is not null)
        {
            _ui.Post(Update);
        }
        else
        {
            Update();
        }
    }

    private void RefreshDevices()
    {
        if (_devices is null)
        {
            return;
        }

        _microphones = _devices.GetMicrophones();
        _outputs = _devices.GetOutputs();
    }

    private void NotifySummaryChanged()
    {
        OnPropertyChanged(nameof(Applications));
        OnPropertyChanged(nameof(SelectedStatus));
        OnPropertyChanged(nameof(SummaryHeading));
        OnPropertyChanged(nameof(SummaryTrigger));
        OnPropertyChanged(nameof(SummaryMuting));
        OnPropertyChanged(nameof(SummaryDevices));
        OnPropertyChanged(nameof(SummaryCalls));
        OnPropertyChanged(nameof(SummaryRules));
    }

    private void Load(string? select)
    {
        _loading = true;
        var settings = _settings.Current;
        var rows = settings.Profiles
            .Select(p => CreateRow(settings, p))
            .ToList();
        if (!rows.SequenceEqual(Rows))
        {
            Rows.Clear();
            rows.ForEach(Rows.Add);
        }

        Selected = Rows.FirstOrDefault(r => r.Name == select) ?? Rows.FirstOrDefault(r => r.IsActive);
        _loading = false;
    }

    private static ProfileRow CreateRow(AppSettings settings, Profile profile)
    {
        var isActive = profile.Name == settings.ActiveProfile;
        var isDefault = profile.Name == settings.DefaultProfile;
        var state = settings.GetConfigurationState(profile);
        var effective = settings.SettingsOf(profile);
        var subtitle = isActive ? Strings.Get("Profiles.ActiveCard")
            : state switch
            {
                ProfileConfigurationState.Unconfigured => Strings.Get("Profiles.Unconfigured"),
                ProfileConfigurationState.SameAsDefault => Strings.Get("Profiles.SameAsDefault"),
                _ => FormatMuting(effective),
            };
        var auto = profile.Applications.Count > 0
            ? Strings.Format("Profiles.AutoTag", string.Join(", ", profile.Applications))
            : "";
        var footer = (isDefault, auto.Length > 0) switch
        {
            (true, true) => $"{Strings.Get("Profiles.DefaultCard")} · {auto}",
            (true, false) => Strings.Get("Profiles.DefaultCard"),
            (false, true) => auto,
            _ => "",
        };
        return new ProfileRow(profile.Name, isActive, isDefault, subtitle, footer);
    }

    private static string FormatMuting(ProfileSettings s) =>
        s.MuteMode == MuteMode.AudioDucking
            ? Strings.Format("Profiles.Summary.Ducking", Strings.Get("Mode." + s.MuteMode), s.MutedVolumePercent)
            : Strings.Get("Mode." + s.MuteMode);

    private static string ResolveDevice(IReadOnlyList<AudioDeviceInfo> devices, string id) =>
        devices.FirstOrDefault(d => id == AppSettings.DefaultDevice ? d.IsDefault : d.Id == id)?.Name
        ?? Strings.Get(id == AppSettings.DefaultDevice ? "DefaultDevice" : "MissingDevice");
}
