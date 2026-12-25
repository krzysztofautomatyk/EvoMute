using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace EvoMute.Desktop.ViewModels;

/// <summary>The pages of the main window: first those of the side bar in their order, then the ones inside Settings.</summary>
public enum Section
{
    Overview,
    Applications,
    Profiles,
    Automation,
    Devices,
    Settings,
    Shortcuts,
    Diagnostics,
    Updates,
    About,
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    public MainViewModel(
        OverviewViewModel overview, SettingsViewModel settings, ApplicationsViewModel applications, ProfilesViewModel profiles,
        UpdatesViewModel updates)
    {
        (Overview, Settings, Applications, Profiles, Updates) = (overview, settings, applications, profiles, updates);
        overview.Navigate = (section, filter) =>
        {
            if (filter is { } wanted)
            {
                applications.Search = "";
                applications.Filter = wanted;
            }

            Show(section);
        };
        profiles.Navigate = Show;
    }

    public OverviewViewModel Overview { get; }

    public SettingsViewModel Settings { get; }

    public ApplicationsViewModel Applications { get; }

    public ProfilesViewModel Profiles { get; }

    public UpdatesViewModel Updates { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedIndex), nameof(IsSubPage), nameof(IsOverview))]
    public partial Section Section { get; set; } = Section.Overview;

    /// <summary>The entry of the side bar; a page inside Settings keeps "Settings" selected.</summary>
    public int SelectedIndex
    {
        get => Math.Min((int)Section, (int)Section.Settings);
        set
        {
            // The list reports -1 while it is being built, and its own entry when a page inside Settings opens.
            if (value >= 0 && value != SelectedIndex)
            {
                Section = (Section)value;
            }
        }
    }

    public bool IsSubPage => Section > Section.Settings;

    public bool IsOverview => Section == Section.Overview;

    /// <summary>The window is too narrow for the names in the side bar.</summary>
    [ObservableProperty]
    public partial bool IsCompact { get; set; }

    /// <summary>The window is too low for the generous spacing; every entry must stay in sight.</summary>
    [ObservableProperty]
    public partial bool IsShort { get; set; }

    [RelayCommand]
    private void Open(Section section) => Show(section);

    /// <summary>From a page inside Settings to Settings.</summary>
    [RelayCommand]
    private void Back()
    {
        if (IsSubPage)
        {
            Section = Section.Settings;
        }
    }

    public void Show(Section section) => Section = section;

    public void Dispose()
    {
        Overview.Dispose();
        Settings.Dispose();
        Applications.Dispose();
        Profiles.Dispose();
        Updates.Dispose();
    }
}
