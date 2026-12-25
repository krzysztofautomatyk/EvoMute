using EvoMute.App;
using EvoMute.Core;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Tests;

/// <summary>The words of every state. The window must never say "active" or "playing" when the engine says otherwise.</summary>
public sealed class HeroTests
{
    private static Hero Of(Func<CoordinatorStatus, CoordinatorStatus> change, AppSettings? settings = null)
    {
        Strings.Use("en");
        return Hero.Of(change(new FakeController().Status), settings ?? new AppSettings());
    }

    [Theory]
    [InlineData(EvoMuteState.Listening, HeroTone.Active, "Hero.Active", "Hero.WaitDictation", HeroAction.Test)]
    [InlineData(EvoMuteState.SpeechDetected, HeroTone.Active, "Hero.Active", "SpeechYes", HeroAction.Test)]
    [InlineData(EvoMuteState.Standby, HeroTone.Active, "Hero.Active", "Hero.Standby", HeroAction.Test)]
    [InlineData(EvoMuteState.Muted, HeroTone.Muted, "Hero.Muted", "SpeechYes", HeroAction.Test)]
    [InlineData(EvoMuteState.ReleasePending, HeroTone.Muted, "Hero.Muted", "State.ReleasePending", HeroAction.Test)]
    [InlineData(EvoMuteState.Restoring, HeroTone.Restoring, "State.Restoring", "Hero.Restoring", HeroAction.Test)]
    [InlineData(EvoMuteState.DeviceUnavailable, HeroTone.Error, "State.DeviceUnavailable", "Hero.ChooseMicrophone", HeroAction.ChooseMicrophone)]
    public void Every_state_of_the_engine_has_its_words(EvoMuteState state, HeroTone tone, string title, string text, HeroAction action) =>
        Assert.Equal(
            new Hero(tone, Strings.Get(title), Strings.Get(text), action),
            Of(s => s with { State = state }));

    [Fact]
    public void Off_and_paused_are_not_the_same()
    {
        Assert.Equal(HeroTone.Off, Of(s => s with { State = EvoMuteState.Disabled }, new AppSettings { Enabled = false }).Tone);
        Assert.Equal(HeroTone.Paused, Of(s => s with { State = EvoMuteState.Disabled, Paused = true }).Tone);
        Assert.Contains("StarCraft", Of(s => s with { State = EvoMuteState.Disabled, SuspendedBy = "StarCraft" }).Text);
    }

    [Theory]
    [InlineData(MuteReason.Manual)]
    [InlineData(MuteReason.HeadsetCallMode)]
    public void A_mute_that_does_not_end_by_itself_offers_the_way_back(MuteReason reason) =>
        Assert.Equal(HeroAction.Restore, Of(s => s with { State = EvoMuteState.Muted, Reason = reason }).Action);

    [Theory]
    [InlineData(EvoMuteState.Listening)]
    [InlineData(EvoMuteState.Standby)]
    [InlineData(EvoMuteState.Disabled)]
    public void Sound_that_could_not_be_given_back_is_never_hidden(EvoMuteState state)
    {
        var hero = Of(s => s with { State = state, RestorePending = true });

        Assert.Equal((HeroTone.Restoring, HeroAction.Restore), (hero.Tone, hero.Action));
    }

    [Fact]
    public void A_muted_output_is_said_to_be_muted_also_when_the_automation_is_off()
    {
        var hero = Of(s => s with { State = EvoMuteState.Muted, Reason = MuteReason.Manual }, new AppSettings { Enabled = false });

        Assert.Equal(HeroTone.Muted, hero.Tone);
    }

    [Theory]
    [InlineData(StatusProblem.MicrophoneAccessDenied, EvoMuteState.DeviceUnavailable, HeroTone.Error, HeroAction.MicrophonePrivacy)]
    [InlineData(StatusProblem.MicrophoneFailed, EvoMuteState.DeviceUnavailable, HeroTone.Error, HeroAction.ChooseMicrophone)]
    [InlineData(StatusProblem.InternalError, EvoMuteState.Error, HeroTone.Error, HeroAction.Diagnostics)]
    [InlineData(StatusProblem.NoOutput, EvoMuteState.Muted, HeroTone.Warning, HeroAction.ChooseOutput)] // as the engine reports it
    [InlineData(StatusProblem.NoOutput, EvoMuteState.Restoring, HeroTone.Warning, HeroAction.ChooseOutput)]
    [InlineData(StatusProblem.SpeakerLoop, EvoMuteState.Standby, HeroTone.Warning, HeroAction.Test)]
    public void A_problem_says_what_it_is_and_what_helps(StatusProblem problem, EvoMuteState state, HeroTone tone, HeroAction action)
    {
        var hero = Of(s => s with { State = state, Problem = problem });

        Assert.Equal((tone, Strings.Get("Problem." + problem), action), (hero.Tone, hero.Text, hero.Action));
    }

    [Fact]
    public void A_closed_application_does_not_hide_that_the_automation_works()
    {
        var hero = Of(s => s with { RestorePending = true, WaitsForApplication = true });

        Assert.Equal((HeroTone.Active, HeroAction.Test), (hero.Tone, hero.Action));
    }

    [Fact]
    public void The_headset_mode_without_a_microphone_says_what_is_missing()
    {
        var hero = Hero.Of(new FakeController().Status with { State = EvoMuteState.Standby }, new AppSettings { Trigger = MuteTrigger.HeadsetCallMode }, hasMicrophone: false);

        Assert.Equal((Strings.Get("Hero.NoHeadset"), HeroAction.ConnectHeadset), (hero.Text, hero.Action));
    }

    [Fact]
    public void Waiting_names_what_it_waits_for()
    {
        Assert.Equal(Strings.Get("Hero.WaitSpeech"), Of(s => s, new AppSettings { OnlyWhenMicrophoneInUse = false }).Text);
        Assert.Equal(Strings.Get("Hero.WaitHeadset"),
            Of(s => s with { State = EvoMuteState.Standby }, new AppSettings { Trigger = MuteTrigger.HeadsetCallMode }).Text);
        Assert.Equal(Strings.Get("Hero.InCall"), Of(s => s with { State = EvoMuteState.Standby, InCall = true }).Text);
    }

    [Fact]
    public void No_combination_of_the_status_is_without_words()
    {
        foreach (var state in Enum.GetValues<EvoMuteState>())
            foreach (var reason in Enum.GetValues<MuteReason>())
                foreach (var problem in Enum.GetValues<StatusProblem>())
                    foreach (var mode in Enum.GetValues<MuteMode>())
                        foreach (var bits in Enumerable.Range(0, 16))
                        {
                            var hero = Of(
                                s => s with
                                {
                                    State = state,
                                    Reason = reason,
                                    Problem = problem,
                                    Mode = mode,
                                    InCall = (bits & 1) != 0,
                                    Paused = (bits & 2) != 0,
                                    RestorePending = (bits & 4) != 0,
                                },
                                new AppSettings { Enabled = (bits & 8) == 0 });

                            Assert.NotEqual("", hero.Title);
                            Assert.True(hero.Text.Length > 0 || state == EvoMuteState.Error, $"{state} {problem}");
                        }
    }

    [Theory]
    [InlineData(OperatingMode.Dictation, MuteTrigger.Speech, true)]
    [InlineData(OperatingMode.Always, MuteTrigger.Speech, false)]
    public void An_operating_mode_is_the_trigger_and_when_to_listen(OperatingMode mode, MuteTrigger trigger, bool inUse)
    {
        var settings = OperatingModes.With(new AppSettings { Trigger = MuteTrigger.HeadsetCallMode }, mode);

        Assert.Equal((trigger, inUse, mode), (settings.Trigger, settings.OnlyWhenMicrophoneInUse, OperatingModes.Of(settings)));
    }

    [Fact]
    public void The_headset_mode_keeps_when_to_listen_for_the_way_back()
    {
        var settings = OperatingModes.With(new AppSettings { OnlyWhenMicrophoneInUse = false }, OperatingMode.Headset);

        Assert.Equal((OperatingMode.Headset, false), (OperatingModes.Of(settings), settings.OnlyWhenMicrophoneInUse));
    }

    [Fact]
    public void The_overview_opens_the_filtered_rules_and_the_device_page()
    {
        using var h = new Harness(new AppSettings
        {
            Rules = [new() { Application = "obs", Policy = RulePolicy.Exclude }, new() { Application = "vlc", Policy = RulePolicy.Duck }],
        });
        using var model = h.OpenMain();

        model.Overview.ShowProtectedCommand.Execute(null);
        Assert.Equal((Section.Applications, "obs"), (model.Section, Assert.Single(model.Applications.Rows).Name));
        model.Overview.ShowRulesCommand.Execute(null);
        Assert.Equal(2, model.Applications.Rows.Count);

        h.Controller.Report(s => s with { State = EvoMuteState.DeviceUnavailable });
        model.Overview.Refresh();
        model.Overview.ActCommand.Execute(null);
        Assert.Equal(Section.Devices, model.Section);
    }

    [Fact]
    public void Pages_inside_settings_keep_it_selected_and_lead_back()
    {
        using var h = new Harness();
        using var model = h.OpenMain();
        foreach (var section in new[] { Section.Shortcuts, Section.Diagnostics, Section.Updates, Section.About })
        {
            model.OpenCommand.Execute(section);
            Assert.Equal(((int)Section.Settings, true), (model.SelectedIndex, model.IsSubPage));
            model.SelectedIndex = (int)Section.Settings; // what the list writes back
            Assert.Equal(section, model.Section);
            model.BackCommand.Execute(null);
            Assert.Equal(Section.Settings, model.Section);
        }
    }
}
