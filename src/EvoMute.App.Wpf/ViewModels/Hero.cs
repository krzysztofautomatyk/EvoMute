using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Desktop.ViewModels;

/// <summary>The mood of a state; the view adds a colour and an icon of its own to each.</summary>
public enum HeroTone
{
    Active,
    Muted,
    Restoring,
    Paused,
    Off,
    Warning,
    Error,
}

/// <summary>What the large button of the overview does.</summary>
public enum HeroAction
{
    Test,
    Restore,
    ChooseMicrophone,
    MicrophonePrivacy,
    Diagnostics,
    ChooseOutput,
    ConnectHeadset,
}

/// <summary>
/// The state of the automation in words: a title, the reason or what it waits for, and the action that helps most. Derived
/// from the status of the engine only, so the window cannot claim anything the engine does not report.
/// </summary>
public sealed record Hero(HeroTone Tone, string Title, string Text, HeroAction Action = HeroAction.Test)
{
    /// <param name="hasMicrophone">Whether any microphone is connected; the headset mode has nothing to wait for without.</param>
    public static Hero Of(CoordinatorStatus status, AppSettings settings, bool hasMicrophone = true)
    {
        var state = status.State;

        // First what the user has to act on, then what happens to the sound, then what the automation waits for.
        if (status.Problem == StatusProblem.MicrophoneAccessDenied)
        {
            return new(HeroTone.Error, Get("Hero.MicrophoneBlocked"), Problem(status), HeroAction.MicrophonePrivacy);
        }

        if (state == EvoMuteState.DeviceUnavailable)
        {
            return new(HeroTone.Error, Get("State.DeviceUnavailable"),
                status.Problem is StatusProblem.None or StatusProblem.NoMicrophone ? Get("Hero.ChooseMicrophone") : Problem(status),
                HeroAction.ChooseMicrophone);
        }

        if (state == EvoMuteState.Error)
        {
            return new(HeroTone.Error, Get("Hero.Error"), Problem(status), HeroAction.Diagnostics);
        }

        // The engine is in its muted state then, but there is no output that could be muted.
        if (status.Problem == StatusProblem.NoOutput)
        {
            return new(HeroTone.Warning, Get("Hero.NoOutput"), Problem(status), HeroAction.ChooseOutput);
        }

        if (state is EvoMuteState.Muted or EvoMuteState.ReleasePending)
        {
            var title = Get(status.Mode == MuteMode.AudioDucking ? "Hero.Lowered" : "Hero.Muted");

            // A mute by speech ends by itself in a moment; a button that changes with every sentence would only flicker.
            return status.Reason switch
            {
                _ when status.Problem == StatusProblem.LongMute => new(HeroTone.Muted, title, Get("Hero.LongMute"), HeroAction.Restore),
                MuteReason.Manual => new(HeroTone.Muted, title, Get("State.ManualMuted"), HeroAction.Restore),
                MuteReason.HeadsetCallMode => new(HeroTone.Muted, title, Get("Hero.HeadsetInUse"), HeroAction.Restore),
                _ => new(HeroTone.Muted, title, Get(state == EvoMuteState.Muted ? "SpeechYes" : "State.ReleasePending")),
            };
        }

        // What waits for a closed application can take days; until then the automation works as always.
        if (status is { RestorePending: true, WaitsForApplication: false })
        {
            return new(HeroTone.Restoring, Get("State.Restoring"), Get("Recovery.Pending"), HeroAction.Restore);
        }

        if (state == EvoMuteState.Restoring)
        {
            return new(HeroTone.Restoring, Get("State.Restoring"), Get("Hero.Restoring"));
        }

        if (!settings.Enabled)
        {
            return new(HeroTone.Off, Get("Hero.Off"), Get("Hero.Untouched"));
        }

        if (state == EvoMuteState.Disabled || status.Paused)
        {
            return new(HeroTone.Paused, Get("Hero.Paused"), status.SuspendedBy is { } program
                ? Strings.Format("Hero.PausedBy", program)
                : Get("Hero.Untouched"));
        }

        if (status.Problem != StatusProblem.None)
        {
            return new(HeroTone.Warning, Get("Hero.Attention"), Problem(status));
        }

        if (settings.Trigger == MuteTrigger.HeadsetCallMode && !hasMicrophone && !status.InCall)
        {
            return new(HeroTone.Active, Get("Hero.Active"), Get("Hero.NoHeadset"), HeroAction.ConnectHeadset);
        }

        return new(HeroTone.Active, Get("Hero.Active"), Get(
            status.InCall ? "Hero.InCall"
            : settings.Trigger == MuteTrigger.HeadsetCallMode ? "Hero.WaitHeadset"
            : state == EvoMuteState.SpeechDetected ? "SpeechYes"
            : state == EvoMuteState.Standby ? "Hero.Standby"
            : settings.OnlyWhenMicrophoneInUse ? "Hero.WaitDictation"
            : "Hero.WaitSpeech"));
    }

    private static string Get(string key) => Strings.Get(key);

    private static string Problem(CoordinatorStatus status) =>
        status.Problem == StatusProblem.None ? "" : Strings.Get("Problem." + status.Problem);
}

/// <summary>When EvoMute mutes: the trigger and "only while the microphone is in use" as one choice.</summary>
public enum OperatingMode
{
    Dictation,
    Always,
    Headset,
}

public static class OperatingModes
{
    public static OperatingMode Of(AppSettings settings) =>
        settings.Trigger == MuteTrigger.HeadsetCallMode ? OperatingMode.Headset
        : settings.OnlyWhenMicrophoneInUse ? OperatingMode.Dictation
        : OperatingMode.Always;

    // The headset trigger does not use "only in use"; its value stays for the way back.
    public static AppSettings With(AppSettings settings, OperatingMode mode) => mode switch
    {
        OperatingMode.Headset => settings with { Trigger = MuteTrigger.HeadsetCallMode },
        _ => settings with { Trigger = MuteTrigger.Speech, OnlyWhenMicrophoneInUse = mode == OperatingMode.Dictation },
    };

    public static IReadOnlyList<Choice<OperatingMode>> Choices(MuteMode mute) =>
    [
        .. Enum.GetValues<OperatingMode>().Select(m => new Choice<OperatingMode>(
            m, Strings.Get((mute == MuteMode.AudioDucking ? "Operating.Lower." : "Operating.Mute.") + m))),
    ];
}
