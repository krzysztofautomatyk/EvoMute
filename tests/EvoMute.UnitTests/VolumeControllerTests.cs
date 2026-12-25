using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging.Abstractions;
using EvoMute.Core;

namespace EvoMute.UnitTests;

public sealed class VolumeControllerTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("evomute").FullName;
    private readonly FakeOutputs _outputs = new();
    private readonly FakeEndpoint _headphones;
    private readonly VolumeController _controller;

    public VolumeControllerTests()
    {
        _headphones = _outputs.Add("headphones", 0.56f);
        _controller = Create();
    }

    private string JournalPath => Path.Combine(_directory, "recovery.json");

    private static MuteOptions Silence { get; } = new(AppSettings.DefaultDevice, MuteMode.CompleteSilence, 0, []);

    private static MuteOptions Duck { get; } = Silence with { Mode = MuteMode.AudioDucking, DuckPercent = 20 };

    private static MuteOptions Apps { get; } = Silence with
    {
        Mode = MuteMode.ApplicationMuting,
        Rules = [new ApplicationRule { Application = "VLC", Policy = RulePolicy.Exclude }],
    };

    public void Dispose() => Directory.Delete(_directory, true);

    /// <summary>A new controller on the same journal is what a restarted process sees.</summary>
    private readonly ManualTime _time = new();

    private VolumeController Create() => new(
        _outputs, new RecoveryJournal(JournalPath, NullLogger<RecoveryJournal>.Instance), NullLogger<VolumeController>.Instance)
    {
        Time = _time,
    };

    [Fact]
    public void Silence_uses_the_mute_flag_and_keeps_the_volume()
    {
        _controller.Mute(Silence);
        Assert.True(_headphones.Muted);
        Assert.Equal(0.56f, _headphones.Volume);
        Assert.True(File.Exists(JournalPath));

        _controller.RestoreNow();
        Assert.False(_headphones.Muted);
        Assert.Equal(0.56f, _headphones.Volume);
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void Journal_exists_before_the_system_is_changed()
    {
        var existed = false;
        _headphones.BeforeMute = () => existed = File.Exists(JournalPath);
        _controller.Mute(Silence);
        Assert.True(existed);
    }

    [Fact]
    public void Nothing_is_muted_when_the_journal_cannot_be_written()
    {
        Directory.CreateDirectory(JournalPath);
        Assert.ThrowsAny<Exception>(() => _controller.Mute(Silence));
        Assert.False(_headphones.Muted);
        Assert.False(_controller.HasPending);
    }

    [Fact]
    public void Output_muted_by_the_user_is_never_unmuted()
    {
        _headphones.Muted = true;
        _controller.Mute(Silence);
        _controller.RestoreNow();
        Assert.True(_headphones.Muted);
    }

    [Fact]
    public void User_unmute_during_speech_is_respected()
    {
        _controller.Mute(Silence);
        _headphones.Muted = false;
        _headphones.Volume = 0.3f;
        _controller.Refresh();
        Assert.False(_headphones.Muted);
        _controller.RestoreNow();
        Assert.Equal(0.3f, _headphones.Volume);
    }

    [Fact]
    public void Volume_changed_while_muted_is_kept_after_the_fade()
    {
        _controller.Mute(Silence);
        _headphones.Volume = 0.8f;
        RunFade(60);
        Assert.False(_headphones.Muted);
        Assert.Equal(0.8f, _headphones.Volume);
    }

    [Fact]
    public void Fade_rises_to_the_exact_previous_volume()
    {
        _controller.Mute(Silence);
        _headphones.History.Clear();
        RunFade(80);
        Assert.Equal(0.56f, _headphones.Volume);
        Assert.False(_headphones.Muted);
        Assert.True(_headphones.History.Count > 2);
        Assert.Equal(_headphones.History.Order(), _headphones.History);
    }

    [Fact]
    public void Speech_during_a_fade_keeps_the_original_volume()
    {
        _controller.Mute(Silence);
        for (var i = 0; i < 5; i++)
        {
            _controller.BeginRestore(1000);
            _time.Skip(TimeSpan.FromMilliseconds(20));
            Assert.False(_controller.StepRestore());
            _controller.Mute(Silence);
            Assert.True(_headphones.Muted);
            Assert.Equal(0.56f, _headphones.Volume);
        }

        _controller.RestoreNow();
        Assert.False(_headphones.Muted);
        Assert.Equal(0.56f, _headphones.Volume);
    }

    [Fact]
    public void User_volume_change_stops_the_fade()
    {
        _controller.Mute(Silence);
        _controller.BeginRestore(1000);
        _headphones.Volume = 0.9f;
        Assert.False(_controller.StepRestore());
        Assert.Equal(0.9f, _headphones.Volume);
        _controller.RestoreNow();
        Assert.Equal(0.9f, _headphones.Volume);
    }

    [Fact]
    public void User_mute_during_a_fade_is_respected_and_volume_is_repaired()
    {
        _controller.Mute(Silence);
        _controller.BeginRestore(1000);
        _headphones.Muted = true;
        _controller.Mute(Silence);
        _controller.RestoreNow();
        Assert.True(_headphones.Muted);
        Assert.Equal(0.56f, _headphones.Volume);
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void Ducking_lowers_and_restores_but_never_raises()
    {
        _controller.Mute(Duck);
        Assert.Equal(0.2f, _headphones.Volume);
        Assert.False(_headphones.Muted);
        _controller.RestoreNow();
        Assert.Equal(0.56f, _headphones.Volume);

        _headphones.Volume = 0.1f;
        _controller.Mute(Duck);
        Assert.Equal(0.1f, _headphones.Volume);
    }

    [Fact]
    public void Ducking_leaves_a_volume_set_by_the_user()
    {
        _controller.Mute(Duck);
        _headphones.Volume = 0.4f;
        _controller.RestoreNow();
        Assert.Equal(0.4f, _headphones.Volume);
    }

    [Theory]
    [InlineData(MuteMode.CompleteSilence)]
    [InlineData(MuteMode.AudioDucking)]
    public void A_restarted_process_recovers_a_crash_while_muted(MuteMode mode)
    {
        _controller.Mute(mode == MuteMode.AudioDucking ? Duck : Silence);
        Create().Recover();
        Assert.False(_headphones.Muted);
        Assert.Equal(0.56f, _headphones.Volume);
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void A_restarted_process_recovers_a_crash_during_a_fade()
    {
        _controller.Mute(Silence);
        _controller.BeginRestore(1000);
        _time.Skip(TimeSpan.FromMilliseconds(100));
        _controller.StepRestore();
        Assert.True(_headphones.Volume < 0.5f);
        Create().Recover();
        Assert.Equal(0.56f, _headphones.Volume);
        Assert.False(_headphones.Muted);
    }

    [Fact]
    public void Recovery_ignores_outdated_values()
    {
        _controller.Mute(Duck);
        _headphones.Volume = 0.7f;
        Create().Recover();
        Assert.Equal(0.7f, _headphones.Volume);
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void Watchdog_ignores_a_journal_of_another_process()
    {
        _controller.Mute(Silence);
        Create().Recover(Environment.ProcessId + 1);
        Assert.True(_headphones.Muted);
        Create().Recover(Environment.ProcessId);
        Assert.False(_headphones.Muted);
    }

    // The watchdog acts on the journal of its own process only; one taken over under the old number was nobody's.
    [Fact]
    public void What_an_earlier_process_left_and_is_still_waiting_becomes_the_running_programs_own()
    {
        _controller.Mute(Silence);
        File.WriteAllText(JournalPath, File.ReadAllText(JournalPath).Replace(
            $"\"ownerProcessId\": {Environment.ProcessId}", $"\"ownerProcessId\": {Environment.ProcessId + 1}"));
        _headphones.Connected = false;
        var next = Create();
        next.AdoptsJournal = true;

        next.Recover();
        Assert.True(next.HasPending);
        _headphones.Connected = true;
        Create().Recover(Environment.ProcessId); // the watchdog of the running program

        Assert.False(_headphones.Muted);
    }

    [Fact]
    public void Damaged_journal_is_survived()
    {
        File.WriteAllText(JournalPath, "{ not json");
        Create().Recover();
        Assert.False(_headphones.Muted);
    }

    [Fact]
    public void Unplugged_headphones_are_restored_when_they_return()
    {
        _controller.Mute(Silence);
        _headphones.Connected = false;
        _controller.RestoreNow();
        Assert.True(_controller.HasPending);
        Assert.True(File.Exists(JournalPath));

        _headphones.Connected = true;
        _controller.RestoreNow();
        Assert.False(_headphones.Muted);
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void A_new_default_output_is_muted_too_and_both_are_restored()
    {
        _controller.Mute(Silence);
        var speakers = _outputs.Add("speakers", 0.4f);
        _controller.Refresh();
        Assert.True(speakers.Muted);
        _controller.RestoreNow();
        Assert.False(speakers.Muted);
        Assert.False(_headphones.Muted);
    }

    [Fact]
    public void Application_mode_mutes_all_but_excluded_and_already_muted_sessions()
    {
        var spotify = _headphones.AddSession("Spotify");
        var vlc = _headphones.AddSession("vlc");
        var firefox = _headphones.AddSession("firefox");
        firefox.Muted = true;
        _controller.Mute(Apps);
        Assert.True(spotify.Muted);
        Assert.False(vlc.Muted);
        Assert.False(_headphones.Muted);

        var late = _headphones.AddSession("chrome");
        _controller.Refresh();
        Assert.True(late.Muted);

        _controller.RestoreNow();
        Assert.False(spotify.Muted);
        Assert.False(late.Muted);
        Assert.True(firefox.Muted);
    }

    [Fact]
    public void An_application_closed_while_muted_is_unmuted_when_it_returns()
    {
        _headphones.AddSession("Spotify");
        _controller.Mute(Apps);
        _headphones.Sessions.Clear();
        _controller.RestoreNow();
        Assert.True(_controller.HasPending);

        var restarted = _headphones.AddSession("Spotify");
        restarted.Muted = true; // Windows restores the remembered session state
        Create().Recover();
        Assert.False(restarted.Muted);
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void A_refused_unmute_at_the_start_of_a_fade_never_loses_the_mute()
    {
        _controller.Mute(Silence);
        _headphones.BeforeMute = () => throw new COMException("switching profile");
        _controller.BeginRestore(1000);
        Assert.True(_headphones.Muted);
        Assert.True(_controller.HasPending);
        Assert.True(File.Exists(JournalPath));

        _headphones.BeforeMute = null;
        _controller.RestoreNow();
        Assert.False(_headphones.Muted);
        Assert.Equal(0.56f, _headphones.Volume);
        Assert.False(_controller.HasPending);
    }

    [Fact]
    public void Speech_after_a_failed_start_of_a_fade_keeps_the_mute_ours()
    {
        _controller.Mute(Silence);
        _headphones.BeforeMute = () => throw new COMException("switching profile");
        _controller.BeginRestore(1000);

        _headphones.BeforeMute = null;
        _controller.Mute(Silence);
        _controller.RestoreNow();
        Assert.False(_headphones.Muted);
        Assert.Equal(0.56f, _headphones.Volume);
    }

    [Fact]
    public void A_refused_volume_write_while_muting_again_keeps_the_original_volume()
    {
        _controller.Mute(Silence);
        _controller.BeginRestore(1000);
        _headphones.BeforeVolume = () => throw new COMException("switching profile");
        _controller.Mute(Silence);
        _headphones.BeforeVolume = null;
        _controller.Refresh();

        RunFade(40);
        Assert.False(_headphones.Muted);
        Assert.Equal(0.56f, _headphones.Volume);
    }

    [Fact]
    public void A_mute_set_again_by_the_user_is_not_undone()
    {
        _controller.Mute(Silence);
        _controller.Refresh();
        _headphones.Muted = false;
        NoticeUnmute();
        _headphones.Muted = true;
        _controller.Refresh();
        _controller.RestoreNow();
        Assert.True(_headphones.Muted);
        Assert.False(_controller.HasPending);
    }

    [Fact]
    public void A_session_muted_again_by_the_user_is_not_unmuted()
    {
        var session = _headphones.AddSession("Spotify");
        _controller.Mute(Apps);
        _controller.Refresh();
        session.Muted = false;
        NoticeUnmute();
        session.Muted = true;
        _controller.Refresh();
        _controller.RestoreNow();
        Assert.True(session.Muted);
        Assert.False(_controller.HasPending);
    }

    [Fact]
    public void A_mute_the_device_has_not_reported_yet_is_not_taken_for_the_user()
    {
        _headphones.DelayMute = true;
        _controller.Mute(Silence);
        _controller.Refresh();
        _headphones.ApplyDelayedMute();
        _controller.RestoreNow();
        Assert.False(_headphones.Muted);
    }

    [Fact]
    public void A_refused_unmute_stays_pending_and_succeeds_later()
    {
        _controller.Mute(Silence);
        _headphones.BeforeMute = () => throw new COMException("switching profile");
        _controller.RestoreNow();
        Assert.True(_headphones.Muted);
        Assert.True(_controller.HasPending);

        _headphones.BeforeMute = null;
        _controller.RestoreNow();
        Assert.False(_headphones.Muted);
        Assert.False(_controller.HasPending);
    }

    [Fact]
    public void A_refused_mute_is_retried_and_other_outputs_are_not_affected()
    {
        var speakers = _outputs.Add("speakers", 0.4f);
        _headphones.BeforeMute = () => throw new COMException("switching profile");
        _controller.Mute(Silence);
        Assert.False(_headphones.Muted);
        Assert.True(speakers.Muted);

        _headphones.BeforeMute = null;
        _controller.Refresh();
        Assert.True(_headphones.Muted);
        _controller.RestoreNow();
        Assert.False(_headphones.Muted);
        Assert.False(speakers.Muted);
    }

    [Fact]
    public void Bluetooth_outputs_are_restored_without_volume_steps()
    {
        _headphones.CanFade = false;
        _controller.Mute(Silence);
        _headphones.History.Clear();
        _controller.BeginRestore(1000);
        Assert.False(_headphones.Muted);
        Assert.Empty(_headphones.History);
    }

    [Fact]
    public void Coarse_volume_steps_are_not_mistaken_for_the_user()
    {
        _controller.Mute(Duck);
        _headphones.Volume = 0.23f; // the device rounded 0.20 after the write
        _controller.RestoreNow();
        Assert.Equal(0.56f, _headphones.Volume);
    }

    [Fact]
    public void A_locked_journal_is_recovered_as_soon_as_it_is_free()
    {
        _controller.Mute(Silence);
        var restarted = Create();
        using (File.Open(JournalPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            restarted.Recover();
            Assert.True(restarted.HasPending);
        }

        restarted.RestoreNow();
        Assert.False(_headphones.Muted);
        Assert.False(restarted.HasPending);
    }

    [Fact]
    public void Bluetooth_volume_rounded_after_the_write_is_still_restored()
    {
        _headphones.CanFade = false;
        _controller.Mute(Duck);
        _headphones.Volume = 0.2625f; // one of 16 steps higher
        _controller.RestoreNow();
        Assert.Equal(0.56f, _headphones.Volume);
    }

    [Fact]
    public void An_application_that_returns_unmuted_leaves_nothing_behind()
    {
        _headphones.AddSession("Spotify");
        _controller.Mute(Apps);
        _headphones.Sessions.Clear();
        _controller.RestoreNow();
        var returned = _headphones.AddSession("Spotify");
        _controller.RestoreNow();
        Assert.False(_controller.HasPending);
        returned.Muted = true; // later, by the user in the volume mixer
        _controller.RestoreNow();
        Assert.True(returned.Muted);
    }

    [Fact]
    public void A_mute_inherited_by_a_second_process_is_undone_too()
    {
        _headphones.AddSession("Spotify");
        _controller.Mute(Apps);
        var second = _headphones.AddSession("Spotify");
        second.Muted = true; // Windows applies the remembered state
        _controller.Refresh();
        _controller.RestoreNow();
        Assert.False(second.Muted);
    }

    [Fact]
    public void A_session_the_user_muted_before_is_left_alone_next_to_one_of_ours()
    {
        var first = _headphones.AddSession("Spotify");
        var usersOwn = _headphones.AddSession("Spotify");
        usersOwn.Muted = true;
        _controller.Mute(Apps);
        _controller.Refresh();
        _controller.RestoreNow();
        Assert.False(first.Muted);
        Assert.True(usersOwn.Muted);
    }

    [Fact]
    public void A_missing_output_is_reported()
    {
        _headphones.Connected = false;
        _controller.Mute(Silence);
        Assert.False(_controller.HasTarget);
    }

    [Fact]
    public void A_mute_applied_late_is_undone_even_if_the_restore_comes_first()
    {
        _headphones.CanFade = false;
        _headphones.DelayMute = true;
        _controller.Mute(Silence);
        _controller.BeginRestore(1000);
        _headphones.ApplyDelayedMute();
        Assert.False(_headphones.Muted);
    }

    [Fact]
    public void A_ducked_volume_reported_late_is_still_restored()
    {
        _headphones.CanFade = false;
        _headphones.DelayVolume = true;
        _controller.Mute(Duck);
        _headphones.ApplyDelayedVolume();
        _controller.RestoreNow();
        Assert.Equal(0.56f, _headphones.Volume);
    }

    [Fact]
    public void A_ducked_volume_applied_after_the_restore_is_still_restored()
    {
        _headphones.CanFade = false;
        _headphones.DelayVolume = true;
        _controller.Mute(Duck);
        _controller.RestoreNow();
        _headphones.ApplyDelayedVolume();
        Assert.Equal(0.56f, _headphones.Volume);
    }

    [Fact]
    public void A_short_false_reading_does_not_leave_the_output_muted()
    {
        _controller.Mute(Silence);
        _headphones.Muted = false;
        _controller.Refresh();
        _headphones.Muted = true;
        _controller.Refresh();
        _controller.RestoreNow();
        Assert.False(_headphones.Muted);
    }

    [Fact]
    public void A_user_mute_after_a_restarted_application_is_not_undone()
    {
        _headphones.AddSession("Spotify");
        _controller.Mute(Apps);
        _headphones.Sessions.Clear();
        var second = _headphones.AddSession("Spotify");
        second.Muted = true; // Windows applies the remembered state
        _controller.Refresh();
        second.Muted = false;
        NoticeUnmute();
        second.Muted = true;
        _controller.RestoreNow();
        Assert.True(second.Muted);
        Assert.False(_controller.HasPending);
    }

    [Fact]
    public void A_mute_that_reports_failure_but_took_effect_is_undone()
    {
        _controller.Mute(Silence);
        _controller.BeginRestore(1000);
        _headphones.AfterMute = () => throw new COMException("switching profile");
        _controller.Mute(Silence);
        _headphones.AfterMute = null;
        _controller.Refresh();
        _controller.RestoreNow();
        Assert.False(_headphones.Muted);
        Assert.Equal(0.56f, _headphones.Volume);
    }

    [Fact]
    public void Recovery_is_tried_again_until_a_closed_application_returns()
    {
        _headphones.AddSession("Spotify");
        _controller.Mute(Apps);
        _headphones.Sessions.Clear(); // closed, and then the process dies

        FakeSession? returned = null;
        List<TimeSpan> waits = [];
        Create().RecoverUntilDone(Environment.ProcessId, delay =>
        {
            waits.Add(delay);
            if (waits.Count == 8)
            {
                returned = _headphones.AddSession("Spotify");
                returned.Muted = true; // Windows applies the remembered state
            }

            return waits.Count > 20;
        }, Now);

        Assert.False(returned?.Muted);
        Assert.False(File.Exists(JournalPath));
        Assert.Equal(8, waits.Count);
        Assert.True(waits.Min() >= TimeSpan.FromSeconds(1)); // no busy loop
        Assert.Equal(TimeSpan.FromSeconds(30), waits.Max());
    }

    [Fact]
    public void Recovery_ends_when_somebody_else_looks_after_the_audio()
    {
        _headphones.AddSession("Spotify");
        _controller.Mute(Apps);
        _headphones.Sessions.Clear();

        var attempts = 0;
        Create().RecoverUntilDone(Environment.ProcessId, _ => false, change =>
        {
            if (++attempts > 2)
            {
                return false;
            }

            change();
            return true;
        });

        Assert.Equal(3, attempts);
        Assert.True(File.Exists(JournalPath)); // left for the new instance
    }

    [Theory]
    [InlineData(false)] // restored by another instance or --restore
    [InlineData(true)] // another process has written its own changes meanwhile
    public void A_waiting_recovery_gives_up_once_the_journal_is_no_longer_its_own(bool replaced)
    {
        _headphones.AddSession("Spotify");
        _controller.Mute(Apps);
        _headphones.Sessions.Clear();

        FakeSession? returned = null;
        var theirs = "";
        var waits = 0;
        Create().RecoverUntilDone(Environment.ProcessId, _ =>
        {
            if (++waits == 1)
            {
                if (replaced)
                {
                    theirs = File.ReadAllText(JournalPath).Replace(
                        $"{Environment.ProcessId}", $"{Environment.ProcessId + 1}", StringComparison.Ordinal);
                    File.WriteAllText(JournalPath, theirs);
                }
                else
                {
                    File.Delete(JournalPath);
                }

                returned = _headphones.AddSession("Spotify");
                returned.Muted = true; // the user's own mute now
            }

            return waits > 5;
        }, Now);

        Assert.True(returned?.Muted);
        Assert.Equal(1, waits);
        Assert.Equal(theirs, replaced ? File.ReadAllText(JournalPath) : "");
    }

    private static bool Now(Action change)
    {
        change();
        return true;
    }

    [Fact]
    public void Nothing_is_muted_while_an_earlier_journal_cannot_be_read()
    {
        _controller.Mute(Silence); // and the process dies
        var speakers = _outputs.Add("speakers", 0.8f);
        var next = Create();
        using (File.Open(JournalPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            next.Recover();
            next.Mute(Silence with { OutputDeviceId = "speakers" }); // writing now could replace what was not read
            Assert.False(speakers.Muted);
            Assert.True(next.HasPending);
        }

        next.RestoreNow();
        Assert.False(_headphones.Muted);
    }

    [Fact]
    public void A_mute_asked_for_while_the_journal_is_locked_is_applied_once_it_can_be_read()
    {
        _controller.Mute(Silence); // and the process dies
        var speakers = _outputs.Add("speakers", 0.8f);
        var next = Create();
        using (File.Open(JournalPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            next.Recover();
            next.Mute(Silence with { OutputDeviceId = "speakers" });
            next.Refresh();
            Assert.False(speakers.Muted);
            Assert.True(next.IsActive);
        }

        next.Refresh();
        Assert.True(speakers.Muted);
        Assert.False(_headphones.Muted); // what the dead process left is undone first

        next.RestoreNow();
        Assert.False(speakers.Muted);
    }

    [Fact]
    public void A_restore_cancels_a_mute_that_is_still_waiting_for_the_journal()
    {
        _controller.Mute(Silence);
        var speakers = _outputs.Add("speakers", 0.8f);
        var next = Create();
        using (File.Open(JournalPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            next.Recover();
            next.Mute(Silence with { OutputDeviceId = "speakers" });
            next.BeginRestore(0);
        }

        next.Refresh();
        Assert.False(speakers.Muted);
        Assert.False(next.IsActive);
    }

    [Fact]
    public void Recovery_waits_while_the_lock_is_busy_instead_of_giving_up()
    {
        _controller.Mute(Silence); // and the process dies
        var attempts = 0;
        Create().RecoverUntilDone(Environment.ProcessId, _ => false, change =>
        {
            if (++attempts > 2)
            {
                change();
            }

            return true;
        });

        Assert.Equal(3, attempts);
        Assert.False(_headphones.Muted);
    }

    /// <summary>The user unmuted: it has to be seen for a while before it counts.</summary>
    private void NoticeUnmute()
    {
        _controller.Refresh();
        _time.Skip(TimeSpan.FromMilliseconds(450));
        _controller.Refresh();
    }

    private void RunFade(int milliseconds)
    {
        _controller.BeginRestore(milliseconds);
        while (!_controller.StepRestore())
        {
            _time.Skip(TimeSpan.FromMilliseconds(5));
        }
    }
}

internal sealed class FakeOutputs : IAudioOutputs
{
    public List<FakeEndpoint> Endpoints { get; } = [];

    public event Action? SessionCreated;

    public void RaiseSessionCreated() => SessionCreated?.Invoke();

    public FakeEndpoint Add(string id, float volume)
    {
        var endpoint = new FakeEndpoint { Id = id, Volume = volume };
        Endpoints.Add(endpoint);
        return endpoint;
    }

    public IReadOnlyList<IAudioEndpoint> OpenTargets(string configuredId) =>
        [.. Endpoints.Where(e => e.Connected && (configuredId == AppSettings.DefaultDevice || configuredId == e.Id))];

    public IAudioEndpoint? OpenEndpoint(string id) => Endpoints.Find(e => e.Connected && e.Id == id);

    public IReadOnlyList<IAudioSession> OpenSessions(string endpointId) =>
        OpenEndpoint(endpointId) is FakeEndpoint e ? [.. e.Sessions] : [];
}

internal sealed class FakeEndpoint : IAudioEndpoint
{
    private static int _nextInstance;

    public required string Id { get; init; }

    public bool Connected { get; set; } = true;

    public List<FakeSession> Sessions { get; } = [];

    public List<float> History { get; } = [];

    public bool CanFade { get; set; } = true;

    public Action? BeforeMute { get; set; }

    public Action? BeforeVolume { get; set; }

    /// <summary>Like a Bluetooth device that reports a new mute state only later.</summary>
    public bool DelayMute { get; set; }

    private bool? _delayedMute;

    public void ApplyDelayedMute()
    {
        DelayMute = false;
        if (_delayedMute is { } value)
        {
            Muted = value;
        }
    }

    public Action? AfterMute { get; set; }

    public bool DelayVolume { get; set; }

    private float? _delayedVolume;

    public void ApplyDelayedVolume()
    {
        DelayVolume = false;
        if (_delayedVolume is { } value)
        {
            Volume = value;
        }
    }

    public float Volume
    {
        get;
        set
        {
            BeforeVolume?.Invoke();
            if (DelayVolume)
            {
                _delayedVolume = value;
                return;
            }

            _delayedVolume = null;
            field = value;
            History.Add(value);
        }
    }

    public bool Muted
    {
        get;
        set
        {
            BeforeMute?.Invoke();
            if (DelayMute)
            {
                _delayedMute = value;
                return;
            }

            field = value;
            AfterMute?.Invoke();
        }
    }

    public FakeSession AddSession(string application)
    {
        var session = new FakeSession(application, $"{application}#{++_nextInstance}");
        Sessions.Add(session);
        return session;
    }

    public void Dispose()
    {
    }
}

internal sealed class FakeSession(string application, string instanceId) : IAudioSession
{
    public string InstanceId => instanceId;

    public string PersistentId => application;

    public string Application => application;

    public Action? BeforeRead { get; set; }

    public bool Muted
    {
        get
        {
            BeforeRead?.Invoke();
            return field;
        }
        set;
    }

    public Action? BeforeVolume { get; set; }

    /// <summary>A slow device reports the old level until <see cref="Arrive"/>.</summary>
    public bool DelayVolume { get; set; }

    private float? _arriving;

    public void Arrive() => (Volume, _arriving, DelayVolume) = (_arriving!.Value, null, false);

    public float Volume
    {
        get;
        set
        {
            BeforeVolume?.Invoke();
            if (DelayVolume)
            {
                _arriving = value;
                DelayVolume = false;
                return;
            }

            field = value;
        }
    } = 1;

    public void Dispose()
    {
    }
}
