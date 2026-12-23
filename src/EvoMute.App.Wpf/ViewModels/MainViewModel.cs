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
    public OverviewViewModel Overview => overview;

    public SettingsViewModel Settings => settings;

    public ApplicationsViewModel Applications => applications;

    public ProfilesViewModel Profiles => profiles;

    public UpdatesViewModel Updates => updates;

    [RelayCommand]
    private void ShowUpdates() => Show(Section.Updates);

    [ObservableProperty]
    public partial int SelectedIndex { get; set; } = (int)Section.Overview;

    public void Show(Section section) => SelectedIndex = (int)section;

    public void Dispose()
    {
        overview.Dispose();
        settings.Dispose();
        applications.Dispose();
        profiles.Dispose();
        updates.Dispose();
    }
}
