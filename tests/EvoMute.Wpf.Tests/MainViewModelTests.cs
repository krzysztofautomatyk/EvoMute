using EvoMute.Core;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public void The_tray_opens_the_window_at_the_section_asked_for()
    {
        using var h = new Harness();
        var asked = new List<Section?>();
        h.Tray.SettingsRequested += () => asked.Add(null);
        h.Tray.ApplicationsRequested += () => asked.Add(Section.Applications);
        h.Tray.ProfilesRequested += () => asked.Add(Section.Profiles);

        h.Tray.BuildMenu().Single(e => e.Text == "Applications").Run!();
        h.Tray.ShowProfiles();
        h.Tray.ShowSettings();

        Assert.Equal([Section.Applications, Section.Profiles, null], asked);
    }

    [Fact]
    public void There_is_a_section_only_for_what_exists()
    {
        Assert.DoesNotContain("Updates", Enum.GetNames<Section>());
    }

    [Fact]
    public void Theme_and_accent_are_saved_at_once()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();

        model.Theme = AppTheme.Dark;
        model.AccentColor = "#0A7BFF";
        h.Debouncer.Elapse();

        Assert.Equal((AppTheme.Dark, "#0A7BFF"), (h.Settings.Current.Theme, h.Settings.Current.AccentColor));
        Assert.Equal(3, model.Themes.Count);
        Assert.Contains(model.Accents, a => a.Value == "");
    }
}
