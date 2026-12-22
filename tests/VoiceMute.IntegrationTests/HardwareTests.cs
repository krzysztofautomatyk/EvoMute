using Microsoft.Extensions.Logging.Abstractions;
using VoiceMute.Audio.Windows;
using VoiceMute.Core;

namespace VoiceMute.IntegrationTests;

/// <summary>
/// Uses the real default output and mutes it for a moment. Excluded in CI with
/// <c>--filter-not-trait "Category=Hardware"</c>, because hosted runners have no audio device.
/// </summary>
[Trait("Category", "Hardware")]
public sealed class HardwareTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("voicemute").FullName;
    private readonly AudioSessionManager _outputs = new();

    public void Dispose()
    {
        _outputs.Dispose();
        Directory.Delete(_directory, true);
    }

    private VolumeController Create() => new(
        _outputs,
        new RecoveryJournal(Path.Combine(_directory, "recovery.json"), NullLogger<RecoveryJournal>.Instance),
        NullLogger<VolumeController>.Instance);

    private IAudioEndpoint DefaultOutput()
    {
        var targets = _outputs.OpenTargets(AppSettings.DefaultDevice);
        Assert.SkipWhen(targets.Count == 0, "No audio output is present");
        Assert.SkipWhen(targets[0].Muted, "The default output is muted by the user");
        return targets[0];
    }

    [Theory]
    [InlineData(MuteMode.CompleteSilence)]
    [InlineData(MuteMode.AudioDucking)]
    [InlineData(MuteMode.ApplicationMuting)]
    public void Every_mode_returns_to_the_previous_state(MuteMode mode)
    {
        using var output = DefaultOutput();
        var volume = output.Volume;
        var sessions = SessionStates(output.Id);
        Assert.SkipWhen(mode == MuteMode.ApplicationMuting && !sessions.ContainsValue(false), "No application has an unmuted session");
        Assert.SkipWhen(mode == MuteMode.AudioDucking && volume < 0.15f, "The volume is already low");
        var controller = Create();
        controller.Mute(new MuteOptions(AppSettings.DefaultDevice, mode, 10, []));
        try
        {
            Assert.Equal(mode == MuteMode.CompleteSilence, output.Muted);
            if (mode == MuteMode.AudioDucking)
            {
                Assert.InRange(output.Volume, 0, 0.14f);
            }

            if (mode == MuteMode.ApplicationMuting)
            {
                Assert.All(SessionStates(output.Id), s => Assert.True(s.Value));
            }
        }
        finally
        {
            controller.BeginRestore(150);
            while (!controller.StepRestore())
            {
                Thread.Sleep(10);
            }
        }

        Assert.False(output.Muted);
        Assert.Equal(volume, output.Volume, 0.011f);
        Assert.Equal(sessions, SessionStates(output.Id));
        Assert.False(controller.HasPending);
    }

    [Fact]
    public void A_second_controller_recovers_the_real_endpoint()
    {
        using var output = DefaultOutput();
        Create().Mute(new MuteOptions(AppSettings.DefaultDevice, MuteMode.CompleteSilence, 0, []));
        Assert.True(output.Muted);
        Create().Recover();
        Assert.False(output.Muted);
    }

    [Fact]
    public void Devices_can_be_listed_and_resolved()
    {
        using var devices = new AudioDeviceManager();
        Assert.All(devices.GetMicrophones(), m => Assert.Equal(m.Id, devices.ResolveMicrophone(m.Id)?.Id));
        Assert.All(devices.GetOutputs(), o => Assert.NotEmpty(o.Name));
        Assert.Null(devices.ResolveMicrophone("{0.0.1.00000000}.{00000000-0000-0000-0000-000000000000}"));
    }

    [Fact]
    public void An_idle_stereo_headset_is_in_music_mode()
    {
        using var devices = new AudioDeviceManager();
        Assert.SkipUnless(devices.GetOutputs().Any(o => o.IsBluetooth), "No Bluetooth output");
        Assert.SkipWhen(devices.GetMicrophoneUsers().Count > 0, "A microphone is in use");
        Assert.Equal(HeadsetProfile.Music, devices.GetHeadsetProfile());
    }

    private Dictionary<string, bool> SessionStates(string endpointId)
    {
        var result = new Dictionary<string, bool>();
        foreach (var session in _outputs.OpenSessions(endpointId))
        {
            result[session.InstanceId] = session.Muted;
            session.Dispose();
        }

        return result;
    }
}
