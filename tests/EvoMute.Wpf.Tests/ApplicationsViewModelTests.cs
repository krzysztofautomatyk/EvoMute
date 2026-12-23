using EvoMute.App;
using EvoMute.Core;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Tests;

public sealed class ApplicationsViewModelTests
{
    private static ApplicationRow Row(ApplicationsViewModel model, string name) => model.Rows.Single(r => r.Name == name);

    [Fact]
    public void Lists_rules_and_programs_with_sound_and_stores_nothing_by_itself()
    {
        using var h = new Harness(new AppSettings { ExcludedApplications = ["obs"] });
        using var model = h.OpenApplications();

        Assert.Equal(["game", "obs", KnownApplications.SystemSounds], model.Rows.Select(r => r.Name));
        Assert.True(Row(model, "game").IsRunning);
        Assert.False(Row(model, "game").HasRule);
        Assert.Equal(RulePolicy.Exclude, Row(model, "obs").Policy);
        Assert.Null(h.Debouncer.Pending);
        Assert.Single(h.Settings.Current.Rules);
    }

    [Fact]
    public void Changing_a_policy_creates_a_rule_that_is_saved_after_the_quiet_time()
    {
        using var h = new Harness();
        using var model = h.OpenApplications();

        Row(model, "game").Policy = RulePolicy.Duck;
        Row(model, "game").VolumePercent = 35;

        Assert.True(Row(model, "game").HasRule);
        Assert.True(Row(model, "game").ShowVolume);
        Assert.Empty(h.Settings.Current.Rules);
        h.Debouncer.Elapse();
        var rule = Assert.Single(h.Settings.Current.Rules);
        Assert.Equal(("game", RulePolicy.Duck, 35, true), (rule.Application, rule.Policy, rule.VolumePercent, rule.Enabled));
    }

    [Theory]
    [InlineData(RulePolicy.Mute, false)]
    [InlineData(RulePolicy.Exclude, false)]
    [InlineData(RulePolicy.Suspend, false)]
    [InlineData(RulePolicy.Custom, true)]
    public void A_level_is_offered_only_where_it_means_something(RulePolicy policy, bool shown)
    {
        using var h = new Harness();
        using var model = h.OpenApplications();

        Row(model, "game").Policy = policy;

        Assert.Equal(shown, Row(model, "game").ShowVolume);
    }

    [Theory]
    [InlineData(@"""C:\Games\StarCraft II.exe""", "StarCraft II")]
    [InlineData(" obs64.exe ", "obs64")]
    [InlineData("chrome*", "chrome*")]
    public void Adds_an_application_by_name_file_or_pattern(string typed, string name)
    {
        using var h = new Harness();
        using var model = h.OpenApplications();

        model.NewName = typed;
        model.AddCommand.Execute(null);
        model.Flush();

        Assert.Equal(name, Assert.Single(h.Settings.Current.Rules).Application);
        Assert.Equal("", model.NewName);
        Assert.False(Row(model, name).IsRunning);
    }

    [Fact]
    public void A_chosen_program_file_is_added_and_an_empty_name_is_not()
    {
        using var h = new Harness();
        using var model = h.OpenApplications();
        model.AddCommand.Execute(null);
        h.Dialogs.OpenFile = null;
        model.ChooseFileCommand.Execute(null);
        model.Flush();
        Assert.Empty(h.Settings.Current.Rules);

        h.Dialogs.OpenFile = @"D:\Games\SC.exe";
        model.ChooseFileCommand.Execute(null);
        model.Flush();

        Assert.Equal("SC", Assert.Single(h.Settings.Current.Rules).Application);
    }

    [Fact]
    public void Removing_a_rule_keeps_a_running_program_in_the_list()
    {
        using var h = new Harness(new AppSettings { ExcludedApplications = ["game", "obs"] });
        using var model = h.OpenApplications();

        Row(model, "game").RemoveCommand.Execute(null);
        Row(model, "obs").RemoveCommand.Execute(null);
        model.Flush();

        Assert.Empty(h.Settings.Current.Rules);
        Assert.False(Row(model, "game").HasRule);
        Assert.DoesNotContain(model.Rows, r => r.Name == "obs");
    }

    [Fact]
    public void Search_filters_by_name_without_case()
    {
        using var h = new Harness(new AppSettings { ExcludedApplications = ["obs"] });
        using var model = h.OpenApplications();

        model.Search = "OB";

        Assert.Equal(["obs"], model.Rows.Select(r => r.Name));
        model.Search = "";
        Assert.Equal(3, model.Rows.Count);
    }

    [Fact]
    public void Closing_saves_and_outside_changes_show()
    {
        using var h = new Harness();
        var model = h.OpenApplications();
        Row(model, "game").Policy = RulePolicy.Suspend;
        model.Dispose();
        Assert.Equal(RulePolicy.Suspend, Assert.Single(h.Settings.Current.Rules).Policy);

        using var reopened = h.OpenApplications();
        h.Settings.Update(s => s with { Rules = [] });

        Assert.False(Row(reopened, "game").HasRule);
    }

    [Fact]
    public void The_menu_and_the_settings_window_open_it()
    {
        using var h = new Harness();
        var requests = 0;
        h.Tray.ApplicationsRequested += () => requests++;

        h.Tray.BuildMenu().Single(e => e.Text == Strings.Get("AppRules")).Run!();
        using var settings = h.OpenSettings();
        settings.OpenApplicationsCommand.Execute(null);

        Assert.Equal(2, requests);
    }

    [Fact]
    public void An_own_icon_is_chosen_and_taken_back()
    {
        using var h = new Harness(new AppSettings { ExcludedApplications = ["obs"] });
        var file = Path.Combine(h.Folder, "obs.png");
        File.WriteAllBytes(file, [7]);
        h.Dialogs.OpenFile = file;
        using var model = h.OpenApplications();
        Assert.Equal((null, "O", false), (Row(model, "obs").Icon, Row(model, "obs").Letter, Row(model, "obs").HasCustomIcon));

        Row(model, "obs").ChooseIconCommand.Execute(null);
        Assert.Equal([7], Row(model, "obs").Icon);
        Assert.True(Row(model, "obs").HasCustomIcon);

        Row(model, "obs").DefaultIconCommand.Execute(null);
        Assert.Null(Row(model, "obs").Icon);
    }

    private static AppSettings WithRules(params (string Name, RulePolicy Policy)[] rules) =>
        new() { Rules = [.. rules.Select(r => new ApplicationRule { Application = r.Name, Policy = r.Policy })] };

    [Fact]
    public void Shows_whether_a_program_runs_and_how_loud_it_is()
    {
        using var h = new Harness(WithRules(("notepad", RulePolicy.Mute), ("edit*", RulePolicy.Duck), ("gone", RulePolicy.Exclude)));
        h.Running.Names.AddRange(["notepad", "editor64"]);
        using var model = h.OpenApplications();

        Assert.Equal("has sound now, volume 80%", Row(model, "game").Status);
        Assert.Equal("running, no sound", Row(model, "notepad").Status);
        Assert.Equal("running, no sound", Row(model, "edit*").Status);
        Assert.Equal("not running", Row(model, "gone").Status);
        Assert.Contains("Default", model.ProfileText);
    }

    [Theory]
    [InlineData(ApplicationFilter.WithSound, "game")]
    [InlineData(ApplicationFilter.WithRule, "gone,obs")]
    [InlineData(ApplicationFilter.NotRunning, "gone,obs")]
    public void Filters_the_list(ApplicationFilter filter, string names)
    {
        using var h = new Harness(WithRules(("obs", RulePolicy.Mute), ("gone", RulePolicy.Exclude)));
        using var model = h.OpenApplications();

        model.Filter = filter;

        Assert.Equal(names.Split(','), model.Rows.Select(r => r.Name));
    }

    [Fact]
    public void Sorts_by_name_sound_or_policy()
    {
        using var h = new Harness(WithRules(("zed", RulePolicy.Mute), ("alpha", RulePolicy.Exclude)));
        using var model = h.OpenApplications();
        Assert.Equal(["alpha", "game", KnownApplications.SystemSounds, "zed"], model.Rows.Select(r => r.Name));

        model.Sort = ApplicationSort.Sound;
        Assert.Equal("game", model.Rows[0].Name);

        model.Sort = ApplicationSort.Policy;
        Assert.Equal(["game", KnownApplications.SystemSounds, "zed", "alpha"], model.Rows.Select(r => r.Name));
    }

    [Fact]
    public void A_group_of_applications_gets_a_policy_or_loses_its_rules()
    {
        using var h = new Harness(WithRules(("obs", RulePolicy.Mute)));
        using var model = h.OpenApplications();
        Assert.False(model.HasSelection);

        Row(model, "obs").IsSelected = true;
        Row(model, "game").IsSelected = true;
        Assert.Equal("2 selected", model.SelectionText);

        model.ApplyToSelectedCommand.Execute(RulePolicy.Exclude);
        h.Debouncer.Elapse();
        Assert.Equal(
            [("game", RulePolicy.Exclude), ("obs", RulePolicy.Exclude)],
            h.Settings.Current.Rules.Select(r => (r.Application, r.Policy)).OrderBy(r => r.Application));
        Assert.True(Row(model, "game").IsSelected); // the selection stays for the next step

        model.ResetSelectedCommand.Execute(null);
        model.Flush();
        Assert.Empty(h.Settings.Current.Rules);
    }

    [Fact]
    public void A_hidden_application_is_not_changed_with_the_group()
    {
        using var h = new Harness(WithRules(("obs", RulePolicy.Mute)));
        using var model = h.OpenApplications();
        model.SelectAllCommand.Execute(null);

        model.Search = "game";
        model.ResetSelectedCommand.Execute(null);
        model.ApplyToSelectedCommand.Execute(RulePolicy.Duck);
        model.Flush();

        Assert.Equal(["game", "obs"], h.Settings.Current.Rules.Select(r => r.Application).Order());
        model.ClearSelectionCommand.Execute(null);
        Assert.False(model.HasSelection);
    }
}
