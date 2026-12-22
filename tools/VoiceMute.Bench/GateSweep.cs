using System.Diagnostics;
using VoiceMute.Audio.Windows;
using VoiceMute.Core;
using VoiceMute.Vad;

namespace VoiceMute.Bench;

/// <summary>A speech start rule: clear frames count fully, uncertain ones by <see cref="WeakWeight"/>.</summary>
internal sealed record GateRule(string Name, double Threshold, double Strong, double WeakWeight, double ActivationMs, double MinimumDb)
{
    public static readonly GateRule[] Candidates =
    [
        new("1.0.0: t.35 60ms", 0.35, 0.35, 1, 60, -200),
        new("t.50 60ms", 0.50, 0.50, 1, 60, -200),
        new("t.50 90ms", 0.50, 0.50, 1, 90, -200),
        new("t.50 strong.80 w1/3 60ms", 0.50, 0.80, 1 / 3.0, 60, -200),
        new("t.50 strong.80 w1/3 60ms -60dB", 0.50, 0.80, 1 / 3.0, 60, -60),
        new("t.50 strong.70 w1/2 60ms -60dB", 0.50, 0.70, 0.5, 60, -60),
        new("t.60 strong.85 w1/3 60ms -60dB", 0.60, 0.85, 1 / 3.0, 60, -60),
    ];

    /// <summary>Frame numbers at which audio would be muted; muting ends after 1.2 s below the hold threshold.</summary>
    public List<int> Starts(IReadOnlyList<(float P, double Db)> frames)
    {
        var result = new List<int>();
        double evidence = 0, silent = 0;
        var muted = false;
        for (var i = 0; i < frames.Count; i++)
        {
            var (p, db) = frames[i];
            if (muted)
            {
                silent = p >= Threshold - 0.15 && db >= MinimumDb ? 0 : silent + 32;
                muted = silent < 1200;
                continue;
            }

            evidence = p >= Threshold && db >= MinimumDb ? evidence + 32 * (p >= Strong ? 1 : WeakWeight) : 0;
            if (evidence >= ActivationMs)
            {
                result.Add(i);
                (muted, evidence, silent) = (true, 0, 0);
            }
        }

        return result;
    }
}

internal static class GateSweep
{
    public static void Run()
    {
        var speech = Corpus.Speech();
        var music = Corpus.InstrumentalMusic();
        (string, IEnumerable<Clip>)[] scenes =
        [
            ("clean", speech), ("quiet", speech.Select(c => Corpus.Attenuate(c, 0.05f))),
            ("white10", speech.Select(c => Corpus.Mix(c, Corpus.Noise(10, false), 10))),
            ("low5", speech.Select(c => Corpus.Mix(c, Corpus.Noise(10, true), 5))),
            ("music10", speech.Select(c => Corpus.Mix(c, music, 10))),
        ];
        var scored = scenes.AsParallel().AsOrdered().WithDegreeOfParallelism(4)
            .Select(s => (Name: s.Item1, Clips: s.Item2.Select(c => (c.OnsetSample, Frames: Score(c.Samples))).ToList())).ToList();
        var musicFrames = Score(music);
        foreach (var (name, clips) in scored)
        {
            Console.WriteLine($"production rule, {name}: {clips.Sum(c => Production(c.Frames))} mutes for {clips.Count} utterances");
        }

        foreach (var rule in GateRule.Candidates)
        {
            Console.Write($"{rule.Name,-32}");
            foreach (var (name, clips) in scored)
            {
                var delays = clips.Select(c => (Hits: rule.Starts(c.Frames), c.OnsetSample)).Where(x => x.Hits.Count > 0)
                    .Select(x => (x.Hits[0] + 1) * 32 - x.OnsetSample / 16.0).Order().ToList();
                Console.Write($" {name} {delays[(int)(delays.Count * 0.5)],4:F0}/{delays[(int)Math.Ceiling(delays.Count * 0.95) - 1],4:F0} miss {clips.Count - delays.Count} |");
            }

            Console.WriteLine($" music {rule.Starts(musicFrames).Count / (musicFrames.Count * 0.032 / 60):F1}/min");
        }
    }

    /// <summary>Scores the live microphone; keeps numbers only.</summary>
    public static void Live(int seconds)
    {
        using var devices = new AudioDeviceManager();
        using var capture = new AudioCaptureService();
        using var detector = new SileroVoiceActivityDetector();
        var pending = new List<float>();
        var frames = new List<(float P, double Db)>();
        capture.SamplesAvailable += s =>
        {
            pending.AddRange(s);
            while (pending.Count >= 512)
            {
                var frame = pending.GetRange(0, 512).ToArray();
                pending.RemoveRange(0, 512);
                lock (frames)
                {
                    frames.Add((detector.Process(frame), 20 * Math.Log10(Math.Max(Corpus.Rms(frame), 1e-6))));
                }
            }
        };
        capture.Start(devices.ResolveMicrophone(AppSettings.DefaultDevice)!.Id);
        Thread.Sleep(seconds * 1000);
        capture.Stop();
        Console.WriteLine($"{frames.Count * 0.032 / 60:F1} min live");
        foreach (var rule in GateRule.Candidates)
        {
            var starts = rule.Starts(frames);
            Console.WriteLine($"{rule.Name,-32} {starts.Count} mutes: " + string.Join(" ", starts.Select(i =>
                $"[{i * 0.032:F0}s max p {frames.Skip(i - 3).Take(30).Max(f => f.P):F2} {frames.Skip(i - 3).Take(30).Max(f => f.Db):F0}dB]")));
        }
    }

    private static int Production(List<(float P, double Db)> frames)
    {
        var settings = new AppSettings();
        var machine = new VoiceMuteStateMachine { ActivationMs = settings.SpeechActivationMs, ReleaseMs = settings.SpeechReleaseMs };
        machine.Enable();
        machine.DeviceReady();
        var voiced = false;
        var mutes = 0;
        foreach (var (p, db) in frames)
        {
            voiced = db >= settings.MinimumLevelDb && SpeechGate.IsVoiced(p, settings.VoiceSensitivity, voiced);
            var command = machine.ProcessFrame(voiced, AudioFormat.FrameMs, SpeechGate.Evidence(p, settings.VoiceSensitivity));
            mutes += command == MuteCommand.Mute ? 1 : 0;
            if (command == MuteCommand.BeginRestore)
            {
                machine.RestoreCompleted();
            }
        }

        return mutes;
    }

    private static List<(float P, double Db)> Score(float[] samples)
    {
        using var detector = new SileroVoiceActivityDetector();
        return [.. samples.Chunk(512).Where(c => c.Length == 512).Select(c => (detector.Process(c), 20 * Math.Log10(Math.Max(Corpus.Rms(c), 1e-6))))];
    }
}
