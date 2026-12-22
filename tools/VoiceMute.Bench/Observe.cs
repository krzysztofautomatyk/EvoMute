using System.Diagnostics;
using VoiceMute.Audio.Windows;
using VoiceMute.Core;
using VoiceMute.Vad;

namespace VoiceMute.Bench;

/// <summary>Watches a running VoiceMute: speech probability, level and mute state. Records numbers only, never audio.</summary>
internal static class Observe
{
    public static void Run(int seconds)
    {
        using var devices = new AudioDeviceManager();
        using var outputs = new AudioSessionManager();
        using var capture = new AudioCaptureService();
        using var detector = new SileroVoiceActivityDetector();
        var microphone = devices.ResolveMicrophone(AppSettings.DefaultDevice) ?? throw new InvalidOperationException("No microphone");
        Console.WriteLine($"mic {microphone.Name} bluetooth={microphone.IsBluetooth}");
        var frame = new float[AudioFormat.FrameSamples];
        var fill = 0;
        var watch = Stopwatch.StartNew();
        var probabilities = new List<float>();
        var levels = new List<double>();
        devices.DevicesChanged += () => Console.WriteLine($"{watch.Elapsed.TotalSeconds,7:F2} DEVICES CHANGED");
        capture.Failed += e => Console.WriteLine($"{watch.Elapsed.TotalSeconds,7:F2} CAPTURE FAILED {e.Message}");
        capture.SamplesAvailable += samples =>
        {
            foreach (var sample in samples)
            {
                frame[fill++] = sample;
                if (fill < frame.Length)
                {
                    continue;
                }

                fill = 0;
                var p = detector.Process(frame);
                var db = 20 * Math.Log10(Math.Max(Corpus.Rms(frame), 1e-6));
                lock (levels)
                {
                    probabilities.Add(p);
                    levels.Add(db);
                }

                if (p >= 0.2)
                {
                    Console.WriteLine($"{watch.Elapsed.TotalSeconds,7:F2} p={p:F2} {db:F0} dB");
                }
            }
        };
        capture.Start(microphone.Id);
        var states = new Dictionary<string, bool>();
        while (watch.Elapsed.TotalSeconds < seconds)
        {
            foreach (var endpoint in outputs.OpenTargets(AppSettings.DefaultDevice))
            {
                if (!states.TryGetValue(endpoint.Id, out var old) || old != endpoint.Muted)
                {
                    states[endpoint.Id] = endpoint.Muted;
                    Console.WriteLine($"{watch.Elapsed.TotalSeconds,7:F2} OUTPUT {endpoint.Id[^8..]} muted={endpoint.Muted} volume={endpoint.Volume:F2}");
                }

                endpoint.Dispose();
            }

            Thread.Sleep(5);
        }

        capture.Stop();
        var sorted = levels.Order().ToList();
        Console.WriteLine($"frames {sorted.Count}; level p10 {sorted[sorted.Count / 10]:F0} p50 {sorted[sorted.Count / 2]:F0} p90 {sorted[sorted.Count * 9 / 10]:F0} dB");
        foreach (var limit in (double[])[0.2, 0.35, 0.5, 0.7, 0.9])
        {
            Console.WriteLine($"p>={limit}: {probabilities.Count(p => p >= limit)} frames");
        }
    }
}
