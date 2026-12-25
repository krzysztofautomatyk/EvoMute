using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Desktop.ViewModels;

public sealed record ProfileRow(string Name, bool IsActive, bool IsDefault)
{
    public string Display => Label(Name);

    public bool IsCustom => !Profile.IsBuiltIn(Name);

    /// <summary>What the profile is meant for; its settings are whatever the user chose.</summary>
    public string Purpose => IsActive ? Strings.Get("Profiles.ActiveCard")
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
    private bool _loading;

    public ProfilesViewModel(SettingsService settings, IDialogs dialogs)
    {
        _settings = settings;
        _dialogs = dialogs;
        settings.Changed += OnSettingsChanged;
        Load(settings.Current.ActiveProfile);
    }

    public ObservableCollection<ProfileRow> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Applications), nameof(SelectedTitle), nameof(CanActivate), nameof(CanSetDefault), nameof(IsCustomSelected))]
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

    public void Dispose() => _settings.Changed -= OnSettingsChanged;

    public string SelectedTitle => Selected is { } row ? Strings.Format("Profiles.Selected", row.Display) : "";

    // Not shown for what is so already.
    public bool CanActivate => Selected is { IsActive: false };

    public bool CanSetDefault => Selected is { IsDefault: false };

    public bool IsCustomSelected => HasCustomSelection;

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
        }
    }

    private void Load(string? select)
    {
        _loading = true;
        var settings = _settings.Current;
        var rows = settings.Profiles
            .Select(p => new ProfileRow(p.Name, p.Name == settings.ActiveProfile, p.Name == settings.DefaultProfile))
            .ToList();
        if (!rows.SequenceEqual(Rows))
        {
            Rows.Clear();
            rows.ForEach(Rows.Add);
        }

        Selected = Rows.FirstOrDefault(r => r.Name == select) ?? Rows.FirstOrDefault(r => r.IsActive);
        _loading = false;
    }
}
