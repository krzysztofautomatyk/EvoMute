using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace EvoMute.Desktop.ViewModels;

/// <summary>The sections of the main window, in the order of the side bar.</summary>
public enum Section
{
    Overview,
    Applications,
    Profiles,
    Audio,
    Automation,
    Shortcuts,
    Diagnostics,
    Settings,
    Updates,
    About,
}

public sealed partial class MainViewModel(
    OverviewViewModel overview, SettingsViewModel settings, ApplicationsViewModel applications, ProfilesViewModel profiles,
    UpdatesViewModel updates)
    : ObservableObject, IDisposable
{
    private bool _subscribed;

    /// <summary>Call once the window shows the pages.</summary>
    public void Watch()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            settings.PropertyChanged += OnSettingsProperty;
        }
    }

    public OverviewViewModel Overview => overview;

    public SettingsViewModel Settings => settings;

    public ApplicationsViewModel Applications => applications;

    public ProfilesViewModel Profiles => profiles;

    public UpdatesViewModel Updates => updates;

    [RelayCommand]
    private void ShowUpdates() => Show(Section.Updates);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowApplicationsPage), nameof(ShowProfilesPage),
        nameof(ShowShortcutsPage), nameof(ShowDiagnosticsPage))]
    public partial int SelectedIndex { get; set; } = (int)Section.Overview;

    // Advanced pages stay out of the side bar until asked for. One that was opened from elsewhere is shown while there.
    public bool ShowApplicationsPage => Shows(Section.Applications);

    public bool ShowProfilesPage => Shows(Section.Profiles);

    public bool ShowShortcutsPage => Shows(Section.Shortcuts);

    public bool ShowDiagnosticsPage => Shows(Section.Diagnostics);

    private bool Shows(Section section) => settings.IsAdvanced || SelectedIndex == (int)section;

    private void OnSettingsProperty(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName))
        {
            OnPropertyChanged(nameof(ShowApplicationsPage));
            OnPropertyChanged(nameof(ShowProfilesPage));
            OnPropertyChanged(nameof(ShowShortcutsPage));
            OnPropertyChanged(nameof(ShowDiagnosticsPage));
        }
    }

    public void Show(Section section) => SelectedIndex = (int)section;

    public void Dispose()
    {
        settings.PropertyChanged -= OnSettingsProperty;
        overview.Dispose();
        settings.Dispose();
        applications.Dispose();
        profiles.Dispose();
        updates.Dispose();
    }
}
