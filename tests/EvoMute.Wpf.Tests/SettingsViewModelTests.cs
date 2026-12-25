using EvoMute.Desktop.ViewModels;
using EvoMute.App;
using EvoMute.Core;

// The current language is global, so tests that read texts must not run side by side.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace EvoMute.Desktop.Tests;

public sealed class SettingsViewModelTests
{
    [Fact]
    public void Sliders_are_saved_once_after_the_quiet_time()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();
        var saves = 0;
        h.Settings.Changed += _ => saves++;

        model.Sensitivity = 60;
        model.Sensitivity = 70;
        model.Release = 2000;

        Assert.Equal(0, saves);
        Assert.Equal(70, model.Sensitivity);
        h.Debouncer.Elapse();
        Assert.Equal(1, saves);
        Assert.Equal(0.7, h.Settings.Current.VoiceSensitivity);
        Assert.Equal(2000, h.Settings.Current.SpeechReleaseMs);
    }

    [Fact]
    public void Closing_saves_what_still_waits_and_stops_listening()
    {
        using var h = new Harness();
        var model = h.OpenSettings();
        Assert.True(h.Controller.KeepListening);

        model.StartMinimized = false;
        model.Dispose();

        Assert.False(h.Settings.Current.StartMinimized);
        Assert.False(h.Controller.KeepListening);
    }

    [Fact]
    public void A_change_from_outside_shows_and_keeps_waiting_changes()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();
        var changed = new List<string?>();
        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        model.Fade = 300;
        h.Settings.Update(s => s with { Enabled = false });

        Assert.False(model.Enabled);
        Assert.Equal(300, model.Fade);
        Assert.Contains(string.Empty, changed);
    }

    [Fact]
    public void Lowering_the_volume_at_zero_percent_starts_at_twenty()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();

        model.Mode = MuteMode.AudioDucking;

        Assert.Equal(MuteMode.AudioDucking, h.Settings.Current.MuteMode);
        Assert.Equal(20, h.Settings.Current.MutedVolumePercent);
        Assert.True(model.ShowVolume);
    }

    [Fact]
    public void Options_follow_the_trigger_and_the_advanced_switch()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();
        Assert.True(model.SpeechTrigger);
        Assert.False(model.ShowTuning);
        Assert.True(model.CanFade);

        model.IsAdvanced = true;
        Assert.True(h.Settings.Current.ShowAdvanced); // remembered
        Assert.True(model.ShowTuning);

        model.Trigger = MuteTrigger.HeadsetCallMode;
        Assert.False(model.ShowTuning);
        Assert.Equal(Strings.Get("Trigger.HeadsetHelp"), model.TriggerHelp);
        Assert.Equal(MuteTrigger.HeadsetCallMode, h.Settings.Current.Trigger);
    }

    [Fact]
    public void Calibration_sets_the_level_it_heard_and_says_so()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();

        h.Controller.Calibration = -40;
        model.CalibrateCommand.Execute(null);
        h.Debouncer.Elapse();

        Assert.Equal(-40, h.Settings.Current.MinimumLevelDb);
        Assert.Equal(Strings.Format("Calibrate.Done", -40), model.CalibrationText);

        h.Controller.Calibration = null;
        model.CalibrateCommand.Execute(null);
        Assert.Equal(Strings.Get("Calibrate.NoSpeech"), model.CalibrationText);
        Assert.Equal(-40, model.MinimumLevel);
    }

    [Fact]
    public void Keys_that_cannot_be_a_shortcut_are_said_to_be_so()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();
        var row = model.Shortcuts.Single(r => r.Action == ShortcutAction.Toggle);

        model.RejectShortcut(ShortcutAction.Toggle);
        model.Refresh();
        Assert.Equal(Strings.Get("Shortcut.Invalid"), row.Problem);

        model.SetShortcut(ShortcutAction.Toggle, "Ctrl+Alt+K");
        model.Refresh();
        Assert.NotEqual(Strings.Get("Shortcut.Invalid"), row.Problem);
    }

    [Fact]
    public void The_first_start_questions_show_until_the_last_one_is_answered()
    {
        using var h = new Harness(new AppSettings { OnboardingPending = true });
        using var model = h.OpenSettings();
        Assert.True(model.OnboardingAtScenario);
        Assert.True(model.OperatingDictation);
        model.OperatingAlways = true;

        model.OnboardingNextCommand.Execute(null);
        Assert.True(model.OnboardingAtDevices);
        model.OnboardingNextCommand.Execute(null);
        Assert.True(model.OnboardingAtTest);
        model.OnboardingNextCommand.Execute(null);
        Assert.True(model.OnboardingAtEnd);
        Assert.Equal(Strings.Get("FirstRun.Always"), model.FirstRunText);
        Assert.True(h.Settings.Current.OnboardingPending); // a window closed now asks again

        model.OnboardingNextCommand.Execute(null);

        Assert.False(model.IsOnboarding);
        Assert.False(h.Settings.Current.OnboardingPending);
        Assert.False(h.Settings.Current.OnlyWhenMicrophoneInUse);
    }

    [Fact]
    public void The_first_start_can_be_skipped_and_run_again_without_changing_anything()
    {
        using var h = new Harness(new AppSettings { OnboardingPending = true, SpeechReleaseMs = 900 });
        using var model = h.OpenSettings();

        model.OnboardingSkipCommand.Execute(null);
        Assert.True(model.ShowPages);
        Assert.False(h.Settings.Current.OnboardingPending);

        var before = h.Settings.Current;
        model.StartOnboardingCommand.Execute(null);
        Assert.True(model.OnboardingAtScenario);
        model.OnboardingNextCommand.Execute(null);
        model.OnboardingBackCommand.Execute(null);
        model.OnboardingSkipCommand.Execute(null);
        Assert.Equal((before.Trigger, before.MicrophoneDeviceId, 900), (h.Settings.Current.Trigger, h.Settings.Current.MicrophoneDeviceId, h.Settings.Current.SpeechReleaseMs));
    }

    [Fact]
    public void The_first_test_reports_what_the_engine_does_and_not_what_was_asked()
    {
        using var h = new Harness(new AppSettings { OnboardingPending = true });
        using var model = h.OpenSettings();

        model.OnboardingTestCommand.Execute(null);
        model.Refresh();
        Assert.Equal(("test 2", ""), (h.Controller.Calls.Single(), model.TestText)); // asked, but nothing is quiet yet

        h.Controller.Report(s => s with { State = EvoMuteState.Muted });
        model.Refresh();
        Assert.Equal(Strings.Get("Onboarding.TestQuiet"), model.TestText);

        h.Controller.Report(s => s with { State = EvoMuteState.Listening });
        model.Refresh();
        Assert.Equal(Strings.Get("Onboarding.TestBack"), model.TestText);
    }

    [Fact]
    public void A_test_counts_as_passed_only_when_the_sound_came_back()
    {
        using var h = new Harness(new AppSettings { OnboardingPending = true });
        using var model = h.OpenSettings();
        void ToTheEnd()
        {
            while (!model.OnboardingAtEnd)
            {
                model.OnboardingNextCommand.Execute(null);
            }
        }

        ToTheEnd();
        Assert.False(model.TestDone); // only "Next"

        model.StartOnboardingCommand.Execute(null);
        model.OnboardingTestCommand.Execute(null);
        h.Controller.Report(s => s with { State = EvoMuteState.Muted, Problem = StatusProblem.NoOutput });
        model.Refresh();
        Assert.Equal(Strings.Get("Problem.NoOutput"), model.TestText);
        ToTheEnd();
        Assert.False(model.TestDone);

        model.StartOnboardingCommand.Execute(null);
        model.OnboardingTestCommand.Execute(null);
        h.Controller.Report(s => s with { State = EvoMuteState.Muted, Problem = StatusProblem.None });
        model.Refresh();
        h.Controller.Report(s => s with { State = EvoMuteState.Listening });
        model.Refresh();
        ToTheEnd();
        Assert.True(model.TestDone);

        h.Controller.Report(s => s with { Paused = true });
        model.Refresh();
        Assert.True(model.CannotTest);
    }

    [Fact]
    public void Call_programs_keep_the_typed_text()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();

        model.CallApplications = "Zoom, ";
        h.Debouncer.Elapse();

        Assert.Equal("Zoom, ", model.CallApplications);
        Assert.Equal(["Zoom"], h.Settings.Current.CallApplications);
    }

    [Fact]
    public void A_missing_device_stays_selectable_and_null_is_no_choice()
    {
        using var h = new Harness(new AppSettings { OutputDeviceId = "gone" });
        using var model = h.OpenSettings();
        Assert.Contains(model.Outputs, c => c.Value == "gone" && c.Text == Strings.Get("MissingDevice"));

        model.OutputId = null;

        Assert.Equal("gone", model.OutputId);
        Assert.Null(h.Debouncer.Pending);
    }

    [Fact]
    public void Loudspeakers_are_warned_about_only_for_speech_detection()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();
        Assert.False(model.ShowLoudspeakerWarning);

        model.OutputId = "tv";
        h.Debouncer.Elapse();
        Assert.True(model.ShowLoudspeakerWarning);

        model.Trigger = MuteTrigger.HeadsetCallMode;
        Assert.False(model.ShowLoudspeakerWarning);
    }

    [Fact]
    public void The_described_behaviour_follows_the_trigger()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();
        model.Trigger = MuteTrigger.Speech;
        model.Refresh();
        var speech = model.BehaviourText;

        model.Trigger = MuteTrigger.HeadsetCallMode;
        model.Refresh();

        Assert.NotEqual(speech, model.BehaviourText);
    }

    [Fact]
    public void A_new_device_appears_in_the_open_window()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();

        h.Devices.Microphones.Add(new("usb2", "Second", false, false));
        h.Devices.Change();

        Assert.Contains(model.Microphones, c => c.Value == "usb2");
    }

    [Fact]
    public void Status_problem_activity_and_hotkey_are_shown()
    {
        using var h = new Harness();
        h.Hotkey.Succeeds = false;
        using var model = h.OpenSettings();
        Assert.True(model.HasNoActivity);
        Assert.Equal(Strings.Get("Shortcut.Taken"), model.Shortcuts[0].Problem);

        h.Controller.Report(s => s with
        {
            State = EvoMuteState.Muted,
            Problem = StatusProblem.NoOutput,
            Level = 1,
            IsSpeech = true,
            Microphone = new AudioDeviceInfo("bt", "Headset", IsBluetooth: true, IsDefault: true),
            RecentMutes = [new MuteEvent(DateTimeOffset.Now, MuteReason.Manual, 0, 0, "mic") { Duration = TimeSpan.FromSeconds(2) }],
        });
        model.Refresh();

        Assert.Equal(Strings.Get("State.Muted"), model.StatusText);
        Assert.Equal(Strings.Get("Problem.NoOutput"), model.ProblemText);
        Assert.Equal(1, model.Level);
        Assert.Equal(Strings.Get("SpeechYes"), model.SpeechText);
        Assert.True(model.ShowBluetoothWarning);
        var entry = Assert.Single(model.Activity);
        Assert.Equal((MuteReason.Manual, Strings.Get("Activity.Cause.Manual")), (entry.Reason, entry.Cause));
        Assert.Contains("2", entry.Result);

        model.ActivityFilter = MuteReason.Speech;
        Assert.Equal((true, Strings.Get("Activity.NoneOfCause")), (model.HasNoActivity, model.NoActivityText));
        model.ActivityFilter = null;
        Assert.True(model.HasActivity);
    }

    [Fact]
    public void Reset_asks_first_and_drops_waiting_changes()
    {
        using var h = new Harness(new AppSettings { SpeechReleaseMs = 3000 });
        using var model = h.OpenSettings();
        h.Dialogs.Answer = false;
        model.ResetCommand.Execute(null);
        Assert.Equal(3000, h.Settings.Current.SpeechReleaseMs);

        model.Fade = 500;
        h.Dialogs.Answer = true;
        model.ResetCommand.Execute(null);

        Assert.Equal(new AppSettings().SpeechReleaseMs, h.Settings.Current.SpeechReleaseMs);
        Assert.Equal(new AppSettings().RestoreFadeMs, model.Fade);
        Assert.Null(h.Debouncer.Pending);
    }

    [Fact]
    public void Reset_says_how_many_profiles_and_application_rules_it_deletes()
    {
        using var h = new Harness(new AppSettings
        {
            Profiles = [new Profile { Name = "Default" }, new Profile { Name = "Podcast" }],
            Rules = [new ApplicationRule { Application = "vlc" }, new ApplicationRule { Application = "game" }],
        });
        using var model = h.OpenSettings();
        h.Dialogs.Answer = false;

        model.ResetCommand.Execute(null);

        var asked = Assert.Single(h.Dialogs.Shown);
        Assert.Contains("profiles of your own: 1", asked);
        Assert.Contains("application rules: 2", asked);
    }

    [Fact]
    public void The_call_programs_of_the_profile_left_are_not_shown_in_the_next_one()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();
        model.CallApplications = "zoom, ";

        h.Settings.Update(s => s.SwitchProfile("Work"));

        Assert.Equal(string.Join(", ", h.Settings.Current.CallApplications), model.CallApplications);
    }

    [Fact]
    public void Changing_a_shortcut_keeps_the_rows_so_that_the_focus_stays()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();
        model.Refresh();
        var rows = model.Shortcuts;
        var first = rows[0];

        model.SetShortcut(first.Action, "Ctrl+Alt+K");
        model.Flush();
        model.Refresh();

        Assert.Same(rows, model.Shortcuts);
        Assert.Same(first, model.Shortcuts[0]);
        Assert.Equal("Ctrl+Alt+K", first.Keys);
    }

    [Fact]
    public void The_microphone_is_not_held_for_a_window_nobody_sees()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();

        model.ShowsLevels(false); // minimized
        Assert.False(h.Controller.KeepListening);

        model.ShowsLevels(true);
        Assert.True(h.Controller.KeepListening);
    }

    [Fact]
    public void Test_button_mutes_for_two_seconds()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();

        model.TestMuteCommand.Execute(null);

        Assert.Equal(["test 2"], h.Controller.Calls);
    }

    [Fact]
    public void Shortcut_is_saved_and_registered_again()
    {
        using var h = new Harness();
        using var model = h.OpenSettings();

        model.SetShortcut(ShortcutAction.Toggle, "Ctrl+Alt+P");
        h.Debouncer.Elapse();

        Assert.Equal("Ctrl+Alt+P", h.Hotkey.Registered[ShortcutAction.Toggle]);
    }
}
