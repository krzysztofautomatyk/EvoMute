using EvoMute.App;
using EvoMute.Core;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Tests;

public sealed class OverviewViewModelTests
{
    private static OverviewViewModel Open(Harness h) => h.OpenOverview();

    [Fact]
    public void Still_meters_are_explained()
    {
        using var h = new Harness(new AppSettings { Trigger = MuteTrigger.HeadsetCallMode });
        using var model = Open(h);

        model.Refresh();

        Assert.False(model.Listening);
        Assert.Equal(Strings.Get("NotListening.Headset"), model.MicrophoneNote);
    }

    [Fact]
    public void Devices_profile_and_rules_are_summed_up()
    {
        using var h = new Harness(new AppSettings
        {
            Rules =
            [
                new() { Application = "game", Policy = RulePolicy.Suspend },
                new() { Application = "obs", Policy = RulePolicy.Exclude },
                new() { Application = "chrome", Policy = RulePolicy.Duck },
                new() { Application = "vlc", Policy = RulePolicy.Exclude, Enabled = false },
            ],
        });

        using var model = Open(h);

        Assert.Equal(("USB microphone", "Headphones", 3, 2), (model.Microphone, model.Output, model.ManagedCount, model.ProtectedCount));
    }

    [Fact]
    public void It_follows_the_status()
    {
        using var h = new Harness();
        using var model = Open(h);
        Assert.Equal((false, "0"), (model.IsSpeech, model.MutedText));

        h.Controller.Report(s => s with { IsSpeech = true, SpeechProbability = 0.87f, Level = 1, MutedApplications = 2, RestorePending = true });
        model.Refresh();

        Assert.Equal((true, "2", 1.0, 0.87), (model.IsSpeech, model.MutedText, model.Level, Math.Round(model.Probability, 2)));
        Assert.Equal(Strings.Get("Recovery.Pending"), model.RecoveryText);

        h.Controller.Report(s => s with { State = EvoMuteState.Muted, MutedApplications = 0, RestorePending = false });
        model.Refresh();
        Assert.Equal((Strings.Get("Overview.WholeOutput"), Strings.Get("Recovery.Muting")), (model.MutedText, model.RecoveryText));
    }

    [Fact]
    public void The_quick_actions_act()
    {
        using var h = new Harness();
        using var model = Open(h);

        model.SwitchSoundCommand.Execute(null);
        h.Controller.Report(s => s with { State = EvoMuteState.Muted });
        model.Refresh();
        model.SwitchSoundCommand.Execute(null); // the same button, now the way back
        model.TestMuteCommand.Execute(null);
        model.TogglePauseCommand.Execute(null);

        Assert.Equal(["mute", "restore", "test 2", "suspend User"], h.Controller.Calls);
    }
}
