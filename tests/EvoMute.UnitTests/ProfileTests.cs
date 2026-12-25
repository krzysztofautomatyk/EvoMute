using EvoMute.Core;

namespace EvoMute.UnitTests;

public sealed class ProfileTests
{
    private static AppSettings New(AppSettings? settings = null) => (settings ?? new AppSettings()).Normalize();

    private static ApplicationRule Rule(string name, RulePolicy policy) => new() { Application = name, Policy = policy };

    [Fact]
    public void The_built_in_profiles_exist_and_Default_is_active()
    {
        var settings = New();

        Assert.Equal(["Default", "Gaming", "Work", "Meetings", "Streaming"], settings.Profiles.Select(p => p.Name));
        Assert.Equal(("Default", "Default"), (settings.ActiveProfile, settings.DefaultProfile));
    }

    [Fact]
    public void Every_profile_keeps_what_was_set_while_it_was_active()
    {
        var work = New(new AppSettings { SpeechReleaseMs = 900 }).SwitchProfile("Work");
        Assert.Equal(900, work.SpeechReleaseMs); // never used before: starts like Default

        var changed = work with { SpeechReleaseMs = 3000, Rules = [Rule("game", RulePolicy.Exclude)], OutputDeviceId = "speakers" };
        var back = changed.Normalize().SwitchProfile("Default");

        Assert.Equal((900, "default"), (back.SpeechReleaseMs, back.OutputDeviceId));
        Assert.Empty(back.Rules);

        var again = back.SwitchProfile("work");
        Assert.Equal((3000, "speakers", "Work"), (again.SpeechReleaseMs, again.OutputDeviceId, again.ActiveProfile));
        Assert.Equal([Rule("game", RulePolicy.Exclude)], again.Rules);
    }

    [Fact]
    public void Switching_to_an_unknown_profile_changes_nothing()
    {
        var settings = New();

        Assert.Same(settings, settings.SwitchProfile("nothing"));
    }

    [Fact]
    public void A_new_profile_copies_the_active_one_and_a_duplicate_copies_its_source()
    {
        var settings = New(new AppSettings { SpeechReleaseMs = 900 }).AddProfile("Night");
        settings = settings.SwitchProfile("Night") with { SpeechReleaseMs = 2000 };
        settings = settings.Normalize().SwitchProfile("Default").DuplicateProfile("Night", "Night");

        Assert.Equal(["Night", "Night (2)"], settings.Profiles.Skip(5).Select(p => p.Name));
        Assert.Equal(2000, settings.SwitchProfile("Night (2)").SpeechReleaseMs);
    }

    [Fact]
    public void Only_custom_profiles_can_be_removed_or_renamed()
    {
        var settings = New().AddProfile("Night").SwitchProfile("Night").SetDefaultProfile("Night");

        Assert.Same(settings, settings.RemoveProfile("Gaming"));
        Assert.Same(settings, settings.RenameProfile("Default", "Mine"));

        var renamed = settings.RenameProfile("Night", "Late");
        Assert.Equal(("Late", "Late"), (renamed.ActiveProfile, renamed.DefaultProfile));

        var removed = renamed.RemoveProfile("Late");
        Assert.Equal(("Default", "Default", 5), (removed.ActiveProfile, removed.DefaultProfile, removed.Profiles.Count));
    }

    [Fact]
    public void A_profile_survives_export_and_import()
    {
        var settings = New().AddProfile("Night").SwitchProfile("Night") with
        {
            SpeechReleaseMs = 2500,
            Rules = [Rule("game", RulePolicy.Exclude)],
        };
        settings = settings.Normalize().AssignApplications("Night", ["game.exe", " "]);

        var imported = New().ImportProfile(ProfileFile.Read(ProfileFile.Write(settings, "Night"))!);

        var profile = imported.Profiles[^1];
        Assert.Equal("Night", profile.Name);
        Assert.Equal(["game"], profile.Applications);
        var active = imported.SwitchProfile("Night");
        Assert.Equal(2500, active.SpeechReleaseMs);
        Assert.Equal([Rule("game", RulePolicy.Exclude)], active.Rules);
    }

    [Fact]
    public void An_imported_profile_never_replaces_one_and_its_values_are_limited()
    {
        var file = """{"format":"evomute-profile","version":1,"profile":{"name":"Work","settings":{"speechReleaseMs":999999}}}"""u8;

        var imported = New().ImportProfile(ProfileFile.Read(file.ToArray())!);

        Assert.Equal("Work (2)", imported.Profiles[^1].Name);
        Assert.Equal(10_000, imported.SwitchProfile("Work (2)").SpeechReleaseMs);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"format":"other","version":1,"profile":{"name":"x"}}""")]
    [InlineData("""{"format":"evomute-profile","version":1,"profile":{"name":"  "}}""")]
    public void A_file_that_is_no_profile_is_rejected(string content)
    {
        Assert.Null(ProfileFile.Read(System.Text.Encoding.UTF8.GetBytes(content)));
    }

    [Fact]
    public void Every_start_begins_with_the_default_profile()
    {
        var folder = Directory.CreateTempSubdirectory("evomute").FullName;
        var path = Path.Combine(folder, "settings.json");
        SettingsService Load() => new(path, Microsoft.Extensions.Logging.Abstractions.NullLogger<SettingsService>.Instance);
        Load().Update(s => s.SetDefaultProfile("Meetings").SwitchProfile("Work") with { SpeechReleaseMs = 900 });

        var started = Load().Current;

        Assert.Equal(("Meetings", 1200), (started.ActiveProfile, started.SpeechReleaseMs));
        Assert.Equal(900, started.SwitchProfile("Work").SpeechReleaseMs);
        Directory.Delete(folder, true);
    }

    private static AppSettings Assigned() =>
        New().AssignApplications("Gaming", ["game"]).AssignApplications("Meetings", ["teams"]);

    private static AppSettings Step(ProfileSelector selector, AppSettings settings, params string[] running) =>
        selector.Next(settings, running) is { } name ? settings.SwitchProfile(name) : settings;

    [Fact]
    public void A_running_program_activates_its_profile_and_the_previous_one_returns_afterwards()
    {
        var selector = new ProfileSelector();
        var settings = Step(selector, Assigned().SwitchProfile("Work"));
        Assert.Equal("Work", settings.ActiveProfile);

        settings = Step(selector, settings, "game");
        Assert.Equal("Gaming", settings.ActiveProfile);

        settings = Step(selector, settings);
        Assert.Equal("Work", settings.ActiveProfile);
    }

    [Fact]
    public void Of_several_programs_the_profile_listed_first_wins()
    {
        var selector = new ProfileSelector();
        var settings = Step(selector, Assigned(), "teams");
        Assert.Equal("Meetings", settings.ActiveProfile);

        settings = Step(selector, settings, "teams", "game");
        Assert.Equal("Gaming", settings.ActiveProfile);

        settings = Step(selector, settings, "teams");
        Assert.Equal("Meetings", settings.ActiveProfile);

        Assert.Equal("Default", Step(selector, settings).ActiveProfile);
    }

    [Fact]
    public void A_manual_choice_wins_while_the_program_keeps_running_and_stays_afterwards()
    {
        var selector = new ProfileSelector();
        var settings = Step(selector, Assigned(), "game");

        settings = Step(selector, settings.SwitchProfile("Work"), "game");
        Assert.Equal("Work", settings.ActiveProfile);
        Assert.Equal("Work", Step(selector, settings).ActiveProfile);

        // Started again later, the program activates its profile again.
        Assert.Equal("Gaming", Step(selector, Step(selector, settings), "game").ActiveProfile);
    }

    [Fact]
    public void A_request_that_is_not_applied_yet_is_not_taken_for_a_manual_choice()
    {
        var selector = new ProfileSelector();
        var settings = Assigned();

        Assert.Equal("Gaming", selector.Next(settings, ["game"]));
        Assert.Equal("Gaming", selector.Next(settings, ["game"]));
        Assert.Equal("Gaming", settings.SwitchProfile("Gaming").ActiveProfile);
        Assert.Null(selector.Next(settings.SwitchProfile("Gaming"), ["game"]));
    }

    [Fact]
    public void Profile_settings_value_equality_compares_lists_by_content()
    {
        var a = new ProfileSettings
        {
            MuteMode = MuteMode.AudioDucking,
            MutedVolumePercent = 25,
            CallApplications = ["Teams", "Zoom"],
            Rules = [Rule("spotify", RulePolicy.Duck)],
        };
        var b = new ProfileSettings
        {
            MuteMode = MuteMode.AudioDucking,
            MutedVolumePercent = 25,
            CallApplications = ["teams", "ZOOM"],
            Rules = [Rule("spotify", RulePolicy.Duck)],
        };
        var c = b with { Rules = [Rule("spotify", RulePolicy.Exclude)] };

        Assert.True(a.ValueEquals(b));
        Assert.False(a.ValueEquals(c));
    }

    [Fact]
    public void Configuration_state_distinguishes_default_unconfigured_same_as_default_and_customized()
    {
        var settings = New();

        Assert.Equal(ProfileConfigurationState.Default, settings.GetConfigurationState(settings.FindProfile("Default")!));
        Assert.Equal(ProfileConfigurationState.Unconfigured, settings.GetConfigurationState(settings.FindProfile("Gaming")!));

        // Visiting Gaming and returning without changes leaves it saved but identical to Default.
        var visited = settings.SwitchProfile("Gaming").SwitchProfile("Default");
        Assert.Equal(ProfileConfigurationState.SameAsDefault, visited.GetConfigurationState(visited.FindProfile("Gaming")!));

        // Changing a setting while Gaming is active marks it Customized (both while active and after leaving).
        var customActive = visited.SwitchProfile("Gaming") with { MuteMode = MuteMode.AudioDucking, MutedVolumePercent = 20 };
        Assert.Equal(ProfileConfigurationState.Customized, customActive.GetConfigurationState(customActive.FindProfile("Gaming")!));

        var back = customActive.Normalize().SwitchProfile("Default");
        Assert.Equal(ProfileConfigurationState.Customized, back.GetConfigurationState(back.FindProfile("Gaming")!));
    }
}
