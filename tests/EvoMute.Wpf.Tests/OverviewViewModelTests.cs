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

    // The label changes under the pointer when a sentence ends; "Restore" pressed a moment late must not mute for good.
    [Fact]
    public void A_click_meant_for_restore_never_mutes()
    {
        using var h = new Harness();
        using var model = Open(h);
        h.Controller.Report(s => s with { State = EvoMuteState.Muted });
        model.Refresh();
        h.Controller.Report(s => s with { State = EvoMuteState.Listening });
        model.Refresh();

        h.Now += 300;
        model.SwitchSoundCommand.Execute(null);
        h.Now += 1000;
        model.SwitchSoundCommand.Execute(null);

        Assert.Equal(["restore", "mute"], h.Controller.Calls);
    }

    [Fact]
    public void The_sound_card_says_what_windows_says()
    {
        using var h = new Harness();
        var outputs = new MeasuredOutputs();
        using var model = new OverviewViewModel(h.Controller, h.Settings, h.Devices, h.Tray, h.Actions, outputs);
        (string, string) After(params (bool Muted, float Volume)[] targets)
        {
            outputs.Targets = targets;
            var asked = outputs.Asked;
            for (var i = 0; i < 200 && outputs.Asked < asked + 2; i++)
            {
                model.Refresh();
                Thread.Sleep(5);
            }

            model.Refresh();
            return (model.SoundState, model.SoundDetail);
        }

        Assert.Equal(("Playing", "Normal volume"), After((false, 0.5f)));
        Assert.Equal(("Muted", Strings.Get("Overview.SoundByYou")), After((true, 0.5f)));
        Assert.Equal(("Playing", "Volume 0%"), After((false, 0)));
        Assert.Equal((Strings.Get("Overview.SoundMissing"), Strings.Get("Overview.SoundChoose")), After());
    }

    [Fact]
    public void Its_own_mute_is_never_blamed_on_somebody_else()
    {
        using var h = new Harness();
        var outputs = new MeasuredOutputs { Targets = [(true, 0.5f)] }; // muted by EvoMute, as Windows reports it
        using var model = new OverviewViewModel(h.Controller, h.Settings, h.Devices, h.Tray, h.Actions, outputs);
        h.Controller.Report(s => s with { State = EvoMuteState.Muted });
        for (var i = 0; i < 25; i++)
        {
            model.Refresh();
            Thread.Sleep(2);
        }

        outputs.Targets = [(false, 0.5f)];
        h.Controller.Report(s => s with { State = EvoMuteState.Listening });
        model.Refresh();

        Assert.Equal(("Playing", "Normal volume"), (model.SoundState, model.SoundDetail));
    }

    private sealed class MeasuredOutputs : IAudioOutputs
    {
        public event Action? SessionCreated { add { } remove { } }

        public volatile (bool Muted, float Volume)[] Targets = [];

        public volatile int Asked;

        public IReadOnlyList<IAudioEndpoint> OpenTargets(string configuredId)
        {
            Interlocked.Increment(ref Asked);
            return [.. Targets.Select(t => new Endpoint { Muted = t.Muted, Volume = t.Volume })];
        }

        public IAudioEndpoint? OpenEndpoint(string id) => null;

        public IReadOnlyList<IAudioSession> OpenSessions(string endpointId) => [];

        private sealed class Endpoint : IAudioEndpoint
        {
            public string Id => "out";

            public bool CanFade => true;

            public float Volume { get; set; }

            public bool Muted { get; set; }

            public void Dispose()
            {
            }
        }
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
