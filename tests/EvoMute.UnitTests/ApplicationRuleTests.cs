using Microsoft.Extensions.Logging.Abstractions;
using EvoMute.Core;

namespace EvoMute.UnitTests;

public sealed class ApplicationRuleTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("evomute").FullName;

    private string SettingsPath => Path.Combine(_directory, "settings.json");

    public void Dispose() => Directory.Delete(_directory, true);

    private SettingsService Load() => new(SettingsPath, NullLogger<SettingsService>.Instance);

    private static ApplicationRule Rule(string name, RulePolicy policy, int priority = 0) =>
        new() { Application = name, Policy = policy, Priority = priority };

    private static RulePolicy? Winner(string application, params ApplicationRule[] rules) =>
        ApplicationRules.Find(rules, application)?.Policy;

    [Theory]
    [InlineData("Spotify", "spotify", true)]
    [InlineData("chrome", "chrome", true)]
    [InlineData("chrome", "chromedriver", false)]
    [InlineData("chrome*", "chromedriver", true)]
    [InlineData("Star?raft", "StarCraft", true)]
    [InlineData("a.b", "axb", false)]
    public void Names_match_with_wildcards_and_without_case(string pattern, string application, bool matches) =>
        Assert.Equal(matches, Winner(application, Rule(pattern, RulePolicy.Mute)) is not null);

    [Fact]
    public void A_disabled_rule_is_ignored() =>
        Assert.Null(Winner("vlc", Rule("vlc", RulePolicy.Mute) with { Enabled = false }));

    [Fact]
    public void Priority_then_exact_name_then_longer_pattern_then_the_gentler_policy_wins()
    {
        Assert.Equal(RulePolicy.Mute, Winner("game", Rule("game", RulePolicy.Exclude), Rule("g*", RulePolicy.Mute, priority: 1)));
        Assert.Equal(RulePolicy.Mute, Winner("game", Rule("g*", RulePolicy.Exclude), Rule("game", RulePolicy.Mute)));
        Assert.Equal(RulePolicy.Mute, Winner("game", Rule("g*", RulePolicy.Exclude), Rule("gam*", RulePolicy.Mute)));
        Assert.Equal(RulePolicy.Exclude, Winner("game", Rule("gam*", RulePolicy.Mute), Rule("*ame", RulePolicy.Exclude)));
    }

    [Fact]
    public void The_order_of_the_rules_does_not_matter()
    {
        ApplicationRule[] rules = [Rule("gam*", RulePolicy.Duck), Rule("*ame", RulePolicy.Duck) with { VolumePercent = 70 }];

        Assert.Same(ApplicationRules.Find(rules, "game"), ApplicationRules.Find([.. rules.Reverse()], "game"));
    }

    [Theory]
    [InlineData(RulePolicy.Default, MuteMode.CompleteSilence, true, 0)]
    [InlineData(RulePolicy.Default, MuteMode.ApplicationMuting, true, 0)]
    [InlineData(RulePolicy.Default, MuteMode.AudioDucking, false, 30)]
    [InlineData(RulePolicy.Mute, MuteMode.AudioDucking, true, 0)]
    public void Default_follows_the_global_mode(RulePolicy policy, MuteMode mode, bool mute, int percent)
    {
        var change = ApplicationRules.Change([Rule("vlc", policy)], "vlc", mode, duckPercent: 30);

        Assert.Equal((mute, percent, false), (change!.Value.Mute, change.Value.Percent, change.Value.Relative));
    }

    [Fact]
    public void Duck_is_absolute_custom_is_relative_and_zero_mutes()
    {
        SessionChange? Change(RulePolicy policy, int percent) => ApplicationRules.Change(
            [Rule("vlc", policy) with { VolumePercent = percent }], "vlc", MuteMode.CompleteSilence, 0);

        Assert.Equal(new SessionChange(false, 40, false), Change(RulePolicy.Duck, 40));
        Assert.Equal(new SessionChange(false, 40, true), Change(RulePolicy.Custom, 40));
        Assert.True(Change(RulePolicy.Duck, 0)!.Value.Mute);
    }

    [Theory]
    [InlineData(RulePolicy.Exclude)]
    [InlineData(RulePolicy.Suspend)]
    public void Excluded_and_suspending_applications_are_not_touched(RulePolicy policy) =>
        Assert.Null(ApplicationRules.Change([Rule("vlc", policy)], "vlc", MuteMode.CompleteSilence, 0));

    [Fact]
    public void Excluded_applications_of_an_older_file_become_rules()
    {
        File.WriteAllText(SettingsPath, """{ "settingsVersion": 2, "excludedApplications": ["vlc.exe", "obs64"] }""");

        var loaded = Load();

        Assert.Equal([("vlc", RulePolicy.Exclude), ("obs64", RulePolicy.Exclude)], loaded.Current.Rules.Select(r => (r.Application, r.Policy)));
        Assert.Equal(["vlc", "obs64"], loaded.Current.ExcludedApplications);
        loaded.Update(s => s);
        Assert.DoesNotContain("excludedApplications", File.ReadAllText(SettingsPath));
        Assert.Equal(2, Load().Current.Rules.Count);
    }

    [Fact]
    public void Rules_survive_a_restart_and_are_cleaned()
    {
        Load().Update(s => s with
        {
            Rules =
            [
                Rule(@"C:\Games\StarCraft.exe", RulePolicy.Suspend),
                Rule("starcraft", RulePolicy.Mute),
                Rule(" ", RulePolicy.Mute),
                Rule("vlc", RulePolicy.Duck) with { VolumePercent = 500, Priority = 9999 },
            ],
        });

        var rules = Load().Current.Rules;

        Assert.Equal(["StarCraft", "vlc"], rules.Select(r => r.Application));
        Assert.Equal(RulePolicy.Suspend, rules[0].Policy);
        Assert.Equal((100, 100), (rules[1].VolumePercent, rules[1].Priority));
    }

    [Fact]
    public void Setting_the_excluded_names_never_replaces_or_deletes_a_more_specific_rule()
    {
        var settings = new AppSettings
        {
            Rules =
            [
                Rule("vlc", RulePolicy.Duck),
                Rule("chrome", RulePolicy.Custom) with { Enabled = false },
                Rule("game", RulePolicy.Exclude) with { Priority = 7 },
                Rule("discord", RulePolicy.Exclude) with { Enabled = false },
                Rule("teams", RulePolicy.Exclude) with { Priority = 3 },
                Rule("obs64", RulePolicy.Exclude),
            ],
        };

        var changed = (settings with { ExcludedApplications = ["VLC", "chrome", "game", "steam"] }).Normalize();

        Assert.Equal(
            [
                Rule("vlc", RulePolicy.Duck),
                Rule("chrome", RulePolicy.Custom) with { Enabled = false },
                Rule("game", RulePolicy.Exclude) with { Priority = 7 },
                Rule("discord", RulePolicy.Exclude) with { Enabled = false },
                Rule("teams", RulePolicy.Exclude) with { Priority = 3, Enabled = false },
                Rule("steam", RulePolicy.Exclude),
            ],
            changed.Rules);
    }

    [Fact]
    public void Excluding_a_name_again_enables_its_disabled_exclusion_with_its_priority()
    {
        var settings = new AppSettings { Rules = [Rule("game", RulePolicy.Exclude) with { Enabled = false, Priority = 7 }] };

        var changed = (settings with { ExcludedApplications = ["game"] }).Normalize();

        Assert.Equal([Rule("game", RulePolicy.Exclude) with { Priority = 7 }], changed.Rules);
    }
}
