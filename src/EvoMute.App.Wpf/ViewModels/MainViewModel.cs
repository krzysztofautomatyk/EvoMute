using CommunityToolkit.Mvvm.ComponentModel;

namespace EvoMute.Desktop.ViewModels;

/// <summary>The sections of the main window, in the order of the side bar.</summary>
public enum Section
{
    Applications,
    Profiles,
    Audio,
    Automation,
    Shortcuts,
    Diagnostics,
    Settings,
    About,
}

public sealed partial class MainViewModel(
    SettingsViewModel settings, ApplicationsViewModel applications, ProfilesViewModel profiles) : ObservableObject, IDisposable
{
    public SettingsViewModel Settings => settings;

    public ApplicationsViewModel Applications => applications;

    public ProfilesViewModel Profiles => profiles;

    [ObservableProperty]
    public partial int SelectedIndex { get; set; } = (int)Section.Audio;

    public void Show(Section section) => SelectedIndex = (int)section;

    public void Dispose()
    {
        settings.Dispose();
        applications.Dispose();
        profiles.Dispose();
    }
}
