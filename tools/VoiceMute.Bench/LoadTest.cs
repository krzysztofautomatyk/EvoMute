using System.Diagnostics;
using VoiceMute.Audio.Windows;
using VoiceMute.Core;
using VoiceMute.Vad;

namespace VoiceMute.Bench;

/// <summary>
/// CPU and memory of detector, state machine and coordinator under continuous real-time audio.
/// Does not include WASAPI capture or the user interface, and does not touch any audio output.
/// </summary>
internal static class LoadTest
{
    public static void Run(TimeSpan duration)
    {
        var directory = Directory.CreateTempSubdirectory("voicemute-load").FullName;
        using var devices = new AudioDeviceManager();
        var capture = new ReplayCapture();
        var outputs = new NoOutputs();
        var settings = new SettingsService(Path.Combine(directory, "settings.json"), new ConsoleLogger<SettingsService>());
        var journal = new RecoveryJournal(Path.Combine(directory, "recovery.json"), new ConsoleLogger<RecoveryJournal>());
        using var detector = new SileroVoiceActivityDetector();
        using var coordinator = new ApplicationCoordinator(
            capture, new ReplayDevices(devices), outputs, detector,
            new VolumeController(outputs, journal, new ConsoleLogger<VolumeController>()), settings, new ConsoleLogger<ApplicationCoordinator>());

        float[] audio = [.. Corpus.Speech().Take(4).SelectMany(c => c.Samples), .. Corpus.Noise(15, pink: true)];
        var mutes = 0;
        coordinator.StateChanged += s => mutes += s.State == VoiceMuteState.SpeechDetected ? 1 : 0;
        coordinator.Start();

        capture.Play(audio, _ => { }); // warm-up: JIT and first allocations
        var process = Process.GetCurrentProcess();
        var watch = Stopwatch.StartNew();
        var cpu = process.TotalProcessorTime;
        var memory = new List<double>();
        while (watch.Elapsed < duration)
        {
            capture.Play(audio, _ => { });
            process.Refresh();
            memory.Add(process.PrivateMemorySize64 / 1048576.0);
        }

        process.Refresh();
        var used = (process.TotalProcessorTime - cpu).TotalSeconds / watch.Elapsed.TotalSeconds * 100;
        Console.WriteLine($"{watch.Elapsed.TotalMinutes:F1} min of real-time audio, {mutes} speech starts");
        Console.WriteLine($"CPU {used:F2}% of one core = {used / Environment.ProcessorCount:F3}% of the machine (includes the 1 ms replay timer)");
        Console.WriteLine($"private memory: first {memory[0]:F1} MB, last {memory[^1]:F1} MB, max {memory.Max():F1} MB");
    }

    private sealed class NoOutputs : IAudioOutputs
    {
        public event Action? SessionCreated
        {
            add { }
            remove { }
        }

        public IReadOnlyList<IAudioEndpoint> OpenTargets(string configuredId) => [];

        public IAudioEndpoint? OpenEndpoint(string id) => null;

        public IReadOnlyList<IAudioSession> OpenSessions(string endpointId) => [];
    }
}
