using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using VoiceMute.Audio.Windows;
using VoiceMute.Bench;
using VoiceMute.Core;
using VoiceMute.Vad;
using WebRtcVadSharp;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
switch (args.FirstOrDefault())
{
    case "vad":
        CompareDetectors();
        break;
    case "latency":
        MeasureLatency(args.Length > 1 ? int.Parse(args[1]) : 1); // 5 = every fifth utterance
        break;
    case "load":
        LoadTest.Run(TimeSpan.FromMinutes(10));
        break;
    case "sweep":
        GateSweep.Run();
        break;
    case "users":
        WatchMicrophoneUsers(int.Parse(args[1]));
        break;
    case "probe":
        ProfileProbe.Run(args[1] == "silence", int.Parse(args[2]), int.Parse(args[3]));
        break;
    case "leak":
        LeakTest.Run(args.Length > 1 ? int.Parse(args[1]) : 60);
        break;
    case "live":
        GateSweep.Live(args.Length > 1 ? int.Parse(args[1]) : 60);
        break;
    case "observe":
        Observe.Run(args.Length > 1 ? int.Parse(args[1]) : 90);
        break;
    case "capture":
        CheckCapture();
        break;
    case "devices":
        ListDevices();
        break;
    case "hold":
        HoldMute(args[1]);
        break;
    default:
        Console.WriteLine("""
            vad       compare RMS, WebRTC and Silero on generated audio
            latency   real-time speech replay -> real endpoint mute (mutes the default output!)
            load      10 min of real-time audio through detector and coordinator: CPU and memory
            capture   open the default microphone for 4 s and report the packet cadence
            devices   list devices and their mute state
            hold MODE mute the default output until this process is killed (for crash tests)
            """);
        break;
}

static void CompareDetectors()
{
    var speech = Corpus.Speech();
    var white = Corpus.Noise(10, pink: false);
    var low = Corpus.Noise(10, pink: true);
    var music = Corpus.InstrumentalMusic();
    (string Name, List<Clip> Clips)[] positive =
    [
        ("clean", speech),
        ("quiet -26 dB", [.. speech.Select(c => Corpus.Attenuate(c, 0.05f))]),
        ("white noise 10 dB", [.. speech.Select(c => Corpus.Mix(c, white, 10))]),
        ("low noise 5 dB", [.. speech.Select(c => Corpus.Mix(c, low, 5))]),
        ("music 10 dB", [.. speech.Select(c => Corpus.Mix(c, music, 10))]),
    ];
    (string Name, float[] Samples)[] negative =
    [
        ("white noise", Corpus.Noise(60, false)), ("low noise", Corpus.Noise(60, true)),
        ("keyboard", Corpus.Keyboard(60)), ("cough-like", Corpus.CoughLike(60)), ("instrumental music", music),
    ];
    (string Name, Func<IVoiceActivityDetector> Create, double Sensitivity, int ActivationMs)[] detectors =
    [
        ("RMS adaptive", () => new RmsDetector(), 0.5, 80),
        ("WebRTC mode 3", () => new WebRtcDetector(), 0.5, 80),
        ("Silero s=0.50", () => new SileroVoiceActivityDetector(), 0.50, 80),
        ("Silero s=0.65", () => new SileroVoiceActivityDetector(), 0.65, 80),
        ("Silero s=0.80", () => new SileroVoiceActivityDetector(), 0.80, 80),
        ("Silero s=0.65, activation 60 ms", () => new SileroVoiceActivityDetector(), 0.65, 60),
    ];

    Console.WriteLine($"{speech.Count} utterances; activation 80 ms unless noted; latency = speech onset to mute decision, in audio time");
    foreach (var (name, create, sensitivity, activation) in detectors)
    {
        using var detector = create();
        Console.WriteLine($"\n{name}");
        foreach (var (scene, clips) in positive)
        {
            var delays = new List<double>();
            int missed = 0, early = 0;
            foreach (var clip in clips)
            {
                var hit = Activations(detector, clip.Samples, sensitivity, activation).Select(ms => ms - clip.OnsetSample / 16.0).ToList();
                if (hit.Count == 0)
                {
                    missed++;
                }
                else if (hit[0] < 0)
                {
                    early++;
                }
                else
                {
                    delays.Add(hit[0]);
                }
            }

            Console.WriteLine($"  {scene,-20} p50 {Percentile(delays, 50),6:F0} ms  p95 {Percentile(delays, 95),6:F0} ms  missed {missed}/{clips.Count}  before speech {early}");
        }

        foreach (var (scene, samples) in negative)
        {
            var count = Activations(detector, samples, sensitivity, activation).Count;
            Console.WriteLine($"  {scene,-20} false mutes per minute {count / (samples.Length / 16000.0 / 60):F1}");
        }

        var frame = new float[AudioFormat.FrameSamples];
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 5000; i++)
        {
            detector.Process(frame);
        }

        var us = watch.Elapsed.TotalMicroseconds / 5000;
        Console.WriteLine($"  cost {us:F0} us per 32 ms frame = {us / 32000 * 100:F2}% of one core");
    }
}

// Runs the production gate and state machine, returning the time of every mute decision.
static List<double> Activations(IVoiceActivityDetector detector, float[] samples, double sensitivity, int activation)
{
    var machine = new VoiceMuteStateMachine { ActivationMs = activation, ReleaseMs = 1200 };
    machine.Enable();
    machine.DeviceReady();
    detector.Reset();
    var voiced = false;
    var result = new List<double>();
    for (var at = 0; at + AudioFormat.FrameSamples <= samples.Length; at += AudioFormat.FrameSamples)
    {
        voiced = SpeechGate.IsVoiced(detector.Process(samples.AsSpan(at, AudioFormat.FrameSamples)), sensitivity, voiced);
        switch (machine.ProcessFrame(voiced, AudioFormat.FrameMs))
        {
            case MuteCommand.Mute:
                result.Add((at + AudioFormat.FrameSamples) / 16.0);
                break;
            case MuteCommand.BeginRestore:
                machine.RestoreCompleted();
                break;
        }
    }

    return result;
}

static void MeasureLatency(int every)
{
    var directory = Directory.CreateTempSubdirectory("voicemute-bench").FullName;
    using var devices = new AudioDeviceManager();
    using var outputs = new AudioSessionManager();
    var capture = new ReplayCapture();
    var settings = new SettingsService(Path.Combine(directory, "settings.json"), new ConsoleLogger<SettingsService>());
    var volume = new VolumeController(outputs, new RecoveryJournal(Path.Combine(directory, "recovery.json"), new ConsoleLogger<RecoveryJournal>()), new ConsoleLogger<VolumeController>());
    using var detector = new SileroVoiceActivityDetector();
    using var coordinator = new ApplicationCoordinator(capture, new ReplayDevices(devices), outputs, detector, volume, settings, new ConsoleLogger<ApplicationCoordinator>());
    using var endpoint = outputs.OpenTargets(AppSettings.DefaultDevice)[0];
    var before = (endpoint.Volume, endpoint.Muted);
    Console.WriteLine($"Output before: volume {before.Volume:P0}, muted {before.Muted}");
    if (before.Muted)
    {
        Console.WriteLine("The output is already muted; nothing can be measured.");
        return;
    }

    Console.CancelKeyPress += (_, _) => coordinator.Dispose();
    devices.DevicesChanged += () => Console.WriteLine("  Audio devices changed; results are valid only if the default output stayed the same.");
    coordinator.StateChanged += s => Console.WriteLine($"  {DateTime.Now:HH:mm:ss.fff} {s.State} {s.Problem}");
    coordinator.Start();
    var mute = new List<double>();
    var restore = new List<double>();
    foreach (var clip in Corpus.Speech().Where((_, i) => i % every == 0))
    {
        // Two extra seconds of silence let the release delay elapse.
        float[] samples = [.. clip.Samples, .. new float[32000]];
        Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {clip.Name}");
        long onset = 0, end = 0;
        var speechEnd = Array.FindLastIndex(samples, s => Math.Abs(s) > 0.003f);
        var replay = Task.Factory.StartNew(() => capture.Play(samples, at =>
        {
            if (onset == 0 && at >= clip.OnsetSample)
            {
                onset = Stopwatch.GetTimestamp();
            }

            if (end == 0 && at >= speechEnd)
            {
                end = Stopwatch.GetTimestamp();
            }
        }), TaskCreationOptions.LongRunning);
        long mutedAt = 0, restoredAt = 0;
        while (!replay.IsCompleted)
        {
            var muted = endpoint.Muted;
            if (muted && mutedAt == 0)
            {
                mutedAt = Stopwatch.GetTimestamp();
            }
            else if (!muted && mutedAt != 0 && end != 0 && restoredAt == 0)
            {
                restoredAt = Stopwatch.GetTimestamp();
            }

            Thread.Sleep(1);
        }

        if (mutedAt == 0)
        {
            Console.WriteLine($"MISSED {clip.Name}");
            continue;
        }

        mute.Add(Stopwatch.GetElapsedTime(onset, mutedAt).TotalMilliseconds);
        if (restoredAt != 0)
        {
            restore.Add(Stopwatch.GetElapsedTime(end, restoredAt).TotalMilliseconds);
        }
    }

    coordinator.Dispose();
    Console.WriteLine($"Speech onset -> endpoint muted: n={mute.Count} p50 {Percentile(mute, 50):F0} ms, p95 {Percentile(mute, 95):F0} ms, max {mute.Max():F0} ms");
    Console.WriteLine($"Speech end -> unmuted (release 1200 ms): n={restore.Count} p50 {Percentile(restore, 50):F0} ms, p95 {Percentile(restore, 95):F0} ms");
    Console.WriteLine($"Output after: volume {endpoint.Volume:P0}, muted {endpoint.Muted}");
}

static void CheckCapture()
{
    using var devices = new AudioDeviceManager();
    if (devices.ResolveMicrophone(AppSettings.DefaultDevice) is not { } microphone)
    {
        Console.WriteLine("No microphone");
        return;
    }

    using var capture = new AudioCaptureService();
    var times = new List<long>();
    var samples = 0;
    double peak = 0;
    capture.SamplesAvailable += s =>
    {
        times.Add(Stopwatch.GetTimestamp());
        samples += s.Length;
        peak = Math.Max(peak, Corpus.Rms(s));
    };
    capture.Failed += e => Console.WriteLine(e);
    var watch = Stopwatch.StartNew();
    capture.Start(microphone.Id);
    Console.WriteLine($"{microphone.Name} (Bluetooth: {microphone.IsBluetooth}) opened in {watch.ElapsedMilliseconds} ms");
    Thread.Sleep(4000);
    capture.Stop();
    var gaps = times.Zip(times.Skip(1), (a, b) => Stopwatch.GetElapsedTime(a, b).TotalMilliseconds).ToList();
    Console.WriteLine($"{samples} samples in 4 s; packet gap p50 {Percentile(gaps, 50):F1} ms, p95 {Percentile(gaps, 95):F1} ms; loudest packet RMS {peak:F4}");
}

// Prints every change of the processes that record from a Bluetooth microphone.
static void WatchMicrophoneUsers(int seconds)
{
    using var devices = new AudioDeviceManager();
    var watch = Stopwatch.StartNew();
    var last = "?";
    var checks = 0;
    while (watch.Elapsed.TotalSeconds < seconds)
    {
        var now = string.Join(' ', devices.GetMicrophoneUsers().Select(u => u.Application).Order());
        checks++;
        if (now != last)
        {
            Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} users: [{now}]");
            last = now;
        }

        Thread.Sleep(20);
    }

    Console.WriteLine($"{checks} checks, {(watch.Elapsed.TotalMilliseconds - checks * 20) / checks:F1} ms each at most");
}

static void ListDevices()
{
    using var devices = new AudioDeviceManager();
    using var outputs = new AudioSessionManager();
    foreach (var d in devices.GetMicrophones())
    {
        Console.WriteLine($"MIC {d}");
    }

    foreach (var d in devices.GetOutputs())
    {
        using var endpoint = outputs.OpenEndpoint(d.Id);
        Console.WriteLine($"OUT {d} volume={endpoint?.Volume:F3} muted={endpoint?.Muted}");
        foreach (var session in outputs.OpenSessions(d.Id))
        {
            Console.WriteLine($"    session {session.Application} muted={session.Muted}");
            session.Dispose();
        }
    }
}

static void HoldMute(string mode)
{
    using var outputs = new AudioSessionManager();
    var volume = new VolumeController(outputs, new RecoveryJournal(AppPaths.Journal, NullLogger<RecoveryJournal>.Instance), NullLogger<VolumeController>.Instance);
    volume.Mute(new MuteOptions(AppSettings.DefaultDevice, Enum.Parse<MuteMode>(mode), 10, []));
    Console.WriteLine("HOLDING");
    Thread.Sleep(Timeout.Infinite);
}

static double Percentile(List<double> values, double percentile)
{
    if (values.Count == 0)
    {
        return double.NaN;
    }

    var sorted = values.Order().ToList();
    return sorted[(int)Math.Ceiling(percentile / 100 * sorted.Count) - 1];
}

internal sealed class RmsDetector : IVoiceActivityDetector
{
    private double _floor = 0.001;

    public float Process(ReadOnlySpan<float> frame)
    {
        var rms = Corpus.Rms(frame);
        _floor = rms < _floor ? 0.8 * _floor + 0.2 * rms : _floor * 1.01;
        _floor = Math.Max(_floor, 0.0005);
        return rms > _floor * 4 ? 1 : 0;
    }

    public void Reset() => _floor = 0.001;

    public void Dispose()
    {
    }
}

internal sealed class WebRtcDetector : IVoiceActivityDetector
{
    private readonly WebRtcVad _vad = new()
    {
        OperatingMode = OperatingMode.VeryAggressive,
        FrameLength = FrameLength.Is10ms,
        SampleRate = SampleRate.Is16kHz,
    };

    private readonly List<short> _pending = [];

    public float Process(ReadOnlySpan<float> frame)
    {
        foreach (var sample in frame)
        {
            _pending.Add((short)(Math.Clamp(sample, -1, 1) * 32767));
        }

        int voiced = 0, total = 0;
        while (_pending.Count >= 160)
        {
            voiced += _vad.HasSpeech(_pending.GetRange(0, 160).ToArray()) ? 1 : 0;
            total++;
            _pending.RemoveRange(0, 160);
        }

        return (float)voiced / total;
    }

    public void Reset() => _pending.Clear();

    public void Dispose() => _vad.Dispose();
}

/// <summary>Replays samples in 10 ms packets at the pace of a real microphone.</summary>
internal sealed class ReplayCapture : IAudioCapture
{
    public event Action<float[]>? SamplesAvailable;

    public event Action<Exception>? Failed
    {
        add { }
        remove { }
    }

    public void Start(string deviceId)
    {
    }

    public void Stop()
    {
    }

    public void Dispose()
    {
    }

    public void Play(float[] samples, Action<int> captured)
    {
        const int Packet = 160;
        var watch = Stopwatch.StartNew();
        for (var at = 0; at + Packet <= samples.Length; at += Packet)
        {
            // Sample "at" exists from this moment; its packet is delivered when it is full.
            while (watch.Elapsed.TotalMilliseconds < at / 16.0)
            {
                Thread.Sleep(1);
            }

            captured(at);
            while (watch.Elapsed.TotalMilliseconds < (at + Packet) / 16.0)
            {
                Thread.Sleep(1);
            }

            SamplesAvailable?.Invoke(samples[at..(at + Packet)]);
        }
    }
}

internal sealed class ReplayDevices(IAudioDeviceManager inner) : IAudioDeviceManager
{
    public event Action? DevicesChanged
    {
        add => inner.DevicesChanged += value;
        remove => inner.DevicesChanged -= value;
    }

    public IReadOnlyList<AudioDeviceInfo> GetMicrophones() => inner.GetMicrophones();

    public IReadOnlyList<AudioDeviceInfo> GetOutputs() => inner.GetOutputs();

    public AudioDeviceInfo ResolveMicrophone(string configuredId) => new("replay", "Replay", false, true);

    public IReadOnlyCollection<MicrophoneUser> GetMicrophoneUsers() => [new("replay", false)];

    public HeadsetProfile GetHeadsetProfile() => inner.GetHeadsetProfile();
}
