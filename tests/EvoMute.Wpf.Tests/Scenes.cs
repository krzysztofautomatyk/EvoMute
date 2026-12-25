using EvoMute.Core;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop.Tests;

/// <summary>The states that the design pack shows, made with the fakes. Names and values are those of the mockups.</summary>
internal static class Scenes
{
    public const string Headset = "Soundcore Q30";

    public static readonly string[] States = ["master", "waiting", "muted", "paused", "restore", "error"];

    public static Harness Create(AppTheme theme, string language, Func<AppSettings, AppSettings>? change = null)
    {
        var settings = new AppSettings { Theme = theme }.Normalize().SwitchProfile("Work");
        var h = new Harness(change?.Invoke(settings) ?? settings, language);
        h.Devices.Microphones.Clear();
        h.Devices.Microphones.Add(new("mic", Headset, false, true));
        h.Devices.Outputs.Clear();
        h.Devices.Outputs.Add(new("out", Headset, false, true));
        h.Controller.Report(s => s with { Microphone = new("mic", Headset, false, true) });
        return h;
    }

    public static void Enter(Harness h, string state) => h.Controller.Report(old => (old with
    {
        Problem = StatusProblem.None,
        Paused = false,
        IsSpeech = false,
        SpeechProbability = 0,
        Level = 0,
        Microphone = new("mic", Headset, false, true),
    }) is var s ? state switch
    {
        "waiting" => s with { State = EvoMuteState.Standby },
        "muted" => s with { State = EvoMuteState.Muted, IsSpeech = true, SpeechProbability = 0.9f },
        "paused" => s with { State = EvoMuteState.Disabled, Paused = true },
        "restore" => s with { State = EvoMuteState.Restoring },
        "error" => s with { State = EvoMuteState.DeviceUnavailable, Problem = StatusProblem.NoMicrophone, Microphone = null },
        _ => s with { State = EvoMuteState.Listening },
    } : old);

    /// <summary>The bars of MASTER.webp, measured there in pixels of 99.</summary>
    private static readonly int[] MasterBars =
    [
        13, 28, 21, 54, 42, 68, 66, 65, 89, 48, 94, 26, 86, 20, 62, 26, 32, 18, 19, 32, 34, 60, 32, 86, 17, 99, 32, 94, 50, 76,
        58, 50, 49, 26, 26, 14, 30, 15, 58, 33, 76, 56, 76, 78, 62, 89, 39, 82, 18, 62, 20,
    ];

    /// <summary>Feeds the levels of the approved picture through the engine status, as a microphone would.</summary>
    public static void Speak(Harness h, MainViewModel model)
    {
        foreach (var height in MasterBars)
        {
            // Backwards through the logarithmic scale of the meter.
            var level = Math.Max(0, (height - 5) / 95.0);
            h.Controller.Report(s => s with { Level = (float)Math.Pow(10, (level - 1) * 3) });
            model.Overview.Refresh();
        }
    }
}
