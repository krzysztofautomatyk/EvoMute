using System.Buffers.Binary;
using EvoMute.Core;
using EvoMute.Vad;

namespace EvoMute.IntegrationTests;

/// <summary>Real model, deterministic audio. Runs on any Windows machine, no sound hardware needed.</summary>
public sealed class VadTests : IDisposable
{
    private readonly SileroVoiceActivityDetector _detector = new();

    public void Dispose() => _detector.Dispose();

    /// <summary>The recording from the Silero VAD repository (MIT); 16 kHz, mono, 16 bit.</summary>
    private static float[] Recording()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Data", "silero-test.wav")).AsSpan(44);
        var samples = new float[bytes.Length / 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes[(2 * i)..]) / 32768f;
        }

        return samples;
    }

    private List<float> Probabilities(float[] samples) =>
        [.. samples.Chunk(AudioFormat.FrameSamples).Where(c => c.Length == AudioFormat.FrameSamples).Select(c => _detector.Process(c))];

    private int CountMutes(float[] samples)
    {
        var machine = new EvoMuteStateMachine();
        machine.Enable();
        machine.DeviceReady();
        var voiced = false;
        var mutes = 0;
        foreach (var probability in Probabilities(samples))
        {
            voiced = SpeechGate.IsVoiced(probability, 0.5, voiced);
            var command = machine.ProcessFrame(voiced, AudioFormat.FrameMs, SpeechGate.Evidence(probability, 0.5));
            mutes += command == MuteCommand.Mute ? 1 : 0;
            if (command == MuteCommand.BeginRestore)
            {
                machine.RestoreCompleted();
            }
        }

        return mutes;
    }

    [Fact]
    public void Real_speech_is_recognised()
    {
        var probabilities = Probabilities(Recording());
        Assert.InRange(probabilities.Count(p => p > 0.5) / (double)probabilities.Count, 0.3, 0.99);
        Assert.True(CountMutes(Recording()) >= 1);
    }

    [Fact]
    public void Silence_does_not_mute() => Assert.Equal(0, CountMutes(new float[AudioFormat.SampleRate * 30]));

    [Fact]
    public void Steady_noise_does_not_mute()
    {
        var random = new Random(1);
        Assert.Equal(0, CountMutes([.. Enumerable.Range(0, AudioFormat.SampleRate * 30).Select(_ => (float)(random.NextDouble() - 0.5) * 0.1f)]));
    }

    [Fact]
    public void Results_are_repeatable_after_reset()
    {
        var samples = Recording()[..(AudioFormat.SampleRate * 5)];
        var first = Probabilities(samples);
        _detector.Reset();
        Assert.Equal(first, Probabilities(samples));
    }

    [Fact]
    public void Wrong_frame_size_is_rejected() => Assert.Throws<ArgumentException>(() => _detector.Process(new float[100]));

    [Fact]
    public void Non_finite_and_clipped_frames_never_poison_detector()
    {
        var poison = new float[AudioFormat.FrameSamples];
        poison[0] = float.NaN;
        poison[1] = float.PositiveInfinity;
        poison[2] = float.NegativeInfinity;
        var p1 = _detector.Process(poison);
        Assert.True(float.IsFinite(p1) && p1 is >= 0f and <= 1f, $"poison prob={p1}");

        var clipped = Enumerable.Repeat(2.5f, AudioFormat.FrameSamples).ToArray();
        var p2 = _detector.Process(clipped);
        Assert.True(float.IsFinite(p2) && p2 is >= 0f and <= 1f, $"clipped prob={p2}");

        var dc = Enumerable.Repeat(0.5f, AudioFormat.FrameSamples).ToArray();
        var p3 = _detector.Process(dc);
        Assert.True(float.IsFinite(p3) && p3 is >= 0f and <= 1f, $"dc prob={p3}");

        // Detector must still recognize real speech immediately after corrupt frames.
        var speech = Probabilities(Recording()[..(AudioFormat.SampleRate * 5)]);
        Assert.All(speech, p => Assert.True(float.IsFinite(p) && p is >= 0f and <= 1f));
        Assert.Contains(speech, p => p > 0.5f);
    }

    [Fact]
    public void Long_run_does_not_leak()
    {
        var frame = new float[AudioFormat.FrameSamples];
        Run(2_000);
        var before = Settled();
        Run(50_000); // about 27 minutes of audio
        Assert.InRange(Settled() - before, long.MinValue, 20_000_000);

        // Uncollected garbage is not a leak, and how much of it is resident differs between machines.
        static long Settled()
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            return Environment.WorkingSet;
        }

        void Run(int count)
        {
            for (var i = 0; i < count; i++)
            {
                _detector.Process(frame);
            }
        }
    }
}
