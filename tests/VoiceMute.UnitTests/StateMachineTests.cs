using VoiceMute.Core;

namespace VoiceMute.UnitTests;

public class StateMachineTests
{
    private const double Frame = 32;
    private readonly VoiceMuteStateMachine _machine = new() { ActivationMs = 80, ReleaseMs = 320 };

    public StateMachineTests()
    {
        _machine.Enable();
        _machine.DeviceReady();
    }

    private List<MuteCommand> Feed(bool voiced, int frames) =>
        [.. Enumerable.Range(0, frames).Select(_ => _machine.ProcessFrame(voiced, Frame)).Where(c => c != MuteCommand.None)];

    [Fact]
    public void Starts_disabled_and_ignores_audio()
    {
        var machine = new VoiceMuteStateMachine();
        Assert.Equal(MuteCommand.None, machine.ProcessFrame(true, 1000));
        Assert.Equal(VoiceMuteState.Disabled, machine.State);
    }

    [Fact]
    public void Enabled_without_microphone_reports_device_unavailable()
    {
        var machine = new VoiceMuteStateMachine();
        machine.Enable();
        Assert.Equal(VoiceMuteState.DeviceUnavailable, machine.State);
        machine.DeviceReady();
        Assert.Equal(VoiceMuteState.Listening, machine.State);
    }

    [Fact]
    public void Speech_mutes_once_after_activation_time()
    {
        Assert.Empty(Feed(true, 2));
        Assert.Equal(VoiceMuteState.SpeechDetected, _machine.State);
        Assert.Equal([MuteCommand.Mute], Feed(true, 20));
        Assert.Equal(VoiceMuteState.Muted, _machine.State);
    }

    [Fact]
    public void Short_noise_does_not_mute()
    {
        for (var i = 0; i < 10; i++)
        {
            Assert.Empty(Feed(true, 2));
            Assert.Empty(Feed(false, 1));
        }

        Assert.Equal(VoiceMuteState.Listening, _machine.State);
    }

    [Fact]
    public void Pauses_between_words_keep_the_mute()
    {
        Feed(true, 3);
        for (var i = 0; i < 5; i++)
        {
            Assert.Empty(Feed(false, 9));
            Assert.Equal(VoiceMuteState.ReleasePending, _machine.State);
            Assert.Empty(Feed(true, 1));
            Assert.Equal(VoiceMuteState.Muted, _machine.State);
        }
    }

    [Fact]
    public void Silence_restores_once_and_returns_to_listening()
    {
        Feed(true, 3);
        Assert.Equal([MuteCommand.BeginRestore], Feed(false, 30));
        Assert.Equal(VoiceMuteState.Restoring, _machine.State);
        _machine.RestoreCompleted();
        Assert.Equal(VoiceMuteState.Listening, _machine.State);
    }

    [Theory]
    [InlineData(3, 13)] // about 0.1 s of sound: back after 0.4 s
    [InlineData(12, 38)] // a real utterance: the full 1.2 s
    public void Brief_sounds_are_released_sooner(int voicedFrames, int silentFrames)
    {
        _machine.ReleaseMs = 1200;
        Feed(true, voicedFrames);
        Assert.Empty(Feed(false, silentFrames - 1));
        Assert.Equal([MuteCommand.BeginRestore], Feed(false, 1));
    }

    [Fact]
    public void Speech_during_restoring_mutes_immediately()
    {
        Feed(true, 3);
        Feed(false, 10);
        Assert.Equal(MuteCommand.Mute, _machine.ProcessFrame(true, Frame));
        Assert.Equal(VoiceMuteState.Muted, _machine.State);
        Assert.Equal(MuteCommand.None, _machine.RestoreCompleted());
        Assert.Equal(VoiceMuteState.Muted, _machine.State);
    }

    [Theory]
    [InlineData("disable", VoiceMuteState.Disabled)]
    [InlineData("lost", VoiceMuteState.DeviceUnavailable)]
    [InlineData("fault", VoiceMuteState.Error)]
    public void Interruption_while_muted_restores_at_once(string cause, VoiceMuteState expected)
    {
        Feed(true, 3);
        var command = cause switch
        {
            "disable" => _machine.Disable(),
            "lost" => _machine.DeviceLost(),
            _ => _machine.Fault(),
        };
        Assert.Equal(MuteCommand.RestoreNow, command);
        Assert.Equal(expected, _machine.State);
    }

    [Fact]
    public void Manual_mute_ignores_silence_speech_and_microphone_loss()
    {
        Assert.Equal(MuteCommand.Mute, _machine.Hold(MuteReason.Manual));
        Assert.Empty(Feed(false, 100));
        Assert.Empty(Feed(true, 100));
        Assert.Equal(MuteCommand.None, _machine.DeviceLost());
        Assert.Equal(VoiceMuteState.Muted, _machine.State);
        Assert.Equal(MuteCommand.BeginRestore, _machine.Release());
        _machine.RestoreCompleted();
        Assert.Equal(VoiceMuteState.DeviceUnavailable, _machine.State);
    }

    [Fact]
    public void Manual_restore_during_speech_waits_for_silence_before_muting_again()
    {
        Feed(true, 3);
        Assert.Equal(MuteCommand.BeginRestore, _machine.Release());
        _machine.RestoreCompleted();
        Assert.Empty(Feed(true, 50));
        Assert.Empty(Feed(false, 9));
        Assert.Empty(Feed(true, 50)); // a gap between words is not the end of the sentence
        Assert.Empty(Feed(false, 10));
        Assert.Equal([MuteCommand.Mute], Feed(true, 3));
    }

    [Fact]
    public void A_call_that_ends_does_not_end_a_manual_mute()
    {
        _machine.Hold(MuteReason.HeadsetCallMode);
        Assert.Equal(MuteCommand.None, _machine.Hold(MuteReason.Manual));
        Assert.Equal(MuteCommand.None, _machine.ReleaseHold(MuteReason.HeadsetCallMode));
        Assert.Equal(MuteReason.Manual, _machine.Reason);
        Assert.Equal(MuteCommand.BeginRestore, _machine.ReleaseHold(MuteReason.Manual));
    }

    [Fact]
    public void A_test_mute_that_ends_does_not_end_call_mode()
    {
        _machine.Hold(MuteReason.HeadsetCallMode);
        _machine.Hold(MuteReason.Manual);
        Assert.Equal(MuteCommand.None, _machine.ReleaseHold(MuteReason.Manual));
        Assert.Equal(VoiceMuteState.Muted, _machine.State);
        Assert.Equal(MuteReason.HeadsetCallMode, _machine.Reason);
    }

    [Fact]
    public void Manual_mute_works_while_disabled()
    {
        _machine.Disable();
        Assert.Equal(MuteCommand.Mute, _machine.Hold(MuteReason.Manual));
        _machine.Release();
        _machine.RestoreCompleted();
        Assert.Equal(VoiceMuteState.Disabled, _machine.State);
    }

    [Theory]
    [InlineData(0.36f, false, true)]
    [InlineData(0.34f, false, false)]
    [InlineData(0.25f, true, true)]
    [InlineData(0.15f, true, false)]
    public void Gate_uses_hysteresis(float probability, bool wasVoiced, bool expected) =>
        Assert.Equal(expected, SpeechGate.IsVoiced(probability, 0.65, wasVoiced));

    [Fact]
    public void Faint_noise_measured_on_a_real_headset_does_not_mute()
    {
        // Probabilities recorded in a silent room at -48 dB; version 1.0.0 muted on them.
        var voiced = false;
        foreach (var p in (float[])[0.02f, 0.48f, 0.36f, 0.23f, 0.05f])
        {
            voiced = SpeechGate.IsVoiced(p, new AppSettings().VoiceSensitivity, voiced);
            Assert.Equal(MuteCommand.None, _machine.ProcessFrame(voiced, Frame, SpeechGate.Evidence(p, new AppSettings().VoiceSensitivity)));
        }
    }

    [Fact]
    public void Uncertain_speech_needs_twice_the_time()
    {
        Assert.Equal(1, SpeechGate.Evidence(0.9f, 0.5));
        Assert.Equal(0.5, SpeechGate.Evidence(0.6f, 0.5));
    }

    [Fact]
    public void Standby_ignores_audio_until_the_microphone_is_opened()
    {
        Feed(true, 3);
        Assert.Equal(MuteCommand.RestoreNow, _machine.EnterStandby());
        Assert.Equal(VoiceMuteState.Standby, _machine.State);
        Assert.Empty(Feed(true, 10));
        _machine.LeaveStandby();
        _machine.DeviceReady();
        Assert.Equal(VoiceMuteState.Listening, _machine.State);
    }
}
