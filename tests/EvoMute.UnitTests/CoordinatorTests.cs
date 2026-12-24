using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.UnitTests;

public sealed class CoordinatorTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("evomute").FullName;
    private readonly FakeOutputs _outputs = new();
    private readonly FakeEndpoint _headphones;
    private readonly FakeCapture _capture = new();
    private readonly FakeDevices _devices = new();
    private readonly SettingsService _settings;
    private readonly ApplicationCoordinator _coordinator;
    private readonly FakeRunning _running = new();
    private readonly FakeMedia _media = new();

    public CoordinatorTests()
    {
        _headphones = _outputs.Add("headphones", 0.5f);
        _settings = new SettingsService(Path.Combine(_directory, "settings.json"), NullLogger<SettingsService>.Instance);
        _settings.Update(s => s with { SpeechReleaseMs = 320, RestoreFadeMs = 0 });
        var journal = new RecoveryJournal(Path.Combine(_directory, "recovery.json"), NullLogger<RecoveryJournal>.Instance);
        _coordinator = new ApplicationCoordinator(
            _capture, _devices, _outputs, new FakeDetector(),
            new VolumeController(_outputs, journal, NullLogger<VolumeController>.Instance),
            _settings, NullLogger<ApplicationCoordinator>.Instance, _running, _media)
        {
            SuspendCheckInterval = TimeSpan.FromMilliseconds(50),
            CallModeTimeout = TimeSpan.FromSeconds(2.5),
            LongMuteTime = TimeSpan.FromSeconds(4),
        };
        _coordinator.Start();
        WaitFor(EvoMuteState.Listening);
    }

    public void Dispose()
    {
        _coordinator.Dispose();
        Directory.Delete(_directory, true);
    }

    private void Speak(int frames) => _capture.Send(1, frames);

    private void Pause(int frames) => _capture.Send(0, frames);

    private static void WaitUntil(Func<bool> condition, string what) =>
        Assert.True(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(10)), "Timed out waiting for " + what);

    private void WaitFor(EvoMuteState state) =>
        WaitUntil(() => _coordinator.Status.State == state, $"{state}, was {_coordinator.Status.State}");

    [Fact]
    public void Speech_mutes_and_silence_restores()
    {
        Speak(5);
        WaitFor(EvoMuteState.Muted);
        Assert.True(_headphones.Muted);
        Pause(12);
        WaitFor(EvoMuteState.Listening);
        Assert.False(_headphones.Muted);
        Assert.Equal(0.5f, _headphones.Volume);
    }

    [Fact]
    public void Players_are_paused_and_resumed_only_when_asked_for()
    {
        Speak(5);
        WaitFor(EvoMuteState.Muted);
        Pause(12);
        WaitFor(EvoMuteState.Listening);
        Assert.Equal(0, _media.Pauses);

        _settings.Update(s => s with
        {
            PauseMedia = true,
            Rules = [new ApplicationRule { Application = "game", Policy = RulePolicy.Exclude }],
        });
        Speak(5);
        WaitFor(EvoMuteState.Muted);
        WaitUntil(() => _media.Pauses == 1, "the pause");
        Assert.True(_media.Include!("Spotify"));
        Assert.False(_media.Include!("game"));
        var resumes = _media.Resumes;
        Pause(12);
        WaitFor(EvoMuteState.Listening);
        Assert.True(_media.Resumes > resumes);
    }

    [Theory]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")]
    [InlineData("MSEdge", "MSEdge")]
    public void A_player_is_named_the_way_rules_name_it(string id, string name) =>
        Assert.Equal(name, MediaApplications.Name(id));

    private void SuspendFor(string application) =>
        _settings.Update(s => s with { Rules = [new ApplicationRule { Application = application, Policy = RulePolicy.Suspend }] });

    [Fact]
    public async Task An_update_starts_only_with_audio_restored_and_nothing_in_the_journal()
    {
        Speak(5);
        WaitFor(EvoMuteState.Muted);

        Assert.True(await _coordinator.PrepareForUpdateAsync());

        Assert.False(_headphones.Muted);
        Speak(5);
        Thread.Sleep(200);
        Assert.False(_headphones.Muted);

        _coordinator.Resume(SuspendReason.Update);
        WaitFor(EvoMuteState.Listening);
        Speak(5);
        WaitFor(EvoMuteState.Muted);
        _headphones.Connected = false;

        Assert.False(await _coordinator.PrepareForUpdateAsync()); // the muted output is gone: nothing may be installed
    }

    [Fact]
    public async Task A_closed_application_does_not_block_an_update_and_stays_in_the_journal()
    {
        _settings.Update(s => s with { MuteMode = MuteMode.ApplicationMuting });
        var player = _headphones.AddSession("player");
        Speak(5);
        WaitFor(EvoMuteState.Muted);
        Assert.True(player.Muted);
        _headphones.Sessions.Clear(); // closed while muted: only its next start can undo that

        Assert.True(await _coordinator.PrepareForUpdateAsync());

        _headphones.Sessions.Add(player);
        _coordinator.RestoreAudio();
        WaitUntil(() => !player.Muted, "the returned application to be unmuted");
    }

    [Fact]
    public void A_suspending_application_restores_audio_and_stops_everything_until_it_ends()
    {
        SuspendFor("game");
        Speak(5);
        WaitFor(EvoMuteState.Muted);

        _running.Names = ["game"];

        WaitUntil(() => _coordinator.Status is { State: EvoMuteState.Disabled, SuspendedBy: "game" }, "suspension");
        WaitUntil(() => _capture.OpenDevice == "", "the microphone to close");
        Assert.False(_headphones.Muted);
        Speak(5);
        Thread.Sleep(200);
        Assert.False(_headphones.Muted);

        _running.Names = [];
        WaitFor(EvoMuteState.Listening);
        Assert.Null(_coordinator.Status.SuspendedBy);
        Speak(5);
        WaitFor(EvoMuteState.Muted);
    }

    [Fact]
    public void A_new_suspend_rule_applies_to_a_running_application_and_its_removal_ends_it()
    {
        _running.Names = ["game"];
        SuspendFor("ga*");
        WaitFor(EvoMuteState.Disabled);

        _settings.Update(s => s with { Rules = [] });

        WaitFor(EvoMuteState.Listening);
    }

    [Fact]
    public void Processes_are_not_listed_without_a_suspend_rule()
    {
        Thread.Sleep(700);
        Assert.Equal(0, _running.Calls);
    }

    [Fact]
    public void Turning_EvoMute_off_wins_over_the_end_of_a_suspension()
    {
        SuspendFor("game");
        _running.Names = ["game"];
        WaitUntil(() => _coordinator.Status.SuspendedBy == "game", "suspension");

        _settings.Update(s => s with { Enabled = false });
        _running.Names = [];
        WaitUntil(() => _coordinator.Status.SuspendedBy is null, "the game to be gone");
        Thread.Sleep(200);

        Assert.Equal(EvoMuteState.Disabled, _coordinator.Status.State);
    }

    [Fact]
    public void A_suspension_outlasts_a_sleep()
    {
        SuspendFor("game");
        _running.Names = ["game"];
        WaitUntil(() => _coordinator.Status.SuspendedBy == "game", "suspension");

        _coordinator.Suspend(SuspendReason.Sleep);
        _coordinator.Resume(SuspendReason.Sleep);
        Thread.Sleep(200);

        Assert.Equal(EvoMuteState.Disabled, _coordinator.Status.State);
    }

    [Fact]
    public void A_suspending_application_ends_a_manual_mute_and_no_command_mutes_while_it_runs()
    {
        SuspendFor("game");
        _coordinator.MuteNow();
        WaitFor(EvoMuteState.Muted);

        _running.Names = ["game"];

        WaitUntil(() => _coordinator.Status is { State: EvoMuteState.Disabled, SuspendedBy: "game" }, "suspension");
        Assert.False(_headphones.Muted);
        _coordinator.MuteNow();
        _coordinator.TestMute(TimeSpan.FromSeconds(5));
        _settings.Update(s => s with { Enabled = false });
        _coordinator.MuteNow();
        _settings.Update(s => s with { Enabled = true });
        Thread.Sleep(300);
        Assert.False(_headphones.Muted);
        Assert.Equal((EvoMuteState.Disabled, "game"), (_coordinator.Status.State, _coordinator.Status.SuspendedBy));
    }

    [Fact]
    public void A_running_program_asks_for_its_profile_and_for_the_previous_one_when_it_ends()
    {
        var requests = new System.Collections.Concurrent.ConcurrentQueue<string>();
        _coordinator.ProfileRequested += name =>
        {
            requests.Enqueue(name);
            _settings.Update(s => s.SwitchProfile(name));
        };
        _settings.Update(s => s.AssignApplications("Gaming", ["game"]));

        _running.Names = ["game"];
        WaitUntil(() => _settings.Current.ActiveProfile == "Gaming", "the game profile");
        _running.Names = [];

        WaitUntil(() => _settings.Current.ActiveProfile == "Default", "the previous profile");
        Assert.Equal(["Gaming", "Default"], requests.Distinct());
    }

    [Fact]
    public void A_profile_switch_during_a_mute_keeps_what_is_still_to_be_restored()
    {
        var speakers = _outputs.Add("speakers", 0.5f);
        _settings.Update(s => s with { OutputDeviceId = "headphones" });
        _settings.Update(s => s.SwitchProfile("Work") with { OutputDeviceId = "speakers" });
        _settings.Update(s => s.SwitchProfile("Default"));
        _coordinator.MuteNow();
        WaitFor(EvoMuteState.Muted);
        WaitUntil(() => _headphones.Muted, "mute");

        _headphones.Connected = false;
        _settings.Update(s => s.SwitchProfile("Work"));

        WaitUntil(() => speakers.Muted, "the new output");
        Assert.Contains("headphones", File.ReadAllText(Path.Combine(_directory, "recovery.json")));
        _headphones.Connected = true;
        _coordinator.RestoreAudio();
        WaitUntil(() => !_headphones.Muted && !speakers.Muted, "restore");
    }

    [Fact]
    public void A_pause_restores_audio_is_reported_and_holds_until_resumed()
    {
        _coordinator.MuteNow();
        WaitFor(EvoMuteState.Muted);

        _coordinator.Suspend(SuspendReason.User);

        WaitUntil(() => _coordinator.Status is { State: EvoMuteState.Disabled, Paused: true }, "pause");
        Assert.False(_headphones.Muted);
        _coordinator.MuteNow();
        _coordinator.Resume(SuspendReason.Sleep);
        Thread.Sleep(200);
        Assert.False(_headphones.Muted);
        _coordinator.Resume(SuspendReason.User);
        WaitUntil(() => _coordinator.Status is { State: EvoMuteState.Listening, Paused: false }, "resume");
    }

    [Fact]
    public void The_status_counts_the_muted_applications_and_tells_about_a_pending_restore()
    {
        _headphones.AddSession("game");
        _headphones.AddSession("Spotify");
        _settings.Update(s => s with { Rules = [new ApplicationRule { Application = "game", Policy = RulePolicy.Exclude }] });
        _coordinator.MuteNow();
        WaitUntil(() => _coordinator.Status is { MutedApplications: 1, RestorePending: false }, "one muted application");

        _headphones.Connected = false;
        var published = false;
        _coordinator.StateChanged += status => published |= status.RestorePending;
        _coordinator.RestoreAudio();

        WaitUntil(() => _coordinator.Status.RestorePending, "pending restore");
        WaitUntil(() => Volatile.Read(ref published), "the tray being told");
        _headphones.Connected = true;
        WaitUntil(() => _coordinator.Status is { MutedApplications: 0, RestorePending: false }, "restored");
    }

    private sealed class FakeMedia : IMediaPlayback
    {
        private int _pauses;
        private int _resumes;

        public Func<string, bool>? Include { get; private set; }

        public int Pauses => Volatile.Read(ref _pauses);

        public int Resumes => Volatile.Read(ref _resumes);

        public void Pause(Func<string, bool> include)
        {
            Include = include;
            Interlocked.Increment(ref _pauses);
        }

        public void Resume() => Interlocked.Increment(ref _resumes);
    }

    private sealed class FakeRunning : IRunningApplications
    {
        private volatile string[] _names = [];
        private int _calls;

        public string[] Names
        {
            set => _names = value;
        }

        public int Calls => Volatile.Read(ref _calls);

        public IReadOnlyCollection<string> GetNames()
        {
            Interlocked.Increment(ref _calls);
            return _names;
        }
    }

    [Fact]
    public void Exit_while_muted_restores_audio()
    {
        Speak(5);
        WaitFor(EvoMuteState.Muted);
        _coordinator.Dispose();
        Assert.False(_headphones.Muted);
        Assert.Equal("", _capture.OpenDevice);
    }

    [Fact]
    public void Disabling_restores_audio_and_closes_the_microphone()
    {
        Speak(5);
        WaitFor(EvoMuteState.Muted);
        _settings.Update(s => s with { Enabled = false });
        WaitFor(EvoMuteState.Disabled);
        Assert.False(_headphones.Muted);
        Assert.Equal("", _capture.OpenDevice);
    }

    [Fact]
    public void Lost_microphone_restores_audio_and_is_reopened_when_it_returns()
    {
        Speak(5);
        WaitFor(EvoMuteState.Muted);
        _devices.Microphone = null;
        _devices.Raise();
        WaitFor(EvoMuteState.DeviceUnavailable);
        Assert.False(_headphones.Muted);
        Assert.Equal(StatusProblem.NoMicrophone, _coordinator.Status.Problem);

        _devices.Microphone = "other";
        _devices.Raise();
        WaitFor(EvoMuteState.Listening);
        Assert.Equal("other", _capture.OpenDevice);
    }

    [Fact]
    public void Suspend_releases_everything_and_resume_continues()
    {
        Speak(5);
        WaitFor(EvoMuteState.Muted);
        _coordinator.Suspend(SuspendReason.Sleep);
        Assert.False(_headphones.Muted);
        Assert.Equal("", _capture.OpenDevice);
        _coordinator.Resume(SuspendReason.Sleep);
        WaitFor(EvoMuteState.Listening);
        Speak(5);
        WaitFor(EvoMuteState.Muted);
    }

    [Fact]
    public void Access_denied_is_reported_as_such()
    {
        _capture.Error = new AudioDeviceException("denied", accessDenied: true);
        _devices.Microphone = "blocked";
        _devices.Raise();
        WaitUntil(() => _coordinator.Status.Problem == StatusProblem.MicrophoneAccessDenied, "the access problem");
    }

    [Fact]
    public void Failure_of_the_audio_system_restores_and_recovers()
    {
        _headphones.BeforeMute = () =>
        {
            _headphones.BeforeMute = null;
            throw new InvalidOperationException("driver failure");
        };
        Speak(5);
        WaitFor(EvoMuteState.Error);
        Assert.False(_headphones.Muted);
        WaitFor(EvoMuteState.Listening);
    }

    [Fact]
    public void Changing_the_mode_while_muted_switches_cleanly()
    {
        var session = _headphones.AddSession("Spotify");
        _coordinator.MuteNow();
        WaitUntil(() => _headphones.Muted, "the endpoint mute");
        _settings.Update(s => s with { MuteMode = MuteMode.ApplicationMuting });
        WaitUntil(() => session.Muted && !_headphones.Muted, "the session mute");
        _coordinator.RestoreAudio();
        WaitUntil(() => !session.Muted, "the restore");
    }

    [Fact]
    public void Test_mute_ends_by_itself()
    {
        _coordinator.TestMute(TimeSpan.FromMilliseconds(200));
        WaitUntil(() => _headphones.Muted, "the mute");
        WaitUntil(() => !_headphones.Muted, "the restore");
    }

    [Fact]
    public void Refused_restore_is_retried_without_any_event()
    {
        Speak(5);
        WaitFor(EvoMuteState.Muted);
        var refusals = 2;
        _headphones.BeforeMute = () =>
        {
            if (refusals-- > 0)
            {
                throw new System.Runtime.InteropServices.COMException("switching profile");
            }
        };
        Pause(12);
        WaitUntil(() => !_headphones.Muted, "the retried restore");
    }

    [Fact]
    public void Output_failure_does_not_close_the_microphone()
    {
        _headphones.BeforeMute = () => throw new System.Runtime.InteropServices.COMException("switching profile");
        Speak(5);
        WaitFor(EvoMuteState.Muted);
        Assert.Equal("mic", _capture.OpenDevice);
        _headphones.BeforeMute = null;
        WaitUntil(() => _headphones.Muted, "the retried mute");
    }

    [Fact]
    public void Late_failure_of_a_replaced_stream_is_ignored()
    {
        // The worker is blocked, so both messages wait in the queue in this order.
        using var gate = new ManualResetEventSlim();
        _headphones.BeforeMute = () => gate.Wait(TimeSpan.FromSeconds(5));
        Speak(5);
        _devices.Microphone = "laptop";
        _devices.Raise();
        _capture.Fail();
        gate.Set();
        WaitUntil(() => _capture.OpenDevice == "laptop", "the new microphone");
        Thread.Sleep(200);
        Assert.Equal(StatusProblem.None, _coordinator.Status.Problem);
        Assert.Equal("laptop", _capture.OpenDevice);
    }

    [Fact]
    public void Listens_only_while_another_application_records()
    {
        Assert.True(_settings.Current.OnlyWhenMicrophoneInUse);
        _devices.InUse = false;
        WaitFor(EvoMuteState.Standby);
        Assert.Equal("", _capture.OpenDevice);
        _devices.InUse = true;
        WaitFor(EvoMuteState.Listening);
        Assert.Equal("mic", _capture.OpenDevice);
        _devices.InUse = false;
        WaitFor(EvoMuteState.Standby);
        _coordinator.KeepListening = true;
        WaitFor(EvoMuteState.Listening);
        _coordinator.KeepListening = false;
        WaitFor(EvoMuteState.Standby);
        _settings.Update(s => s with { OnlyWhenMicrophoneInUse = false });
        WaitFor(EvoMuteState.Listening);
    }

    private void UseHeadsetTrigger()
    {
        _settings.Update(s => s with { Trigger = MuteTrigger.HeadsetCallMode });
        WaitFor(EvoMuteState.Standby);
    }

    [Fact]
    public void Headset_call_mode_mutes_until_the_microphone_is_released()
    {
        UseHeadsetTrigger();
        Assert.Equal("", _capture.OpenDevice);
        _devices.HeadsetInUse = true;
        WaitFor(EvoMuteState.Muted);
        Assert.True(_headphones.Muted);
        Assert.Equal("", _capture.OpenDevice); // opening it would cause call mode
        Thread.Sleep(700);
        Assert.True(_headphones.Muted);
        _devices.HeadsetInUse = false;
        WaitFor(EvoMuteState.Standby);
        Assert.False(_headphones.Muted);
        Assert.Equal(MuteReason.HeadsetCallMode, Assert.Single(_coordinator.Status.RecentMutes).Reason);
    }

    [Fact]
    public void Audio_returns_only_when_the_headset_is_back_in_music_mode()
    {
        _devices.Profile = HeadsetProfile.Music;
        UseHeadsetTrigger();
        _devices.HeadsetInUse = true;
        WaitFor(EvoMuteState.Muted);
        _devices.Profile = HeadsetProfile.Call;
        Thread.Sleep(300);
        _devices.HeadsetInUse = false;
        Thread.Sleep(1200); // far longer than the release time of 320 ms
        Assert.True(_headphones.Muted);
        _devices.Profile = HeadsetProfile.Music;
        WaitFor(EvoMuteState.Standby);
        Assert.False(_headphones.Muted);
    }

    [Fact]
    public void Dictating_again_before_the_headset_switched_back_keeps_the_mute()
    {
        _devices.Profile = HeadsetProfile.Music;
        UseHeadsetTrigger();
        _devices.HeadsetInUse = true;
        WaitFor(EvoMuteState.Muted);
        _devices.Profile = HeadsetProfile.Call;
        _devices.HeadsetInUse = false;
        Thread.Sleep(1000);
        _devices.HeadsetInUse = true;
        Thread.Sleep(2700); // longer than the timeout, which must count from the last use
        _devices.HeadsetInUse = false;
        Thread.Sleep(1200); // the timeout since the first release is long over
        Assert.True(_headphones.Muted);
        Assert.Single(_coordinator.Status.RecentMutes);
    }

    [Fact]
    public void A_headset_stuck_in_call_mode_does_not_stay_muted_forever()
    {
        UseHeadsetTrigger();
        _devices.Profile = HeadsetProfile.Call;
        WaitFor(EvoMuteState.Muted);
        WaitFor(EvoMuteState.Standby);
        Thread.Sleep(600);
        Assert.False(_headphones.Muted);
        _devices.HeadsetInUse = true;
        WaitFor(EvoMuteState.Muted);
    }

    [Fact]
    public void Restore_audio_during_call_mode_lasts_until_the_next_call()
    {
        UseHeadsetTrigger();
        _devices.HeadsetInUse = true;
        WaitFor(EvoMuteState.Muted);
        _coordinator.RestoreAudio();
        WaitFor(EvoMuteState.Standby);
        Thread.Sleep(700);
        Assert.False(_headphones.Muted);
        _devices.HeadsetInUse = false;
        Thread.Sleep(900);
        _devices.HeadsetInUse = true;
        WaitFor(EvoMuteState.Muted);
    }

    [Fact]
    public void Leaving_the_headset_trigger_restores_and_listens_to_speech_again()
    {
        UseHeadsetTrigger();
        _devices.HeadsetInUse = true;
        WaitFor(EvoMuteState.Muted);
        _settings.Update(s => s with { Trigger = MuteTrigger.Speech });
        WaitFor(EvoMuteState.Listening);
        Assert.False(_headphones.Muted);
        Assert.Equal("mic", _capture.OpenDevice);
    }

    [Fact]
    public void Suspend_during_call_mode_restores_and_resume_mutes_again()
    {
        UseHeadsetTrigger();
        _devices.HeadsetInUse = true;
        WaitFor(EvoMuteState.Muted);
        _coordinator.Suspend(SuspendReason.Sleep);
        Assert.False(_headphones.Muted);
        _coordinator.Resume(SuspendReason.Sleep);
        WaitFor(EvoMuteState.Muted);
    }

    [Fact]
    public void Speech_during_a_call_does_not_mute_the_other_person()
    {
        _devices.CallProgram = "zoom"; // names are compared without case
        WaitFor(EvoMuteState.Standby);
        Assert.True(_coordinator.Status.InCall);
        Assert.Equal("", _capture.OpenDevice);
        Speak(10);
        Thread.Sleep(300);
        Assert.False(_headphones.Muted);
        _devices.CallProgram = null;
        WaitFor(EvoMuteState.Listening);
    }

    [Fact]
    public void A_call_that_starts_while_muted_restores_audio()
    {
        Speak(5);
        WaitFor(EvoMuteState.Muted);
        _devices.CallProgram = "ms-teams";
        WaitFor(EvoMuteState.Standby);
        Assert.False(_headphones.Muted);
    }

    [Fact]
    public void Headset_trigger_ignores_calls_unless_the_user_wants_it()
    {
        UseHeadsetTrigger();
        _devices.Profile = HeadsetProfile.Call;
        _devices.CallProgram = "Discord";
        WaitUntil(() => _coordinator.Status.InCall, "the call");
        WaitUntil(() => !_headphones.Muted, "audio in the call");
        Thread.Sleep(700);
        Assert.False(_headphones.Muted);
        _settings.Update(s => s with { PauseDuringCalls = false });
        WaitFor(EvoMuteState.Muted);
    }

    [Fact]
    public void A_very_long_call_mode_is_reported()
    {
        UseHeadsetTrigger();
        _devices.HeadsetInUse = true;
        WaitFor(EvoMuteState.Muted);
        Assert.Equal(StatusProblem.None, _coordinator.Status.Problem);
        WaitUntil(() => _coordinator.Status.Problem == StatusProblem.LongMute, "the message");
        _coordinator.RestoreAudio();
        WaitUntil(() => _coordinator.Status.Problem == StatusProblem.None, "the end of the message");
    }

    [Fact]
    public void Waking_up_does_not_end_another_reason_to_be_suspended()
    {
        _coordinator.Suspend(SuspendReason.SwitchedAway);
        _coordinator.Suspend(SuspendReason.Sleep);
        _coordinator.Resume(SuspendReason.Sleep);
        Thread.Sleep(300);
        Assert.Equal("", _capture.OpenDevice);
        _coordinator.Resume(SuspendReason.SwitchedAway);
        WaitFor(EvoMuteState.Listening);
    }

    [Fact]
    public void Every_mute_is_explained()
    {
        Speak(5);
        WaitFor(EvoMuteState.Muted);
        Pause(12);
        WaitFor(EvoMuteState.Listening);
        var mute = Assert.Single(_coordinator.Status.RecentMutes);
        Assert.Equal(MuteReason.Speech, mute.Reason);
        Assert.Equal(1, mute.Probability);
        Assert.Equal("mic", mute.Microphone);
        Assert.NotNull(mute.Duration);
    }

    [Fact]
    public void Concurrent_commands_end_in_a_consistent_state()
    {
        Parallel.For(0, 200, i =>
        {
            switch (i % 5)
            {
                case 0: Speak(4); break;
                case 1: Pause(4); break;
                case 2: _coordinator.MuteNow(); break;
                case 3: _coordinator.RestoreAudio(); break;
                default: _devices.Raise(); break;
            }
        });
        _coordinator.Dispose();
        Assert.False(_headphones.Muted);
        Assert.Equal(0.5f, _headphones.Volume);
    }

    private sealed class FakeCapture : IAudioCapture
    {
        public event Action<float[]>? SamplesAvailable;

        public event Action<Exception>? Failed;

        public void Fail() => Failed?.Invoke(new InvalidOperationException("stream ended"));

        public Exception? Error { get; set; }

        public string OpenDevice { get; private set; } = "";

        public void Start(string deviceId)
        {
            if (Error is not null)
            {
                throw Error;
            }

            OpenDevice = deviceId;
        }

        public void Stop() => OpenDevice = "";

        public void Dispose()
        {
        }

        public void Send(float value, int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                var samples = new float[AudioFormat.FrameSamples];
                Array.Fill(samples, value);
                SamplesAvailable?.Invoke(samples);
            }
        }
    }

    private sealed class FakeDetector : IVoiceActivityDetector
    {
        public float Process(ReadOnlySpan<float> frame) => frame[0];

        public void Reset()
        {
        }

        public void Dispose()
        {
        }
    }

    internal sealed class FakeDevices : IAudioDeviceManager
    {
        public event Action? DevicesChanged;

        public string? Microphone { get; set; } = "mic";

        public volatile bool InUse = true;

        public volatile bool HeadsetInUse;

        public volatile HeadsetProfile Profile;

        public HeadsetProfile GetHeadsetProfile() => Profile;

        public volatile string? CallProgram;

        public IReadOnlyCollection<MicrophoneUser> GetMicrophoneUsers()
        {
            var users = new List<MicrophoneUser>();
            if (InUse)
            {
                users.Add(new MicrophoneUser("dictation", false));
            }

            if (HeadsetInUse)
            {
                users.Add(new MicrophoneUser("dictation", true));
            }

            if (CallProgram is { } call)
            {
                users.Add(new MicrophoneUser(call, true));
            }

            return users;
        }

        public void Raise() => DevicesChanged?.Invoke();

        public IReadOnlyList<AudioDeviceInfo> GetMicrophones() => [];

        public IReadOnlyList<AudioDeviceInfo> GetOutputs() => [];

        public AudioDeviceInfo? ResolveMicrophone(string configuredId) =>
            Microphone is { } id ? new AudioDeviceInfo(id, id, false, true) : null;
    }
}

public sealed partial class SettingsAndUiTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("evomute").FullName;

    private string SettingsPath => Path.Combine(_directory, "settings.json");

    public void Dispose() => Directory.Delete(_directory, true);

    private SettingsService Load() => new(SettingsPath, NullLogger<SettingsService>.Instance);

    [Fact]
    public void Defaults_match_the_specification()
    {
        var s = Load().Current;
        Assert.True(s is
        {
            Enabled: true, StartWithWindows: true, StartMinimized: true, MicrophoneDeviceId: "default", OutputDeviceId: "default",
            MuteMode: MuteMode.CompleteSilence, VoiceSensitivity: 0.5, SpeechActivationMs: 60, SpeechReleaseMs: 1200,
            MutedVolumePercent: 0, RestoreFadeMs: 150, ShowNotifications: true, PauseDuringCalls: true, GlobalHotkey: "Ctrl+Alt+M",
        });
        Assert.Empty(s.ExcludedApplications);
    }

    [Fact]
    public void Changes_survive_a_restart()
    {
        Load().Update(s => s with { SpeechReleaseMs = 900, MuteMode = MuteMode.AudioDucking, ExcludedApplications = ["vlc"] });
        var loaded = Load().Current;
        Assert.Equal(900, loaded.SpeechReleaseMs);
        Assert.Equal(MuteMode.AudioDucking, loaded.MuteMode);
        Assert.Equal(["vlc"], loaded.ExcludedApplications);
        Assert.Contains("\"muteMode\": \"AudioDucking\"", File.ReadAllText(SettingsPath));
        Assert.False(File.Exists(SettingsPath + ".tmp"));
    }

    [Fact]
    public void The_first_start_is_recorded_and_does_not_come_back()
    {
        var first = Load();
        Assert.True(first.IsFirstRun);
        Assert.False(File.Exists(SettingsPath)); // reading alone writes nothing

        first.RecordFirstRun();

        Assert.True(first.IsFirstRun); // the welcome text stays for this run
        Assert.False(first.SaveFailed);
        var second = Load();
        Assert.False(second.IsFirstRun);
        Assert.Equal(first.Current.SettingsVersion, second.Current.SettingsVersion);
        Assert.Equal(first.Current.OnlyWhenMicrophoneInUse, second.Current.OnlyWhenMicrophoneInUse);
    }

    [Fact]
    public void Recording_the_first_start_leaves_existing_settings_alone()
    {
        const string Own = """{ "speechReleaseMs": 3000 }""";
        File.WriteAllText(SettingsPath, Own);

        var settings = Load();
        settings.RecordFirstRun();

        Assert.False(settings.IsFirstRun);
        Assert.Equal(Own, File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void Partial_and_out_of_range_files_are_completed()
    {
        File.WriteAllText(SettingsPath, """{ "voiceSensitivity": 7, "speechReleaseMs": -1, "excludedApplications": null }""");
        var s = Load().Current;
        Assert.Equal(0.95, s.VoiceSensitivity);
        Assert.Equal(100, s.SpeechReleaseMs);
        Assert.Equal(60, s.SpeechActivationMs);
        Assert.True(s.Enabled);
        Assert.Empty(s.ExcludedApplications);
    }

    [Fact]
    public void A_file_that_is_locked_for_a_moment_is_not_overwritten_with_defaults()
    {
        File.WriteAllText(SettingsPath, """{ "speechReleaseMs": 3000 }""");
        SettingsService settings;
        using (File.Open(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            settings = new SettingsService(SettingsPath, NullLogger<SettingsService>.Instance);
        }

        settings.Update(s => s with { RestoreFadeMs = 500 });

        Assert.Equal((3000, 500), (settings.Current.SpeechReleaseMs, settings.Current.RestoreFadeMs));
        Assert.Contains("3000", File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void A_value_this_version_does_not_know_costs_only_that_value()
    {
        File.WriteAllText(SettingsPath, """
            { "muteMode": "Telepathy", "speechReleaseMs": 3000,
              "rules": [ { "application": "vlc", "policy": "Levitate" } ] }
            """);

        var settings = new SettingsService(SettingsPath, NullLogger<SettingsService>.Instance).Current;

        Assert.Equal((3000, new AppSettings().MuteMode, "vlc"),
            (settings.SpeechReleaseMs, settings.MuteMode, Assert.Single(settings.Rules).Application));
        Assert.True(File.Exists(SettingsPath + ".bad"));
    }

    [Theory]
    [InlineData(null, "EvoMute")]
    [InlineData("", "EvoMute")]
    [InlineData("evomute", "EvoMute")]
    [InlineData("EVOMUTE", "EvoMute")]
    [InlineData("EvoMuteTest", "EvoMuteTest")]
    public void The_instance_name_of_the_installed_program_ignores_case(string? custom, string expected) =>
        Assert.Equal(expected, AppPaths.NameOfInstance(custom));

    [Fact]
    public void An_unreadable_list_entry_costs_only_that_entry()
    {
        File.WriteAllText(SettingsPath, """{ "speechReleaseMs": 3000, "rules": [ "vlc", { "application": "obs64" } ] }""");

        var settings = new SettingsService(SettingsPath, NullLogger<SettingsService>.Instance).Current;

        Assert.Equal((3000, "obs64"), (settings.SpeechReleaseMs, Assert.Single(settings.Rules).Application));
    }

    [Fact]
    public void Damaged_file_is_kept_and_defaults_are_used()
    {
        File.WriteAllText(SettingsPath, "{ broken");
        Assert.Equal(1200, Load().Current.SpeechReleaseMs);
        Assert.Equal("{ broken", File.ReadAllText(SettingsPath + ".bad"));
    }

    [Theory]
    [InlineData(0.65, 0.5)]
    [InlineData(0.8, 0.8)]
    public void Old_default_sensitivity_is_replaced_but_a_chosen_one_is_kept(double stored, double expected)
    {
        File.WriteAllText(SettingsPath, FormattableString.Invariant($$"""{ "voiceSensitivity": {{stored}} }"""));
        Assert.Equal(expected, Load().Current.VoiceSensitivity);
        Load().Update(s => s with { VoiceSensitivity = 0.65 });
        Assert.Equal(0.65, Load().Current.VoiceSensitivity);
    }

    [Fact]
    public void A_language_file_adds_a_language_and_its_mistakes_fall_back_to_English()
    {
        var folder = Path.Combine(_directory, "languages");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "de.json"), """{ "_code": "de", "_name": "Deutsch", "Exit": "Beenden", "DiagnosticsFailed": "kaputt {1}", "Nope": "x" }""");
        File.WriteAllText(Path.Combine(folder, "bad.json"), "{ broken");
        File.WriteAllText(Path.Combine(folder, "template.json"), "{ ignored");
        try
        {
            Assert.Equal(3, Strings.Load(folder).Count);
            Assert.Equal(["Deutsch", "English", "Polski"], Strings.Available.Select(l => l.Name));
            Strings.Use("de");
            Assert.Equal("Beenden", Strings.Get("Exit"));
            Assert.Equal("The report could not be saved: x", Strings.Format("DiagnosticsFailed", "x"));
            Assert.Equal("Settings", Strings.Get("Settings"));
        }
        finally
        {
            Strings.Load("");
            Strings.Use("en");
        }
    }

    [Fact]
    public void Polish_is_complete()
    {
        Strings.Load("");
        var polish = Strings.Available.Single(l => l.Code == "pl");
        Assert.Equal(Strings.Keys.Order(), polish.Texts.Keys.Order());
    }

    [Fact]
    public void Diagnostic_report_can_be_saved()
    {
        var path = Path.Combine(_directory, "report.zip");
        var mute = new MuteEvent(DateTimeOffset.Now, MuteReason.Speech, 0.9f, -30, "mic");
        DiagnosticReport.Save(
            path,
            new CoordinatorStatus(
                EvoMuteState.Listening, MuteReason.Speech, StatusProblem.None, null, 0, 0, false, MuteMode.CompleteSilence, MuteTrigger.Speech, [mute]),
            new CoordinatorTests.FakeDevices());
        using var zip = System.IO.Compression.ZipFile.OpenRead(path);
        using var reader = new StreamReader(zip.GetEntry("report.txt")!.Open());
        var text = reader.ReadToEnd();
        Assert.Contains("Listening", text);
        Assert.Contains("Probability = ", text);
    }

    [Fact]
    public void Diagnostic_report_hides_personal_data()
    {
        var text = DiagnosticReport.Redact(
            "Zestaw (Poly Alexander) C:\\Users\\Alexander\\AppData C:\\\\Users\\\\Other\\\\x on DESK-PC1 {0.0.1.00000000}.{503c21b0-bcf2-45e4-be5e-742195539e46}",
            "alexander", "DESK-PC1");
        Assert.DoesNotContain("Alexander", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Other", text);
        Assert.DoesNotContain("DESK-PC1", text);
        Assert.DoesNotContain("503c21b0", text);
        Assert.Contains("Poly", text);
        Assert.Contains("{..95539e46}", text);
    }

    [Theory]
    [InlineData("Ctrl+Alt+M", true)]
    [InlineData("ctrl + shift + F9", true)]
    [InlineData("Win+Alt+1", true)]
    [InlineData("M", false)]
    [InlineData("Shift+M", false)]
    [InlineData("Ctrl+", false)]
    [InlineData("Ctrl+Nope", false)]
    [InlineData("", false)]
    public void Hotkeys_are_validated(string text, bool valid) => Assert.Equal(valid, Hotkey.TryParse(text, out _));

    [Fact]
    public void Every_state_and_problem_has_texts_in_both_languages()
    {
        foreach (var language in (string[])["en", "pl"])
        {
            Strings.Use(language);
            foreach (var state in Enum.GetValues<EvoMuteState>())
            {
                Assert.NotEmpty(Strings.Get("State." + state));
            }

            foreach (var problem in Enum.GetValues<StatusProblem>().Where(p => p != StatusProblem.None))
            {
                Assert.NotEmpty(Strings.Get("Problem." + problem));
            }

            foreach (var mode in Enum.GetValues<MuteMode>())
            {
                Assert.NotEmpty(Strings.Get("Mode." + mode));
            }

            Assert.All(Strings.Keys, k => Assert.False(string.IsNullOrWhiteSpace(Strings.Get(k))));
        }
    }

    [Fact]
    public void Tray_icons_differ_in_shape_not_only_in_colour()
    {
        var shapes = Enum.GetValues<TrayGlyph>().Select(Outline).ToList();
        Assert.Equal(shapes.Count, shapes.Distinct().Count());

        static string Outline(TrayGlyph glyph)
        {
            using var bitmap = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bitmap))
            {
                TrayIcons.Draw(g, glyph, 16);
            }

            return string.Concat(
                from y in Enumerable.Range(0, 16)
                from x in Enumerable.Range(0, 16)
                select bitmap.GetPixel(x, y).A > 127 ? '#' : '.');
        }
    }

    [Fact]
    public void Only_the_update_adapter_contains_network_code()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "EvoMute.slnx")))
        {
            root = Path.GetDirectoryName(root)!;
        }

        var offenders = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "EvoMute.Updates.Velopack" + Path.DirectorySeparatorChar))
            .Where(f => NetworkApi().IsMatch(File.ReadAllText(f)));
        Assert.Empty(offenders);
    }

    [GeneratedRegex(@"System\.Net|HttpClient|WebRequest|\bSocket\b|https?://")]
    private static partial Regex NetworkApi();
}
