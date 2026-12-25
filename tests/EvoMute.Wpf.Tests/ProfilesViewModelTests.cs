using EvoMute.Core;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Tests;

public sealed class ProfilesViewModelTests
{
    private static ProfilesViewModel Open(Harness h) => new(h.Settings, h.Dialogs, h.Devices, new ImmediateUi());

    private static void Select(ProfilesViewModel model, string name) => model.Selected = model.Rows.Single(r => r.Name == name);

    [Fact]
    public void Profiles_are_listed_and_one_can_be_activated_and_made_default()
    {
        using var h = new Harness();
        var model = Open(h);
        Assert.Equal(["Default", "Gaming", "Work", "Meetings", "Streaming"], model.Rows.Select(r => r.Name));

        Select(model, "Work");
        model.ActivateCommand.Execute(null);
        model.SetDefaultCommand.Execute(null);

        Assert.Equal(("Work", "Work"), (h.Settings.Current.ActiveProfile, h.Settings.Current.DefaultProfile));
        Assert.Equal((true, true, "Work"), (model.Selected!.IsActive, model.Selected.IsDefault, model.Selected.Name));
    }

    [Fact]
    public void A_custom_profile_is_added_renamed_duplicated_and_deleted_after_confirmation()
    {
        using var h = new Harness();
        var model = Open(h);

        model.NewName = "Night";
        model.AddCommand.Execute(null);
        Assert.Equal("Night", model.Selected!.Name);
        model.OtherName = "Late";
        model.RenameCommand.Execute(null);
        model.DuplicateCommand.Execute(null);
        Assert.Equal(["Late", "Late (2)"], model.Rows.Skip(5).Select(r => r.Name));

        h.Dialogs.Answer = false;
        model.DeleteCommand.Execute(null);
        Assert.Equal(7, model.Rows.Count);
        h.Dialogs.Answer = true;
        model.DeleteCommand.Execute(null);
        Assert.Equal(6, model.Rows.Count);

        Select(model, "Gaming");
        Assert.False(model.DeleteCommand.CanExecute(null));
        Assert.False(model.RenameCommand.CanExecute(null));
    }

    [Fact]
    public void A_name_typed_for_one_profile_does_not_go_to_another()
    {
        using var h = new Harness();
        var model = Open(h);
        foreach (var name in new[] { "One", "Two" })
        {
            model.NewName = name;
            model.AddCommand.Execute(null);
        }

        Select(model, "One");
        model.OtherName = "Other";
        Select(model, "Two");

        Assert.False(model.RenameCommand.CanExecute(null));
    }

    [Fact]
    public void Programs_are_assigned_to_the_selected_profile()
    {
        using var h = new Harness();
        var model = Open(h);
        Select(model, "Gaming");

        model.Applications = "game.exe, other";

        Assert.Equal(["game", "other"], h.Settings.Current.FindProfile("Gaming")!.Applications);
        Assert.Equal("game, other", model.Applications);
        Select(model, "Work");
        Assert.Equal("", model.Applications);
    }

    [Fact]
    public void A_profile_is_exported_and_imported_and_a_wrong_file_is_reported()
    {
        using var h = new Harness();
        var model = Open(h);
        var file = Path.Combine(h.Folder, "gaming.json");
        h.Dialogs.SaveFile = h.Dialogs.OpenFile = file;
        Select(model, "Gaming");

        model.ExportCommand.Execute(null);
        model.ImportCommand.Execute(null);
        Assert.Equal("Gaming (2)", model.Selected!.Name);

        File.WriteAllText(file, "nonsense");
        model.ImportCommand.Execute(null);
        Assert.Equal(6, model.Rows.Count);
        Assert.Contains(h.Dialogs.Shown, s => s.StartsWith("error:", StringComparison.Ordinal));
    }

    [Fact]
    public void The_tray_switches_profiles_and_follows_what_automation_asks_for()
    {
        using var h = new Harness();
        var menu = h.Tray.BuildMenu().Single(e => e.Text == "Profile: Default");

        menu.Children!.Single(e => e.Text == "Gaming").Run!();
        Assert.Equal("Gaming", h.Settings.Current.ActiveProfile);
        Assert.True(h.Tray.BuildMenu().Single(e => e.Text == "Profile: Gaming").Children!.Single(e => e.Text == "Gaming").Checked);

        h.Controller.RequestProfile("Work");
        Assert.Equal("Work", h.Settings.Current.ActiveProfile);
    }

    [Fact]
    public void Rules_not_saved_yet_are_not_written_into_the_next_profile()
    {
        using var h = new Harness();
        var rules = h.OpenApplications();
        rules.NewName = "game";
        rules.AddCommand.Execute(null);

        h.Settings.Update(s => s.SwitchProfile("Work"));
        rules.Flush();

        Assert.Empty(h.Settings.Current.Rules);
    }

    [Fact]
    public void Selected_profile_summary_reflects_state_settings_devices_and_updates_when_devices_change()
    {
        using var h = new Harness();
        using var model = Open(h);

        // Unused built-in profile clearly states it mirrors Default.
        Select(model, "Gaming");
        Assert.Equal("Same as Default (not customised)", model.Selected!.Purpose);
        Assert.Equal("Profile settings (currently same as Default)", model.SummaryHeading);
        Assert.Contains("USB microphone", model.SummaryDevices);
        Assert.Contains("Headphones", model.SummaryDevices);
        Assert.False(model.IsSelectedActive);

        // Customising Gaming updates summary (ducking %, pause media, calls, enabled rules).
        model.ActivateCommand.Execute(null);
        Assert.True(model.IsSelectedActive);
        h.Settings.Update(s => s with
        {
            MuteMode = MuteMode.AudioDucking,
            MutedVolumePercent = 25,
            PauseMedia = true,
            PauseDuringCalls = false,
            Rules = [new ApplicationRule { Application = "spotify", Policy = RulePolicy.Duck, Enabled = true }],
        });

        Assert.Equal("Profile settings", model.SummaryHeading);
        Assert.Contains("25%", model.SummaryMuting);
        Assert.Contains("pause players", model.SummaryMuting);
        Assert.Equal("Mute during calls too", model.SummaryCalls);
        Assert.Equal("1 enabled", model.SummaryRules);

        // Changing connected devices refreshes SummaryDevices.
        h.Devices.Microphones.Clear();
        h.Devices.Microphones.Add(new AudioDeviceInfo("m2", "Studio Mic", false, true));
        h.Devices.Change();
        Assert.Contains("Studio Mic", model.SummaryDevices);

        // Quick-edit navigation routes to requested section.
        Section? navigated = null;
        model.Navigate = s => navigated = s;
        model.EditInCommand.Execute(Section.Devices);
        Assert.Equal(Section.Devices, navigated);
    }
}
