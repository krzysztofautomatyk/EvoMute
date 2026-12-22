using System.Diagnostics;
using System.Runtime.InteropServices;
using VoiceMute.Audio.Windows;
using VoiceMute.Core;
using VoiceMute.Vad;

namespace VoiceMute.Bench;

/// <summary>
/// Next to a running VoiceMute: for every speech start, was sound playing, and did the speech end when the output was muted?
/// Sound leaking from the headphones ends with the mute; a person goes on. Prints numbers only.
/// </summary>
internal static class LeakTest
{
    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        float GetPeakValue();
    }

    public static void Run(int seconds)
    {
        using var devices = new AudioDeviceManager();
        using var outputs = new AudioSessionManager();
        using var capture = new AudioCaptureService();
        using var detector = new SileroVoiceActivityDetector();
        using var endpoint = outputs.OpenTargets(AppSettings.DefaultDevice)[0];
        var meter = (IAudioMeterInformation)AudioDeviceManager.ActivateForDiagnostics(endpoint.Id, typeof(IAudioMeterInformation).GUID);
        var frames = new List<(double T, float P, double Db, bool Muted, float Peak)>();
        var pending = new List<float>();
        var watch = Stopwatch.StartNew();
        capture.SamplesAvailable += s =>
        {
            pending.AddRange(s);
            while (pending.Count >= 512)
            {
                var f = pending.GetRange(0, 512).ToArray();
                pending.RemoveRange(0, 512);
                var frame = (watch.Elapsed.TotalSeconds, detector.Process(f), 20 * Math.Log10(Math.Max(Corpus.Rms(f), 1e-6)), endpoint.Muted, meter.GetPeakValue());
                lock (frames)
                {
                    frames.Add(frame);
                }
            }
        };
        capture.Start(devices.ResolveMicrophone(AppSettings.DefaultDevice)!.Id);
        Thread.Sleep(seconds * 1000);
        capture.Stop();
        Console.WriteLine($"{seconds} s; output playing in {frames.Count(f => f.Peak > 0.001) * 100 / frames.Count}% of the time, muted {frames.Count(f => f.Muted) * 100 / frames.Count}%");
        foreach (var i in GateRule.Candidates[5].Starts([.. frames.Select(f => (f.P, f.Db))]))
        {
            var before = frames.Skip(Math.Max(0, i - 30)).Take(30).ToList();
            var after = frames.Skip(i).Take(125).ToList();
            var mutedAt = after.FindIndex(f => f.Muted);
            var last = after.FindLastIndex(f => f.P >= 0.5);
            Console.WriteLine($"{frames[i].T,6:F1}s playing before {before.Max(f => f.Peak):F3}; muted after {(mutedAt < 0 ? -1 : mutedAt * 32),4} ms; speech lasts {last * 32,4} ms (of 4000); max {after.Max(f => f.Db):F0} dB, p {after.Max(f => f.P):F2}");
        }
    }
}
